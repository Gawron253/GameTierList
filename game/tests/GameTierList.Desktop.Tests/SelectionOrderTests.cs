using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using GameTierList.Application.Session;
using GameTierList.Core;
using GameTierList.Desktop.Services;
using GameTierList.Desktop.ViewModels;
using GameTierList.Infrastructure;
using Microsoft.Data.Sqlite;

namespace GameTierList.Desktop.Tests;

public sealed partial class GameFlowTests
{
    private static readonly string[] ManualTitles = ["Arcade", "Beta", "Canopy", "Delta"];

    [Fact]
    public Task StatusFilterAndSortUseTheSameVisibleGamesOnManualBoards() => Ui.RunAsync(async () =>
    {
        await using var harness = await DesktopHarness.CreateAsync();
        harness.Dialogs.PromptResult = "Backlog";
        harness.Project.Acquisition.CreateManualCommand.Execute(null);
        var collection = Assert.IsType<CollectionViewModel>(harness.Project.Content);
        foreach (var title in ManualTitles)
        {
            collection.NewGameTitle = title;
            collection.AddGameCommand.Execute(null);
        }
        collection.Entries[0].Status = GameStatus.Completed;
        collection.Entries[1].Status = GameStatus.Playing;
        collection.Entries[2].Status = GameStatus.Completed;
        collection.Entries[3].Status = GameStatus.Backlog;
        collection.SortBy(GameColumn.Status);
        Assert.Equal(["Delta", "Beta", "Arcade", "Canopy"], collection.View.Cast<EntryViewModel>().Select(e => e.Title));
        collection.ProgressFilter = nameof(GameStatus.Completed);
        collection.SortBy(GameColumn.Title);
        collection.SortBy(GameColumn.Title);
        collection.NewBoardName = "Completed";
        await collection.CreateBoardCommand.ExecuteAsync(null);
        var board = Assert.Single(harness.Session.Current.Boards.Values);
        Assert.Equal(["Canopy", "Arcade"], board.Entries.Select(e => e.PinnedTitle));
        Assert.Equal(4, harness.Collection(collection).Entries.Length);
    });

    [Fact]
    public Task CheckedGamesAloneReachStorageAndLaterReplayUpdates() => Ui.RunAsync(async () =>
    {
        await using var harness = await DesktopHarness.CreateAsync();
        var acq = harness.Project.Acquisition;
        acq.YearText = "2026";
        var page = Path.Combine(harness.ExportFolder, "annual.html");
        await File.WriteAllTextAsync(page, DesktopHarness.Page(8, mixed: true));
        await acq.ReadAsync(page, CancellationToken.None);
        var rows = acq.PreviewEntries;
        rows[1].Include = rows[3].Include = true;
        rows[0].Include = false;
        acq.GamesOnly = true;
        Assert.Equal<uint?>([1001, 1003, 1005, 1006, 1007, 1008], acq.ReviewRows.Select(r => r.Observation.Item.SteamId));
        Assert.False(rows[1].Include);
        Assert.False(rows[3].Include);
        Assert.False(acq.CreateCommand.CanExecute(null));
        acq.GamesOnly = false;
        Assert.True(rows[1].Include);
        Assert.True(rows[3].Include);
        acq.GamesOnly = true;
        acq.Reviewed = true;
        Assert.False(acq.CreateCommand.CanExecute(null));
        rows[2].SkipCommand.Execute(null);
        acq.ReviewSearch = "1006";
        Assert.Single(acq.ReviewRows).Include = false;
        acq.Reviewed = false;
        Assert.False(acq.CreateCommand.CanExecute(null));
        acq.Reviewed = true;
        acq.CreateCommand.Execute(null);
        var collection = Assert.IsType<CollectionViewModel>(harness.Project.Content);
        var key = collection.Id;
        Assert.Equal<uint?>([1005, 1007, 1008], collection.Entries.Select(e => e.Item.SteamId));
        collection.Entries[1].Included = false;
        await harness.ReopenAsync();
        var saved = harness.Session.Current.Collection(key);
        Assert.Equal<uint?>([1005, 1007, 1008], saved.Entries.Select(e => e.Item.SteamId));
        Assert.False(saved.Entries[1].Included);
        var snapshot = harness.Session.Current.Snapshots[saved.AppliedSnapshot];
        Assert.Equal(8, snapshot.GamesPlayed);
        Assert.True(snapshot.Reviewed);
        Assert.Equal(5, snapshot.FullRegularCount);
        Assert.Equal<int>([4, 6, 7], snapshot.Rows.Select(r => r.Annual!.SourceOrdinal));
        using (var db = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(harness.ProjectDirectory, "project.sqlite"),
            Mode = SqliteOpenMode.ReadOnly, Pooling = false,
        }.ToString()))
        {
            db.Open();
            using var query = db.CreateCommand();
            query.CommandText = "SELECT group_concat(app_id, ',') FROM (SELECT app_id FROM items ORDER BY app_id)";
            Assert.Equal("1005,1007,1008", query.ExecuteScalar());
        }
        harness.Project.ShowCollection(key);
        Assert.IsType<CollectionViewModel>(harness.Project.Content).CheckForUpdatesCommand.Execute(null);
        var update = harness.Project.Acquisition;
        await update.ReadAsync(page, CancellationToken.None);
        Assert.False(update.PreviewEntries[0].Include);
        update.PreviewEntries[2].SkipCommand.Execute(null);
        update.PreviewEntries[5].Include = true;
        update.Reviewed = true;
        harness.Dialogs.Answer = true;
        update.CreateCommand.Execute(null);
        var result = harness.Session.Current.Collection(key);
        Assert.Equal<uint?>([1005, 1007, 1008, 1006], result.Entries.Select(e => e.Item.SteamId));
        Assert.False(result.Entries[1].Included);
        var updateRows = harness.Session.Current.Snapshots[result.AppliedSnapshot].Rows;
        Assert.Equal<int>([4, 5, 6, 7], updateRows.Select(row => row.Annual!.SourceOrdinal));
    });

    [Theory]
    [InlineData(904, 530)]
    [InlineData(1240, 820)]
    public Task CollectionViewSeedsBoardAndReordersExistingTrayOnlyOnRequest(int width, int height) => Ui.RunAsync(async () =>
    {
        var root = Directory.CreateTempSubdirectory("gt-order-");
        var dialogs = new FakeDialogs { PromptResult = "My picks" };
        using var app = new AppServices(root.FullName, new ReplayImporter(() => new PageHandler(), TimeSpan.FromSeconds(5)), new Catalog())
            { Dialogs = dialogs };
        var shell = new ShellViewModel(app) { NewProjectName = "Arcade" };
        var window = new MainWindow { Width = width, Height = height, DataContext = shell };
        try
        {
            await shell.CreateProjectCommand.ExecuteAsync(null);
            var project = Assert.IsType<ProjectViewModel>(shell.Project);
            var review = project.Acquisition;
            review.Link = "https://s.team/y26/synthetic";
            await review.FetchCommand.ExecuteAsync(null);
            foreach (var row in review.PreviewEntries) row.Include = false;
            Assert.False(review.CreateCommand.CanExecute(null));
            foreach (var row in review.PreviewEntries.Skip(1)) row.Include = true;
            await RenderAsync(window, "review-before-skip", width, height);
            var skip = FindChildren<CheckBox>((FrameworkElement)window.Content)
                .Single(x => x.Content as string == "Skip demos & playtests");
            skip.SetCurrentValue(ToggleButton.IsCheckedProperty, true);
            Assert.True(review.GamesOnly);
            await RenderAsync(window, "review-selected", width, height);
            review.CreateCommand.Execute(null);
            var vm = Assert.IsType<CollectionViewModel>(project.Content);
            Assert.False(project.Session.Current.Snapshots.Values.Single().Reviewed);
            vm.InspectorOpen = false;
            vm.ViewMode = CollectionViewMode.Grid;
            vm.Entries[4].Included = false;
            vm.SessionsFilter = "2..28";
            await RenderAsync(window, "unsorted-grid", width, height);
            var sort = FindChildren<Button>((FrameworkElement)window.Content)
                .Single(x => AutomationProperties.GetName(x) == "Sort collection");
            var menu = Assert.IsType<ContextMenu>(sort.ContextMenu);
            menu.DataContext = vm;
            var sessions = menu.Items.OfType<MenuItem>().Single(x => x.CommandParameter is GameColumn.Sessions);
            Assert.Same(vm.SortByCommand, sessions.Command);
            sessions.Command.Execute(sessions.CommandParameter);
            sessions.Command.Execute(sessions.CommandParameter);
            await RenderAsync(window, "board-source", width, height);
            Assert.Equal(27, vm.VisibleCount);
            Assert.Equal(26, vm.VisibleIncludedCount);
            await vm.PromptCreateBoardCommand.ExecuteAsync(null);
            var board = Assert.IsType<BoardViewModel>(project.Content);
            BoardState Current() => project.Session.Current.Board(board.Id);
            var expected = Enumerable.Range(1003, 27).Where(x => x != 1006).Reverse().ToArray();
            static int[] Order(BoardState b) => b.Unranked.Select(k => (int)k.Item.SteamId!.Value).ToArray();
            Assert.Equal(expected, Order(Current()));
            project.ShowCollection(vm.Id);
            dialogs.CheckPromptOption = true;
            dialogs.PromptResult = "Matches first";
            await vm.PromptCreateBoardCommand.ExecuteAsync(null);
            var secondId = Assert.IsType<BoardViewModel>(project.Content).Id;
            var second = project.Session.Current.Board(secondId);
            Assert.Equal<int>([.. expected, 1002, 1030, 1031, 1032], Order(second));
            project.ShowBoard(board.Id);
            board.Drop(board.Unranked.Entries[0], board.Tiers[0], 0);
            Assert.NotNull(board.DuplicateEntry(new GameId(1004)));
            var before = Current();
            project.ShowCollection(vm.Id);
            vm.ClearFiltersCommand.Execute(null);
            vm.ClearSortCommand.Execute(null);
            vm.AppIdFilter = "1003..1005";
            vm.SortBy(GameColumn.AppID);
            project.ShowBoard(board.Id);
            Assert.Same(before, Current());
            await RenderAsync(window, "before-order", width, height);
            var useOrder = FindChildren<Button>((FrameworkElement)window.Content)
                .Single(x => x.Content as string == "Use collection order…");
            Assert.Same(board.UseCollectionOrderCommand, useOrder.Command);
            board.UseCollectionOrderCommand.Execute(null);
            Assert.Same(before, Current());
            dialogs.Answer = true;
            board.UseCollectionOrderCommand.Execute(null);
            var reordered = Current();
            Assert.Equal<int>([1003, 1004, 1004, 1005, .. expected.Skip(1).Where(i => i > 1005)], Order(reordered));
            Assert.Equal(before.Placements[board.Tiers[0].Id!.Value], reordered.Placements[board.Tiers[0].Id!.Value]);
            Assert.Equal(before.Entries.OrderBy(e => e.Item.SteamId), reordered.Entries.OrderBy(e => e.Item.SteamId));
            Assert.IsType<SessionResult.Accepted>(project.Session.Undo());
            Assert.Equal(Order(before), Order(Current()));
            Assert.IsType<SessionResult.Accepted>(project.Session.Redo());
            Assert.Equal(Order(reordered), Order(Current()));
            await RenderAsync(window, "ordered-tray", width, height);
            Assert.True(await shell.CloseProjectAsync());
            await shell.OpenProjectCommand.ExecuteAsync("Arcade");
            var reopened = Assert.IsType<ProjectViewModel>(shell.Project).Session.Current;
            Assert.Equal(Order(reordered), Order(reopened.Board(board.Id)));
            Assert.Equal(Order(second), Order(reopened.Board(secondId)));
            Assert.Equal<uint?>(Enumerable.Range(1002, 31).Select(n => (uint?)n), reopened.Collection(vm.Id).Entries.Select(e => e.Item.SteamId));
            Assert.False(reopened.Snapshots.Values.Single().Reviewed);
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
