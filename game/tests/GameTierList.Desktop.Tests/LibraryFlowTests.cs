using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.IO;
using GameTierList.Application.Session;
using GameTierList.Application.Storage;
using GameTierList.Core;
using GameTierList.Desktop.Services;
using GameTierList.Desktop.ViewModels;
using GameTierList.Infrastructure;
using GameTierList.Infrastructure.Archives;
using GameTierList.Infrastructure.Storage;
using GameTierList.Infrastructure.Exports;
using Microsoft.Data.Sqlite;

namespace GameTierList.Desktop.Tests;

public sealed partial class GameFlowTests
{
    [Theory]
    [InlineData(904, 530)]
    [InlineData(1240, 820)]
    public Task SteamLibrary(int width, int height) => Ui.RunAsync(async () =>
    {
        var root = Directory.CreateTempSubdirectory("gt-library-");
        var dialogs = new FakeDialogs { PromptResult = "Weekend games" };
        var catalog = new Catalog();
        var app = new AppServices(root.FullName, new ReplayImporter(() => new PageHandler(), TimeSpan.FromSeconds(5)), catalog)
            { Dialogs = dialogs };
        var shell = new ShellViewModel(app) { NewProjectName = "Library" };
        var window = new MainWindow { Width = width, Height = height, DataContext = shell };
        try
        {
            await shell.CreateProjectCommand.ExecuteAsync(null);
            var project = Assert.IsType<ProjectViewModel>(shell.Project);
            var acq = project.Acquisition;
            acq.Link = "https://s.team/y26/synthetic";
            await acq.FetchCommand.ExecuteAsync(null);
            acq.CreateCommand.Execute(null);
            var replay = Assert.IsType<CollectionViewModel>(project.Content);
            replay.Entries[0].Status = GameStatus.Playing;
            var prior = project.Session.Current;
            project.NewCollectionCommand.Execute(null);
            dialogs.OpenFile = Path.Combine(root.FullName, "synthetic.json");
            var games = Enumerable.Range(1001, 150).Select(appid => new
            {
                appid, playtime_forever = 799,
                name = appid switch { 1001 => "Moonlit Isles", 1002 => "Winter Market", 1003 => "Pocket Garden",
                    1004 => "Orbital Drift", 1005 => "Moonlit Isles", _ => $"Valley {appid}" }
            });
            var json = JsonSerializer.Serialize(new { response = new { games, game_count = 150 } });
            await File.WriteAllTextAsync(dialogs.OpenFile, json);
            acq.PickLibraryCommand.Execute(null);
            var reading = acq.ReadLibraryCommand.ExecuteAsync(null);
            acq.CloseLibraryCommand.Execute(null);
            await reading;
            Assert.Empty(acq.VisibleLibrary);
            Assert.Same(prior, project.Session.Current);
            acq.PickLibraryCommand.Execute(null);
            await acq.ReadLibraryCommand.ExecuteAsync(null);
            Assert.Equal(150, acq.VisibleLibrary.Count);
            Assert.NotNull(acq.VisibleLibrary[0].Match);
            acq.VisibleLibrary[1].Keep = false;
            acq.LibrarySearch = "1150";
            Assert.Single(acq.VisibleLibrary).Keep = false;
            acq.LibrarySearch = "";
            await RenderAsync(window, "steam-library", width, height);
            acq.LibrarySearch = "Moonlit";
            Assert.Equal(2, acq.VisibleLibrary.Count);
            acq.LibraryName = prior.Collection(replay.Id).Name;
            acq.ImportLibraryCommand.Execute(null);
            Assert.True(acq.ReviewingLibrary);
            Assert.Same(prior, project.Session.Current);
            acq.LibraryName = "All my Steam games";
            acq.ImportLibraryCommand.Execute(null);
            var vm = Assert.IsType<CollectionViewModel>(project.Content);
            var imported = project.Session.Current.Collection(vm.Id);
            Assert.Equal(LibraryStore.Steam, imported.Context.Library);
            Assert.Null(imported.Context.Year);
            Assert.False(vm.IsReplay || vm.IsManual);
            Assert.Equal(Enumerable.Range(1001, 149).Where(id => id != 1002).Select(id => new GameId(id)),
                imported.Entries.Select(e => e.Item));
            Assert.All(imported.Entries, e => Assert.Null(project.Session.Current.Observation(e.AcceptedOccurrence).Annual));
            Assert.Equal(GameStatus.Unset, vm.Entries[0].Status);
            Assert.IsType<SessionResult.Accepted>(project.Session.Undo());
            Assert.Single(project.Session.Current.Collections);
            Assert.IsType<SessionResult.Accepted>(project.Session.Redo());
            Assert.True(await shell.CloseProjectAsync());
            await shell.OpenProjectCommand.ExecuteAsync("Library");
            var saved = shell.Project!.Session.Current;
            Assert.Equal(imported.Entries.ToArray(), saved.Collection(vm.Id).Entries.ToArray());
            Assert.Equal(imported.Context, saved.Collection(vm.Id).Context);
            Assert.Equal(prior.Collection(replay.Id).Entries.ToArray(), saved.Collection(replay.Id).Entries.ToArray());
            Assert.Equal(json, await File.ReadAllTextAsync(dialogs.OpenFile));
            Assert.Equal(0, catalog.Calls);
        }
        finally
        {
            if (shell.Project != null) await shell.CloseProjectAsync();
            window.DataContext = null;
            window.Close();
            app.Dispose();
            root.Delete(true);
        }
    });


    private static IEnumerable<T> FindChildren<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match) yield return match;
            foreach (var nested in FindChildren<T>(child)) yield return nested;
        }
    }

    [Theory]
    [InlineData(904, 530, LibraryStore.GOG)]
    [InlineData(1240, 820, LibraryStore.GOG)]
    [InlineData(904, 530, LibraryStore.Epic)]
    [InlineData(1240, 820, LibraryStore.Epic)]
    public Task ProductLibrary(int width, int height, LibraryStore store) => Ui.RunAsync(async () =>
    {
        var root = Directory.CreateTempSubdirectory("gt-library-");
        var dialogs = new FakeDialogs { PromptResult = "Weekend games" };
        var catalog = new Catalog();
        var app = new AppServices(root.FullName, new ReplayImporter(() => new PageHandler(), TimeSpan.FromSeconds(5)), catalog)
            { Dialogs = dialogs };
        var shell = new ShellViewModel(app) { NewProjectName = "Library" };
        var window = new MainWindow { Width = width, Height = height, DataContext = shell };
        try
        {
            await shell.CreateProjectCommand.ExecuteAsync(null);
            var project = Assert.IsType<ProjectViewModel>(shell.Project);
            var acq = project.Acquisition;
            dialogs.Answer = true;
            acq.CreateManualCommand.Execute(null);
            var original = Assert.IsType<CollectionViewModel>(project.Content);
            original.NewGameTitle = "Moonlit Isles";
            original.NewAppId = "1001";
            original.AddGameCommand.Execute(null);
            var existing = Assert.Single(original.Entries).Item;
            project.NewCollectionCommand.Execute(null);
            acq.PickLibraryCommand.Execute(null);
            dialogs.OpenFile = Path.Combine(root.FullName, "products.json");
            string[] list = ["Moonlit Isles", "Moonlit Isles", "Pocket Garden", "Summer Coast", "Winter Market",
                .. Enumerable.Range(1, 70).Select(n => $"New edition {n}")];
            object products = store == LibraryStore.GOG
                ? list.Select((title, n) => new { title, id = 200 + n, appid = 777 }).ToArray()
                : list.Select((title, n) => new { title, @namespace = $"world-{n}", catalogItemId = "base", appid = 777 }).ToArray();
            await File.WriteAllTextAsync(dialogs.OpenFile, JsonSerializer.Serialize(new { store = store.ToString(), games = products }));
            await acq.ReadLibraryCommand.ExecuteAsync(null);
            var rows = acq.VisibleLibrary.ToArray();
            Assert.Equal(75, rows.Length);
            Assert.All(rows, r => Assert.Null(r.Chosen.SteamId));
            Assert.True(rows[0].CanLink && rows[1].CanLink);
            Assert.False(rows[2].CanLink);
            await RenderAsync(window, $"{store}-choices", width, height);
            var view = (FrameworkElement)window.Content;
            ComboBox Selector(LibraryChoice row) => FindChildren<ComboBox>(view).Single(c => ReferenceEquals(c.DataContext, row));
            Assert.Contains(FindChildren<TextBlock>(Selector(rows[0])), b => b.Text == "Keep separate");
            Selector(rows[0]).SelectedIndex = Selector(rows[1]).SelectedIndex = 1;
            acq.ImportLibraryCommand.Execute(null);
            Assert.Contains("same Steam", acq.LibraryNotice, StringComparison.Ordinal);
            Assert.Single(project.Session.Current.Collections);
            Selector(rows[1]).SelectedIndex = 0;
            var review = FindChildren<ListBox>(view).Single(list => ReferenceEquals(list.ItemsSource, acq.VisibleLibrary));
            var scrolling = FindChildren<ScrollViewer>(review).First();
            scrolling.ScrollToEnd();
            await RenderAsync(window, $"{store}-end", width, height);
            Assert.NotNull(review.ItemContainerGenerator.ContainerFromItem(rows[^1]));
            Assert.True(scrolling.VerticalOffset > 0);
            Assert.Null(review.ItemContainerGenerator.ContainerFromItem(rows[0]));
            rows[0].EditionIndex = -1;
            Assert.Equal(existing, rows[0].Chosen);
            scrolling.ScrollToTop();
            await RenderAsync(window, $"{store}-back", width, height);
            Assert.Equal(1, Selector(rows[0]).SelectedIndex);
            Assert.Equal(0, Selector(rows[1]).SelectedIndex);
            foreach (var other in rows.Skip(4)) other.Keep = false;
            acq.LibrarySearch = "Garden";
            Assert.Single(acq.VisibleLibrary);
            await RenderAsync(window, $"{store}-filtered", width, height);
            acq.LibrarySearch = "";
            await RenderAsync(window, $"{store}-matches", width, height);
            Assert.Contains(FindChildren<TextBlock>(Selector(rows[0])), b => b.Text == "Link Steam · 1001");
            Assert.Contains(FindChildren<TextBlock>(Selector(rows[1])), b => b.Text == "Keep separate");
            acq.ImportLibraryCommand.Execute(null);
            var vm = Assert.IsType<CollectionViewModel>(project.Content);
            Assert.Equal(4, vm.Entries.Count);
            Assert.Equal(existing, vm.Entries[0].Item);
            Assert.All(vm.Entries.Skip(1), e => Assert.Null(e.Item.SteamId));
            Assert.Equal(4, vm.Entries.DistinctBy(e => e.Item).Count());
            var keys = vm.Entries.Select(e => e.Facts.Product).ToArray();
            Assert.Equal(4, keys.Distinct().Count());
            Assert.Equal(store == LibraryStore.GOG ? "GOG 200" : "Epic world-0 base", keys[0]);
            vm.NewBoardName = "Favourites";
            await vm.CreateBoardCommand.ExecuteAsync(null);
            var board = Assert.IsType<BoardViewModel>(project.Content);
            board.Drop(board.Unranked.Entries[1], board.Tiers[0], 0);
            var state = project.Session.Current;
            void Verify(ProjectState copy)
            {
                var collection = copy.Collection(vm.Id);
                Assert.Equal(store, collection.Context.Library);
                Assert.Equal(state.Collection(vm.Id).Entries.ToArray(), collection.Entries.ToArray());
                Assert.Equal(keys, collection.Entries.Select(e => copy.Observation(e.AcceptedOccurrence).Product));
                Assert.Equal(state.Board(board.Id).Entries.ToArray(), copy.Board(board.Id).Entries.ToArray());
                Assert.Equal(board.Tiers[0].Id, copy.Board(board.Id).TierOf(vm.Entries[1].Item));
                Assert.Single(copy.Collection(original.Id).Entries);
            }
            dialogs.SaveFile = Path.Combine(root.FullName, "copy.gamerankx");
            await project.ExportProjectCommand.ExecuteAsync(null);
            var dest = Path.Combine(root.FullName, "clone");
            await ProjectArchiveImporter.ImportAsync(dialogs.SaveFile, dest, ArchiveLimits.Default, CancellationToken.None);
            await using (var db = await SqliteProjectStore.OpenAsync(dest, CancellationToken.None))
                Verify(ProjectState.FromData(await db.LoadAsync(CancellationToken.None)));
            Assert.True(await shell.CloseProjectAsync());
            await shell.OpenProjectCommand.ExecuteAsync("Library");
            Verify(shell.Project!.Session.Current);
            Assert.Equal(0, catalog.Calls);
        }
        finally
        {
            if (shell.Project != null) await shell.CloseProjectAsync();
            window.DataContext = null;
            window.Close();
            app.Dispose();
            root.Delete(true);
        }
    });


    [Fact]
    public Task SteamLibraryAtLimit() => Ui.RunAsync(async () =>
    {
        const int width = 904, height = 530;
        var root = Directory.CreateTempSubdirectory("gt-library-");
        var dialogs = new FakeDialogs { PromptResult = "Weekend games" };
        var catalog = new Catalog();
        var app = new AppServices(root.FullName, new ReplayImporter(() => new PageHandler(), TimeSpan.FromSeconds(5)), catalog)
            { Dialogs = dialogs };
        var shell = new ShellViewModel(app) { NewProjectName = "Library" };
        var window = new MainWindow { Width = width, Height = height, DataContext = shell };
        try
        {
            await shell.CreateProjectCommand.ExecuteAsync(null);
            var project = Assert.IsType<ProjectViewModel>(shell.Project);
            var acq = project.Acquisition;
            dialogs.OpenFile = Path.Combine(root.FullName, "large.json");
            var games = Enumerable.Range(1, LibraryFile.MaxGames).Select(appid => new { appid, name = $"Island {appid}" });
            await File.WriteAllTextAsync(dialogs.OpenFile, JsonSerializer.Serialize(new { response = new { games } }));
            var timings = new List<string>();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            void Mark(string step)
            {
                timings.Add($"{step} {watch.ElapsedMilliseconds} ms");
                watch.Restart();
            }
            acq.PickLibraryCommand.Execute(null);
            await acq.ReadLibraryCommand.ExecuteAsync(null);
            Assert.Equal(LibraryFile.MaxGames, acq.VisibleLibrary.Count);
            await RenderAsync(window, "limit-review", width, height);
            Mark("Read and render review");
            acq.ImportLibraryCommand.Execute(null);
            var vm = Assert.IsType<CollectionViewModel>(project.Content);
            Assert.Equal(LibraryFile.MaxGames, vm.Entries.Count);
            await RenderAsync(window, "limit-games", width, height);
            Mark("Create and render");
            await project.Session.FlushAsync();
            Mark("Finish saving");
            vm.Entries[^1].Status = GameStatus.Playing;
            Mark("Set last status");
            await project.Session.FlushAsync();
            await RenderAsync(window, "limit-edited", width, height);
            Mark("Save and render edit");
            Assert.True(await shell.CloseProjectAsync());
            watch.Restart();
            await shell.OpenProjectCommand.ExecuteAsync("Library");
            var opened = shell.Project!;
            opened.SelectedCollection = Assert.Single(opened.Collections);
            await RenderAsync(window, "limit-open", width, height);
            Mark("Reopen and render");
            var saved = opened.Session.Current.Collection(vm.Id);
            Assert.Equal(LibraryFile.MaxGames, saved.Entries.Length);
            Assert.Equal(GameStatus.Playing, saved.Entries[^1].Status);
            Assert.Equal(Enumerable.Range(1, LibraryFile.MaxGames).Select(id => new GameId(id)), saved.Entries.Select(e => e.Item));
            Assert.Equal(0, catalog.Calls);
            if (Environment.GetEnvironmentVariable("GTL_PREVIEW_IMAGES") is { Length: > 0 } path)
                await File.WriteAllLinesAsync(Path.Combine(path, "library-timings.txt"), timings);
        }
        finally
        {
            if (shell.Project != null) await shell.CloseProjectAsync();
            window.DataContext = null;
            window.Close();
            app.Dispose();
            root.Delete(true);
        }
    });

}
