using System.IO;
using System.Net;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GameTierList.Application.Session;
using GameTierList.Core;
using GameTierList.Desktop.Services;
using GameTierList.Desktop.ViewModels;
using GameTierList.Desktop.Views;
using GameTierList.Infrastructure;
using GameTierList.Infrastructure.Archives;
using GameTierList.Infrastructure.Storage;

namespace GameTierList.Desktop.Tests;

public sealed partial class GameFlowTests
{
    private sealed class PageHandler : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("s.team", request.RequestUri!.Host);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(DesktopHarness.Page(32), System.Text.Encoding.UTF8, "text/html"),
            });
        }
    }

    private sealed class Catalog : IOnlineDetails
    {
        public int Calls { get; private set; }
        public uint[] Requested { get; private set; } = [];
        public TaskCompletionSource? Hold { get; set; }
        public async Task<PortraitResults> PortraitsAsync(uint appId, DetailsProvider provider, string? key, CancellationToken token)
        {
            Calls++;
            if (Hold != null) await Hold.Task;
            if (provider == DetailsProvider.SteamGridDb && key == null) return new([], LookupIssue.InvalidKey);
            return provider == DetailsProvider.Steam ? new([Art(2)], LookupIssue.None) :
                new([.. Enumerable.Range(0, 3).Select(i => new Cover(Art(i).Pixels, i + 81))], LookupIssue.None);
        }
        public async Task<LookupReport> FindAsync(IReadOnlyList<DetailRequest> requests, DetailsProvider provider,
            string? apiKey, IProgress<LookupProgress>? progress, CancellationToken token)
        {
            Calls++;
            Assert.Equal(DetailsProvider.Steam, provider);
            Assert.Null(apiKey);
            if (Hold != null) await Hold.Task;
            string[] names = ["North Star", "Moon Atlas", "Tidal Drift", "Beyond", "Starfall", "Canopy", "Echo", "Solar Wind"];
            Requested = [.. requests.Select(r => r.AppId)];
            bool missing = requests.Any(r => r.NeedCover && r.AppId == 1004);
            return new LookupReport([.. requests.Select((r, i) => new GameDetails(r.AppId,
                r.NeedTitle ? names[i % names.Length] : null, r.NeedCover && r.AppId != 1004 ? Art(i) : null))],
                missing ? LookupIssue.Missing : LookupIssue.None, missing ? 1 : 0);
        }

        private static Cover Art(int i)
        {
            var bytes = new byte[Cover.ByteCount];
            int seed = i * 73 % 201;
            for (int y = 0; y < Cover.Height; y++)
            for (int x = 0; x < Cover.Width; x++)
            {
                int offset = (y * Cover.Width + x) * 3;
                int dx = x - 50 - seed / 2, dy = y - 70 - seed / 3;
                bool sun = dx * dx + dy * dy < 1500 + seed * 5;
                bool ridge = y > 115 + Math.Abs(x - seed) * .68;
                bool front = y > 180 + Math.Abs(x - (210 - seed)) * .45;
                bytes[offset] = (byte)(front ? 18 : ridge ? 42 : sun ? 255 : 30 + seed / 2 + y / 3);
                bytes[offset + 1] = (byte)(front ? 24 : ridge ? 80 : sun ? 236 : 125 - seed / 2 + y / 3);
                bytes[offset + 2] = (byte)(front ? 54 : ridge ? 100 : sun ? 190 : 220 - seed * .7);
            }
            return new(bytes);
        }
    }

    [Fact]
    public Task UnknownsAndCountReviewAreIndependentAndRefreshRequiresConsent() => Ui.RunAsync(async () =>
    {
        await using var harness = await DesktopHarness.CreateAsync();
        var project = harness.Project;
        var acquisition = project.Acquisition;
        acquisition.YearText = "2026";
        var file = Path.Combine(harness.ExportFolder, "annual.html");
        await File.WriteAllTextAsync(file, DesktopHarness.Page(5, mixed: true));
        await acquisition.ReadAsync(file, CancellationToken.None);
        Assert.True(acquisition.HasPreview, acquisition.Failure);
        Assert.True(acquisition.NeedsReview);
        var rows = acquisition.PreviewEntries;
        Assert.Equal(new bool?[] { true, false, null, false, true }, rows.Select(x => x.Include));
        acquisition.Reviewed = true;
        Assert.False(acquisition.CreateCommand.CanExecute(null));
        rows[2].AcceptCommand.Execute(null);
        rows[1].Include = rows[3].Include = true;
        acquisition.Reviewed = false;
        Assert.False(acquisition.CreateCommand.CanExecute(null));
        Assert.Empty(project.Session.Current.Collections);
        acquisition.Reviewed = true;
        acquisition.CreateCommand.Execute(null);
        var collection = Assert.IsType<CollectionViewModel>(project.Content);
        CollectionState Current() => project.Session.Current.Collection(collection.Id);
        Assert.Equal(5, Current().IncludedEntries.Count());
        collection.GamesOnlyCommand.Execute(null);
        Assert.Equal(new uint[] { 1001, 1005 }, Current().IncludedEntries.Select(x => x.Item.SteamId!.Value));
        Assert.IsType<SessionResult.Accepted>(project.Session.Undo());
        Assert.Equal(5, Current().IncludedEntries.Count());
        var before = Current();
        for (int i = 0; i < 2; i++)
        {
            collection.NewBoardName = $"Board {i + 1}";
            await collection.CreateBoardCommand.ExecuteAsync(null);
            var board = Assert.IsType<BoardViewModel>(project.Content);
            board.Drop(board.Unranked.Entries[0], board.Tiers[i], 0);
            Assert.NotNull(board.DuplicateEntry(before.Entries[0].Item));
            project.ShowCollection(collection.Id);
        }
        var original = project.Session.Current;
        Assert.Equal(2, original.Boards.Count);
        collection.CheckForUpdatesCommand.Execute(null);
        acquisition.YearText = "2025";
        await acquisition.ReadAsync(file, CancellationToken.None);
        Assert.False(acquisition.HasPreview);
        acquisition.YearText = "2026";
        await File.WriteAllTextAsync(file, DesktopHarness.Page(7, mixed: true));
        await acquisition.ReadAsync(file, CancellationToken.None);
        Assert.True(acquisition.HasPreview, acquisition.Failure);
        Assert.All(rows.Take(5), x => Assert.False(x.CanChoose));
        Assert.False(rows[5].Include);
        rows[6].Include = true;
        acquisition.Reviewed = true;
        harness.Dialogs.Answer = false;
        acquisition.CreateCommand.Execute(null);
        Assert.Same(original, project.Session.Current);
        harness.Dialogs.Answer = true;
        acquisition.CreateCommand.Execute(null);
        Assert.NotEqual(before.AppliedSnapshot, Current().AppliedSnapshot);
        foreach (var (id, pinned) in original.Boards)
            Assert.Same(pinned, project.Session.Current.Board(id));
        Assert.Equal<uint?>([1001, 1002, 1003, 1004, 1005, 1007], Current().Entries.Select(e => e.Item.SteamId));
        Assert.All(Current().Entries, e => Assert.True(e.Included));
        Assert.IsType<SessionResult.Accepted>(project.Session.Undo());
        Assert.Equal(before.AppliedSnapshot, Current().AppliedSnapshot);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task DelayedLookupHonorsCancellationAndManualEdits(bool cancel) => Ui.RunAsync(async () =>
    {
        var root = Directory.CreateTempSubdirectory("gt-lookup-");
        var catalog = new Catalog { Hold = new() };
        var app = new AppServices(root.FullName, new ReplayImporter(() => new PageHandler(), TimeSpan.FromSeconds(5)), catalog)
            { Dialogs = new FakeDialogs() };
        var shell = new ShellViewModel(app) { NewProjectName = "Local" };
        try
        {
            await shell.CreateProjectCommand.ExecuteAsync(null);
            var project = Assert.IsType<ProjectViewModel>(shell.Project);
            var acquisition = project.Acquisition;
            acquisition.YearText = "2026";
            var file = Path.Combine(root.FullName, "page.html");
            await File.WriteAllTextAsync(file, DesktopHarness.Page(3));
            await acquisition.ReadAsync(file, CancellationToken.None);
            acquisition.CreateCommand.Execute(null);
            var collection = Assert.IsType<CollectionViewModel>(project.Content);
            var task = collection.FetchDetailsCommand.ExecuteAsync(null);
            Assert.True(collection.IsFetchingDetails);
            collection.SelectedEntry = collection.Entries[0];
            Assert.True(collection.ChooseCoverCommand.CanExecute(null));
            collection.TitleOverrideText = "Manually chosen";
            collection.SetTitleOverrideCommand.Execute(null);
            if (cancel) collection.FetchDetailsCommand.Cancel();
            catalog.Hold.SetResult();
            await task;
            var saved = project.Session.Current.Collection(collection.Id);
            Assert.Equal("Manually chosen", saved.Entries[0].TitleOverride);
            Assert.Null(saved.Entries[0].LookupTitle);
            Assert.Equal(!cancel, saved.Entries[1].Cover != null);
            Assert.Equal(cancel ? null : "Moon Atlas", saved.Entries[1].LookupTitle);
            Assert.False(collection.IsFetchingDetails);
        }
        finally
        {
            catalog.Hold.TrySetResult();
            if (shell.Project != null) await shell.CloseProjectAsync();
            app.Dispose();
            root.Delete(true);
        }
    });

    [Theory]
    [InlineData(904, 530)]
    [InlineData(1044, 666)]
    [InlineData(1240, 820)]
    public Task PickerThroughOfflineReopen(int width, int height) => Ui.RunAsync(async () =>
    {
        var root = Directory.CreateTempSubdirectory("gt-play-");
        var handler = new PageHandler();
        var catalog = new Catalog();
        var dialogs = new FakeDialogs();
        var app = new AppServices(root.FullName, new ReplayImporter(() => handler, TimeSpan.FromSeconds(5)), catalog) { Dialogs = dialogs };
        var shell = new ShellViewModel(app);
        var window = new MainWindow { Width = width, Height = height, DataContext = shell };
        try
        {
            await RenderAsync(window, "projects", width, height);
            shell.NewProjectName = "Arcade";
            await shell.CreateProjectCommand.ExecuteAsync(null);
            var project = Assert.IsType<ProjectViewModel>(shell.Project);
            var acquisition = Assert.IsType<AcquisitionViewModel>(project.Content);
            await RenderAsync(window, "import", width, height);
            acquisition.Link = "https://s.team/y26/synthetic";
            Assert.Equal("2026", acquisition.YearText);
            Assert.Equal(0, handler.Calls);
            await acquisition.FetchCommand.ExecuteAsync(null);
            Assert.True(acquisition.HasPreview, acquisition.Failure);
            Assert.Equal(1, handler.Calls);
            Assert.Empty(project.Collections);
            acquisition.PreviewEntries[3].Include = false;
            await RenderAsync(window, "review", width, height);
            acquisition.CreateCommand.Execute(null);
            var collection = Assert.IsType<CollectionViewModel>(project.Content);
            Assert.Equal(31, collection.IncludedCount);
            Assert.Equal(31, collection.TotalCount);
            Assert.DoesNotContain(collection.Entries, e => e.Item.SteamId == 1004);
            Assert.Equal(0, catalog.Calls);
            Assert.Empty(acquisition.Link);
            collection.ToggleLookupCommand.Execute(null);
            await RenderAsync(window, "lookup", width, height);
            Assert.Equal(0, catalog.Calls);
            await collection.FetchDetailsCommand.ExecuteAsync(null);
            Assert.Equal(1, catalog.Calls);
            Assert.DoesNotContain(1004u, catalog.Requested);
            await Ui.UntilAsync(() => collection.Entries[0].Title == "North Star" && collection.Entries[0].HasCover, "looked up");
            collection.SearchText = "1002";
            Assert.Equal(1, collection.VisibleCount);
            collection.ExcludeVisibleCommand.Execute(null);
            await Ui.UntilAsync(() => collection.IncludedCount == 30, "exclude shown");
            collection.ClearFiltersCommand.Execute(null);
            collection.SelectedEntry = collection.Entries[0];
            if (!collection.InspectorOpen) collection.ToggleInspectorCommand.Execute(null);
            await project.Session.FlushAsync();
            await RenderAsync(window, "collection", width, height);
            collection.SetViewModeCommand.Execute(CollectionViewMode.List);
            await RenderAsync(window, "list", width, height);
            collection.NewBoardName = "Favorites";
            await collection.CreateBoardCommand.ExecuteAsync(null);
            var board = Assert.IsType<BoardViewModel>(project.Content);
            Assert.Equal(30, board.Unranked.Entries.Count);
            for (int i = 0; i < 10; i++)
            {
                var tier = board.Tiers[i % 4];
                board.Drop(board.Unranked.Entries[0], tier, tier.Entries.Count);
                await Ui.UntilAsync(() => board.Unranked.Entries.Count == 29 - i, "rank");
            }
            Assert.IsType<SessionResult.Accepted>(project.Session.Undo());
            Assert.IsType<SessionResult.Accepted>(project.Session.Redo());
            await project.Session.FlushAsync();
            var before = project.Session.Current.Board(board.Id);
            await RenderAsync(window, "board", width, height);
            var output = Path.Combine(root.FullName, "ranking.png");
            dialogs.SaveFile = output;
            await board.ExportPngCommand.ExecuteAsync(null);
            Assert.True(File.Exists(output), project.Status);
            var archive = Path.Combine(root.FullName, "copy.gamerankx");
            dialogs.SaveFile = archive;
            await project.ExportProjectCommand.ExecuteAsync(null);
            Assert.True(File.Exists(archive), project.Status);
            var clone = Path.Combine(root.FullName, "clone");
            await ProjectArchiveImporter.ImportAsync(archive, clone, ArchiveLimits.Default, CancellationToken.None);
            await using (var store = await SqliteProjectStore.OpenAsync(clone, CancellationToken.None))
            {
                var copy = await store.LoadAsync(CancellationToken.None);
                Assert.Equal(before.Entries.ToArray(), Assert.Single(copy.Boards).Entries.ToArray());
                var sourceRows = Assert.Single(copy.Snapshots.Values);
                Assert.Equal(32, sourceRows.FullRegularCount);
                Assert.Equal(31, sourceRows.Rows.Length);
                Assert.DoesNotContain(sourceRows.Rows, row => row.Item.SteamId == 1004);
                Assert.Equal(4, sourceRows.Rows[3].Annual!.SourceOrdinal);
            }
            Assert.True(await shell.CloseProjectAsync());
            await shell.OpenProjectCommand.ExecuteAsync("Arcade");
            var reopened = Assert.IsType<ProjectViewModel>(shell.Project);
            var state = reopened.Session.Current;
            var restored = state.Board(board.Id);
            Assert.Equal(before.Entries.ToArray(), restored.Entries.ToArray());
            foreach (var t in before.Tiers) Assert.Equal(before.Placements[t.Id].ToArray(), restored.Placements[t.Id].ToArray());
            Assert.NotNull(restored.Entries[0].PinnedCover);
            var source = state.Collection(collection.Id);
            Assert.Equal("North Star", state.ResolveTitle(source, source.Entries[0]).Text);
            Assert.Equal(0, state.Observation(source.Entries[0].AcceptedOccurrence).Annual!.TotalSessions);
            Assert.False(source.Entries[1].Included);
            Assert.Equal(1, handler.Calls);
            Assert.Equal(1, catalog.Calls);
        }
        finally
        {
            if (shell.Project != null) await shell.CloseProjectAsync();
            app.Dispose();
            window.DataContext = null;
            window.Close();
            root.Delete(true);
        }
    });

    private static async Task RenderAsync(MainWindow window, string name, int width, int height)
    {
        var root = (FrameworkElement)window.Content;
        var size = new Size(width, height);
        for (int i = 0; i < 4; i++)
        {
            root.Measure(size);
            root.Arrange(new Rect(size));
            root.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        }
        // WPF rounds layout to the host DPI, including in a detached window.
        Assert.InRange(Math.Abs(width - root.RenderSize.Width), 0, 0.5);
        Assert.InRange(Math.Abs(height - root.RenderSize.Height), 0, 0.5);
        if (Environment.GetEnvironmentVariable("GTL_PREVIEW_IMAGES") is not { Length: > 0 } path) return;
        Directory.CreateDirectory(path);
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(root);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var output = File.Create(Path.Combine(path, $"{name}-{width}.png"));
        encoder.Save(output);
    }
}
