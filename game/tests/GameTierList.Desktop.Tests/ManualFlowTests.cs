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
    public Task ManualAndReplayCollections(int width, int height) => Ui.RunAsync(async () =>
    {
        var root = Directory.CreateTempSubdirectory("gt-manual-");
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
            acq.CreateManualCommand.Execute(null);
            var vm = Assert.IsType<CollectionViewModel>(project.Content);
            void Add(string name, string appId = "")
            {
                vm.NewGameTitle = name;
                vm.NewAppId = appId;
                vm.AddGameCommand.Execute(null);
            }
            Add("Island");
            Add("Island");
            Assert.Single(vm.Entries);
            dialogs.Answer = true;
            Add("Island");
            Assert.NotEqual(vm.Entries[0].Item, vm.Entries[1].Item);
            await vm.FetchDetailsCommand.ExecuteAsync(null);
            Assert.Equal(0, catalog.Calls);
            Add("Bad", "0");
            dialogs.Answer = false;
            Add("", "1001");
            Assert.Equal(2, vm.Entries.Count);
            dialogs.Answer = true;
            Add("", "1001");
            Add("Duplicate", "1001");
            Assert.Equal(3, vm.Entries.Count);
            Assert.Contains("already", vm.AddMessage, StringComparison.Ordinal);
            Add("Cloud Garden");
            await vm.FetchDetailsCommand.ExecuteAsync(null);
            Assert.Equal(1, catalog.Calls);
            await Ui.UntilAsync(() => vm.Entries[2].HasCover, "Steam-only result");
            Assert.Equal("North Star", vm.Entries[2].Title);
            Assert.False(vm.Entries[0].HasCover);
            Assert.True(vm.MoveEntryTo(vm.Entries[2], 0));
            vm.Entries[1].Status = GameStatus.Backlog;
            vm.Entries[2].Status = GameStatus.Dropped;
            vm.Entries[3].Status = GameStatus.Playing;
            vm.SelectedEntry = vm.Entries[0];
            vm.SelectedEntry.Status = GameStatus.Completed;
            vm.SelectedEntry.Replaying = true;
            vm.SelectedEntry.Perfect = true;
            Assert.IsType<SessionResult.Accepted>(project.Session.Undo());
            await Ui.UntilAsync(() => !vm.Entries[0].Perfect, "undo indicator");
            Assert.True(vm.Entries[0].Replaying);
            Assert.IsType<SessionResult.Accepted>(project.Session.Redo());
            await Ui.UntilAsync(() => vm.Entries[0].Perfect, "redo indicator");
            vm.ProgressFilter = "Completed";
            vm.PerfectOnly = vm.ReplayingOnly = true;
            Assert.Equal(1, vm.VisibleCount);
            vm.ClearFiltersCommand.Execute(null);
            vm.ViewMode = CollectionViewMode.List;
            vm.InspectorOpen = width > 1000;
            vm.DismissDetailsStatusCommand.Execute(null);
            await RenderAsync(window, "manual-games", width, height);
            vm.NewBoardName = "Top picks";
            await vm.CreateBoardCommand.ExecuteAsync(null);
            var board = Assert.IsType<BoardViewModel>(project.Content);
            var local = vm.Entries[1].Item;
            Assert.Null(local.SteamId);
            board.Drop(board.Unranked.Entries[1], board.Tiers[1], 0);
            Assert.NotNull(board.DuplicateEntry(local));
            var pinned = project.Session.Current.Board(board.Id);
            var manual = project.Session.Current.Collection(vm.Id);
            Assert.Null(manual.Context.Year);
            Assert.All(manual.Entries, x => Assert.Null(project.Session.Current.Observation(x.AcceptedOccurrence).Annual));
            project.NewCollectionCommand.Execute(null);
            acq.Link = "https://s.team/y26/synthetic";
            await acq.FetchCommand.ExecuteAsync(null);
            acq.CreateCommand.Execute(null);
            var replay = Assert.IsType<CollectionViewModel>(project.Content);
            Assert.Equal(vm.Entries[0].Item, replay.Entries[0].Item);
            Assert.Equal(GameStatus.Unset, replay.Entries[0].Status);
            replay.Entries[0].Status = GameStatus.Playing;
            replay.ProgressFilter = "Playing";
            Assert.Equal(1, replay.VisibleCount);
            Assert.Equal(GameStatus.Completed, vm.Entries[0].Status);
            Assert.Same(pinned, project.Session.Current.Board(board.Id));
            dialogs.SaveFile = Path.Combine(root.FullName, "copy.gamerankx");
            await project.ExportProjectCommand.ExecuteAsync(null);
            var dest = Path.Combine(root.FullName, "clone");
            await ProjectArchiveImporter.ImportAsync(dialogs.SaveFile, dest, ArchiveLimits.Default, CancellationToken.None);
            await using (var store = await SqliteProjectStore.OpenAsync(dest, CancellationToken.None))
            {
                var copy = ProjectState.FromData(await store.LoadAsync(CancellationToken.None));
                Assert.Equal(manual.Entries.ToArray(), copy.Collection(vm.Id).Entries.ToArray());
                Assert.Equal(pinned.Entries.ToArray(), copy.Board(board.Id).Entries.ToArray());
            }
            Assert.True(await shell.CloseProjectAsync());
            await shell.OpenProjectCommand.ExecuteAsync("Library");
            var saved = Assert.IsType<ProjectViewModel>(shell.Project).Session.Current;
            Assert.Equal(manual.Entries.ToArray(), saved.Collection(vm.Id).Entries.ToArray());
            Assert.Equal(GameStatus.Playing, saved.Collection(replay.Id).Entries[0].Status);
            Assert.Equal(2, saved.Board(board.Id).CopiesOf(local).Length);
            Assert.Equal(pinned.Tiers[1].Id, saved.Board(board.Id).TierOf(local));
            Assert.Equal(1, catalog.Calls);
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
    public Task LocalGameExportsAndArchiveOnlyBackup() => Ui.RunAsync(async () =>
    {
        await using var harness = await DesktopHarness.CreateAsync();
        harness.Dialogs.PromptResult = "Independent games";
        var project = harness.Project;
        project.Acquisition.CreateManualCommand.Execute(null);
        var vm = Assert.IsType<CollectionViewModel>(project.Content);
        vm.NewGameTitle = "Garden";
        vm.AddGameCommand.Execute(null);
        var item = vm.Entries.Single().Item;
        foreach (byte shade in new byte[] { 70, 180 })
        {
            var path = Path.Combine(harness.ExportFolder, $"image-{shade}.jpg");
            await File.WriteAllBytesAsync(path, DesktopHarness.Jpeg(shade));
            vm.ChooseCoverCommand.Execute(null);
            await vm.PreviewFileAsync(path);
            await vm.ApplyPortraitCommand.ExecuteAsync(null);
        }
        var state = project.Session.Current;
        var source = state.Collection(vm.Id);
        var original = Assert.IsType<CoverProvenance>(source.Entry(item).Original);
        var manifest = await SelectedCoverExporter.ExportAsync(source, e => state.ResolveTitle(source, e).Text,
            state.Assets, project.Services.Assets, Path.Combine(harness.ExportFolder, "art"), CancellationToken.None);
        var row = Assert.Single(manifest.Entries);
        Assert.Null(row.SteamAppId);
        Assert.Equal(item.LocalId, row.LocalId);
        Assert.Equal(source.Entry(item).Cover!.Asset.Value, row.AssetHash);
        Assert.NotEqual(original.Asset.Value, row.AssetHash);
        harness.Dialogs.SaveFile = Path.Combine(harness.ExportFolder, "copy.gamerankx");
        await project.ExportProjectCommand.ExecuteAsync(null);
        var clone = Path.Combine(harness.ExportFolder, "restored");
        await ProjectArchiveImporter.ImportAsync(harness.Dialogs.SaveFile, clone, ArchiveLimits.Default, CancellationToken.None);
        await using var store = await SqliteProjectStore.OpenAsync(clone, CancellationToken.None);
        var copy = ProjectState.FromData(await store.LoadAsync(CancellationToken.None));
        Assert.Equal(original, copy.Collection(vm.Id).Entry(item).Original);
        Assert.True(File.Exists(Path.Combine(clone, copy.Assets[original.Asset].RelativePath)));
    });

    [Fact]
    public async Task CurrentHeaderIsReadableBeforeFirstClose()
    {
        var root = Directory.CreateTempSubdirectory("gt-header-");
        try
        {
            await using var store = await SqliteProjectStore.CreateAsync(root.FullName, CancellationToken.None);
            using var file = new FileStream(Path.Combine(root.FullName, SqliteProjectStore.DatabaseFileName),
                FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            file.Position = 60;
            var bytes = new byte[4];
            file.ReadExactly(bytes);
            Assert.Equal(4, System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes));
        }
        finally { root.Delete(true); }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(99)]
    public async Task ForeignSchemaUntouched(int version)
    {
        var root = Directory.CreateTempSubdirectory("gt-format-");
        try
        {
            var path = Path.Combine(root.FullName, SqliteProjectStore.DatabaseFileName);
            using (var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString()))
            {
                db.Open();
                using var command = db.CreateCommand();
                command.CommandText = $"PRAGMA user_version={version}; CREATE TABLE synthetic(id INTEGER);";
                command.ExecuteNonQuery();
            }
            var before = File.ReadAllBytes(path);
            await Assert.ThrowsAsync<ProjectStoreException>(() => SqliteProjectStore.OpenAsync(root.FullName, CancellationToken.None));
            Assert.Equal(before, File.ReadAllBytes(path));
            Assert.Single(root.GetFiles());
        }
        finally { root.Delete(true); }
    }

    [Theory]
    [InlineData("UPDATE collection_entries SET info = X'7B'")]
    [InlineData("UPDATE collection_entries SET info = CAST('{}' AS BLOB)")]
    [InlineData("DROP TABLE collection_entries")]
    public Task DamagedProjectsReportFailureAndReleaseTheLock(string damage) => Ui.RunAsync(async () =>
    {
        var root = Directory.CreateTempSubdirectory("gt-damage-");
        var app = new AppServices(root.FullName) { Dialogs = new FakeDialogs { PromptResult = "Weekend" } };
        var shell = new ShellViewModel(app) { NewProjectName = "Library" };
        try
        {
            await shell.CreateProjectCommand.ExecuteAsync(null);
            var project = Assert.IsType<ProjectViewModel>(shell.Project);
            project.Acquisition.CreateManualCommand.Execute(null);
            var vm = Assert.IsType<CollectionViewModel>(project.Content);
            vm.NewGameTitle = "Island";
            vm.AddGameCommand.Execute(null);
            Assert.True(await shell.CloseProjectAsync());
            var folder = Path.Combine(app.ProjectsFolder, "Library");
            var file = Path.Combine(folder, SqliteProjectStore.DatabaseFileName);
            await using (var db = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = file, Mode = SqliteOpenMode.ReadWrite, Pooling = false
            }.ToString()))
            {
                db.Open();
                using var cmd = db.CreateCommand();
                cmd.CommandText = damage;
                Assert.True(cmd.ExecuteNonQuery() >= 0);
            }
            await shell.OpenProjectCommand.ExecuteAsync("Library");
            Assert.Null(shell.Project);
            Assert.Contains("could not be opened", shell.Status, StringComparison.Ordinal);
            Assert.False(File.Exists(Path.Combine(folder, SqliteProjectStore.LockFileName)));
            await using var opened = await SqliteProjectStore.OpenAsync(folder, CancellationToken.None);
        }
        finally
        {
            if (shell.Project != null) await shell.CloseProjectAsync();
            app.Dispose();
            root.Delete(true);
        }
    });
}
