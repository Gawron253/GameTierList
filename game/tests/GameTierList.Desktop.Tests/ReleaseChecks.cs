using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using GameTierList.Application.Session;
using GameTierList.Application.Storage;
using GameTierList.Core;
using GameTierList.Desktop.Services;
using GameTierList.Desktop.ViewModels;
using GameTierList.Infrastructure;
using GameTierList.Infrastructure.Storage;

namespace GameTierList.Desktop.Tests;

public sealed partial class GameFlowTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task ReleaseCloseWaitsForRecovery(bool retry) => Ui.RunAsync(async () =>
    {
        HeldCommitStore? store = null;
        await using var harness = await DesktopHarness.CreateAsync(wrapStore: inner => store = new HeldCommitStore(inner));
        var project = harness.Project;
        var collection = await harness.CreateCollectionAsync(false);
        await project.Session.FlushAsync();
        var original = harness.Collection(collection);
        var release = store!.Hold();
        store.FailOnce();
        try
        {
            collection.Entries[1].Status = GameStatus.Dropped;
            collection.Entries[2].Included = false;
        }
        finally { release(); }
        var pending = harness.Collection(collection);
        Assert.Equal(GameStatus.Dropped, pending.Entries[1].Status);
        Assert.False(pending.Entries[2].Included);
        Assert.False(await project.PrepareToCloseAsync());
        Assert.True(project.EditsSuspended);
        await Assert.ThrowsAsync<ProjectStoreException>(() =>
            SqliteProjectStore.OpenAsync(harness.ProjectDirectory, CancellationToken.None));
        if (retry) Assert.True(await project.RetrySaveForCloseAsync());
        else await project.DiscardForCloseAsync();
        await harness.ReopenAsync();
        Assert.Equal((retry ? pending : original).Entries.ToArray(), harness.Collection(collection).Entries.ToArray());
    });

    [Theory]
    [InlineData(904, 530)]
    [InlineData(1240, 820)]
    public Task ReleaseTwoBoardsAndReview(int width, int height) => Ui.RunAsync(async () =>
    {
        var root = Directory.CreateTempSubdirectory("gt-release-");
        var handler = new PageHandler();
        var catalog = new Catalog();
        var dialogs = new FakeDialogs();
        AppServices Services() => new(root.FullName, new ReplayImporter(() => handler, TimeSpan.FromSeconds(5)), catalog)
            { Dialogs = dialogs };
        var app = Services();
        var shell = new ShellViewModel(app) { NewProjectName = "Weekend" };
        var window = new MainWindow { Width = width, Height = height, DataContext = shell };
        try
        {
            shell.SetThemeCommand.Execute(AppTheme.Light);
            await shell.CreateProjectCommand.ExecuteAsync(null);
            var project = Assert.IsType<ProjectViewModel>(shell.Project);
            var acq = project.Acquisition;
            acq.Link = "https://s.team/y26/synthetic";
            await acq.FetchCommand.ExecuteAsync(null);
            acq.CreateCommand.Execute(null);
            var first = Assert.IsType<CollectionViewModel>(project.Content);
            first.SelectedEntry = first.Entries[0];
            first.TitleOverrideText = "Coastal lights 🌊";
            first.SetTitleOverrideCommand.Execute(null);
            string imagePath = Path.Combine(root.FullName, "local.jpg");
            await File.WriteAllBytesAsync(imagePath, DesktopHarness.Jpeg(151));
            first.ChooseCoverCommand.Execute(null);
            await first.PreviewFileAsync(imagePath);
            await first.ApplyPortraitCommand.ExecuteAsync(null);
            first.NewBoardName = "Ranked";
            await first.CreateBoardCommand.ExecuteAsync(null);
            var a = Assert.IsType<BoardViewModel>(project.Content);
            var shared = new GameId(1001);
            a.Drop(a.Unranked.Entries[0], a.Tiers[0], 0);
            project.NewCollectionCommand.Execute(null);
            var page = Path.Combine(root.FullName, "saved.html");
            await File.WriteAllTextAsync(page, DesktopHarness.Page(32, mixed: true));
            acq.YearText = "2026";
            acq.CountText = "32";
            await acq.ReadAsync(page, CancellationToken.None);
            Assert.True(acq.HasPreview, acq.Failure);
            Assert.True(acq.NeedsReview);
            acq.CollectionName = "Autumn";
            acq.ReviewSearch = "1002";
            acq.ReviewKind = "Demo";
            acq.ReviewKind = null!; // A detached selector can briefly lose its selection.
            Assert.Equal("Demo", acq.ReviewKind);
            Assert.Single(acq.ReviewRows).Include = true;
            acq.ReviewSearch = "nothing";
            Assert.Empty(acq.ReviewRows);
            Assert.Equal(1, acq.UndecidedCount);
            Assert.True(acq.HasUndecided);
            Assert.False(acq.CreateCommand.CanExecute(null));
            acq.UndecidedOnly = true;
            var unknown = Assert.Single(acq.ReviewRows);
            Assert.Equal<uint?>(1003, unknown.Observation.Item.SteamId);
            await RenderAsync(window, "review-decisions", width, height);
            var rootView = (FrameworkElement)window.Content;
            var skip = FindChildren<Button>(rootView).Single(b => b.Command == unknown.SkipCommand);
            Assert.Contains("Skip Steam App 1003", new ButtonAutomationPeer(skip).GetName(), StringComparison.Ordinal);
            Assert.True(skip.Focusable && skip.IsEnabled);
            skip.Command.Execute(null);
            Assert.False(acq.UndecidedOnly);
            Assert.False(acq.HasUndecided);
            Assert.Equal(32, acq.ReviewRows.Count);
            Assert.True(acq.PreviewEntries[1].Include);
            Assert.False(acq.CreateCommand.CanExecute(null));
            acq.Reviewed = true;
            acq.CreateCommand.Execute(null);
            var second = Assert.IsType<CollectionViewModel>(project.Content);
            second.NewBoardName = "Second opinion";
            await second.CreateBoardCommand.ExecuteAsync(null);
            var b = Assert.IsType<BoardViewModel>(project.Content);
            b.Drop(b.Unranked.Entries[0], b.Tiers[2], 0);
            await project.Session.FlushAsync();
            var before = project.Session.Current;
            Assert.Equal(2, before.Collections.Count);
            Assert.Equal(2, before.Boards.Count);
            Assert.Equal(a.Tiers[0].Id, before.Board(a.Id).TierOf(shared));
            Assert.Equal(b.Tiers[2].Id, before.Board(b.Id).TierOf(shared));
            Assert.NotNull(before.Collection(first.Id).Entry(shared).Cover);
            Assert.Null(before.Collection(second.Id).Entry(shared).Cover);
            Assert.True(await shell.CloseProjectAsync());
            window.DataContext = null;
            app.Dispose();
            app = Services();
            shell = new ShellViewModel(app);
            window.DataContext = shell;
            Assert.Equal(AppTheme.Light, shell.Theme);
            await shell.OpenProjectCommand.ExecuteAsync("Weekend");
            var saved = shell.Project!.Session.Current;
            foreach (var board in before.Boards.Values)
            {
                var copy = saved.Board(board.Id);
                Assert.Equal(board.Entries.ToArray(), copy.Entries.ToArray());
                Assert.Equal(board.Tiers.ToArray(), copy.Tiers.ToArray());
                foreach (var tier in board.Tiers)
                    Assert.Equal(board.Placements[tier.Id].ToArray(), copy.Placements[tier.Id].ToArray());
            }
            foreach (var source in before.Collections.Values)
                Assert.Equal(source.Entries.ToArray(), saved.Collection(source.Id).Entries.ToArray());
            Assert.Equal(1, handler.Calls);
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
}
