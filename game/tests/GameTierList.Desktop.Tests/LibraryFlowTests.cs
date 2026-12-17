using System.Text.Json;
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
        using var app = new AppServices(root.FullName, new ReplayImporter(() => new PageHandler(), TimeSpan.FromSeconds(5)), catalog)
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
            root.Delete(true);
        }
    });

}
