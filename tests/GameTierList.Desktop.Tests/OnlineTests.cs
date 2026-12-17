using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using GameTierList.Core;
using GameTierList.Infrastructure;
using GameTierList.Infrastructure.Data;
using Xunit;

namespace GameTierList.Desktop.Tests;

public sealed partial class ReplayWindowTests
{
    private const string FakeKey = "synthetic-key-for-tests";

    private sealed record LookupCall(DetailRequest[] Requests, DetailsProvider Provider, string? Key,
        IProgress<LookupProgress>? Progress, CancellationToken Token);

    private sealed class FakeOnline : IOnlineDetails
    {
        internal List<LookupCall> Calls { get; } = [];
        internal Func<LookupCall, Task<LookupReport>> Reply { get; set; } = _ => throw new InvalidOperationException("Unexpected lookup");

        public Task<LookupReport> FindAsync(IReadOnlyList<DetailRequest> requests, DetailsProvider provider,
            string? apiKey, IProgress<LookupProgress>? progress, CancellationToken token)
        {
            var call = new LookupCall([.. requests], provider, apiKey, progress, token);
            Calls.Add(call);
            return Reply(call);
        }
    }

    private static Cover Grid(byte shade, long? id)
    {
        var pixels = new byte[Cover.ByteCount];
        for (int i = 0; i < pixels.Length; i++)
            pixels[i] = (i % 3) switch { 0 => shade, 1 => (byte)(i / (Cover.Width * 6)), _ => 170 };
        return new(pixels, id);
    }

    private static Task ReadSteamFolder(MainWindow window)
    {
        Click(window.FindDetails);
        return ClickAndWait(window, window.SteamFolder);
    }

    private static IEnumerable<MainWindow.PreviewRow> Rows(MainWindow window) => window.Games.Items.Cast<MainWindow.PreviewRow>();

    [Theory]
    [InlineData(904, 530)]
    [InlineData(1044, 666)]
    public Task OnlineSetupSendsNothingUntilStartedAndCloses(int width, int height) => OnDispatcher(async () =>
    {
        var path = Path.GetTempFileName();
        var online = new FakeOnline();
        var launches = new List<Uri>();
        int folders = 0;
        var window = new MainWindow(new ReplayImporter(), launches.Add, confirmDiscard: () => true,
            chooseFolder: () => { folders++; return null; }, online: online);
        try
        {
            await File.WriteAllTextAsync(path, Page(), TestContext.Current.CancellationToken);
            await window.PreviewFileAsync(path, 2026, null);
            Assert.False(Shown(window.LookupPanel));
            Click(window.FindDetails);
            Assert.True(window.UseSteam.IsChecked);
            Assert.False(Shown(window.KeySetup));
            Assert.True(Shown(window.SteamNote));
            await RenderAsync(window, $"online-steam-{width}", width, height);
            window.UseSteamGrid.IsChecked = true;
            await RenderAsync(window, $"online-key-{width}", width, height);
            Assert.True(window.UseSteamGrid.IsChecked);
            Assert.True(Shown(window.ApiKey));
            Assert.Contains("4 names and 4 covers", window.LookupScope.Text, StringComparison.Ordinal);
            Assert.Contains("4 Steam AppIDs", window.LookupScope.Text, StringComparison.Ordinal);
            Assert.Contains("third-party", window.LookupScope.Text, StringComparison.Ordinal);
            foreach (var control in new FrameworkElement[] { window.Results, window.Back, window.SaveCollection, window.Discard,
                window.UndoEdit, window.FindDetails, window.CountReview, window.Games })
                Assert.False(control.IsEnabled, control.Name);
            Assert.False(window.HandleCollectionKey(Key.Z, ModifierKeys.Control));

            Click(window.StartLookup);
            Assert.Contains("Paste your SteamGridDB API key", window.LookupStatus.Text, StringComparison.Ordinal);
            await RenderAsync(window, $"online-nokey-{width}", width, height);
            Assert.Empty(launches);
            Click(window.OpenKeyPage);
            Assert.Equal("https://www.steamgriddb.com/profile/preferences", Assert.Single(launches).AbsoluteUri);

            window.UseWikidata.IsChecked = true;
            Assert.False(Shown(window.LookupNotice));
            Assert.False(Shown(window.KeySetup));
            Assert.Contains("4 names", window.LookupScope.Text, StringComparison.Ordinal);
            Assert.DoesNotContain("key", window.LookupScope.Text, StringComparison.Ordinal);
            await RenderAsync(window, $"online-names-{width}", width, height);

            Click(window.SteamFolder); // cancelled picker
            Assert.Equal(1, folders);
            Assert.True(Shown(window.LookupPanel));
            Click(window.CloseLookup);
            Assert.False(Shown(window.LookupPanel));
            Assert.True(window.Back.IsEnabled);
            Assert.True(window.Games.IsEnabled);
            Assert.False(window.UndoEdit.IsEnabled);
            Assert.False(window.CountReview.IsChecked);
            Assert.Empty(online.Calls);
            Assert.Single(launches);
        }
        finally
        {
            window.Close();
            File.Delete(path);
        }
    });

    [Theory]
    [InlineData(904, 530)]
    [InlineData(1044, 666)]
    public Task OnlineLookupCancelsRetriesUndoesOnceAndSurvivesReopen(int width, int height) => OnDispatcher(async () =>
    {
        var token = TestContext.Current.CancellationToken;
        var folder = Directory.CreateTempSubdirectory("gtl-online-");
        string page = Path.Combine(folder.FullName, "page.html"), copy = Path.Combine(folder.FullName, "copy.gamerank");
        string picture = Path.Combine(folder.FullName, "own.png");
        var online = new FakeOnline();
        var window = new MainWindow(new ReplayImporter(), _ => Assert.Fail(), savePath: () => copy, openPath: () => copy,
            confirmDiscard: () => true, chooseCover: () => picture, online: online);
        try
        {
            await File.WriteAllTextAsync(page, Page(), token);
            await File.WriteAllBytesAsync(picture, Artwork(100), token);
            await window.PreviewFileAsync(page, 2026, null);
            Check(window.Demos);
            Check(window.Playtests);
            await RenderAsync(window, $"online-before-{width}", width, height);
            CellControl<TextBox>(window, window.TitleColumn, 0).SetCurrentValue(TextBox.TextProperty, "My own name");
            await ClickAndWait(window, CellControl<Button>(window, window.TitleColumn, 2));
            var own = Row(window, 2).Cover;
            Assert.NotNull(own);

            // Cancel a lookup that has already reported progress.
            var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            online.Reply = async call =>
            {
                call.Progress!.Report(new(1, call.Requests.Length));
                started.SetResult();
                await Task.Delay(Timeout.Infinite, call.Token);
                throw new InvalidOperationException();
            };
            Click(window.FindDetails);
            window.UseSteamGrid.IsChecked = true;
            window.ApiKey.Password = $" {FakeKey} ";
            var pending = ClickAndWait(window, window.StartLookup);
            await started.Task.WaitAsync(token);
            await RenderAsync(window, $"online-progress-{width}", width, height);
            Assert.Contains("1 of 4", window.LookupProgressText.Text, StringComparison.Ordinal);
            Assert.Equal(1, window.LookupProgressBar.Value);
            foreach (var control in new FrameworkElement[] { window.StartLookup, window.SteamFolder, window.ApiKey,
                window.UseWikidata, window.OpenKeyPage, window.Results, window.Back })
                Assert.False(control.IsEnabled, control.Name);
            Assert.False(Shown(window.Cancel));
            Click(window.CloseLookup);
            Assert.False(window.CloseLookup.IsEnabled);
            await pending;
            Assert.Contains("cancelled", window.LookupStatus.Text, StringComparison.Ordinal);
            Assert.True(window.CloseLookup.IsEnabled);
            Assert.False(Shown(window.LookupProgressPanel));
            Assert.Equal(["My own name", "Steam App 45", "Steam App 17", "Steam App 68"], Rows(window).Select(r => r.Title));
            var first = Assert.Single(online.Calls);
            Assert.Equal(FakeKey, first.Key);
            Assert.Equal(DetailsProvider.SteamGridDb, first.Provider);
            Assert.Equal([new(17, true, false), new(45, true, true), new(68, true, true), new(902, false, true)], first.Requests);

            // Keep partial results after a failure and request only the rest on retry.
            online.Reply = _ => Task.FromResult(new LookupReport(
                [new(902, "Ignored name", Grid(210, 90210)), new(17, "Summer Lake", Grid(9, 5)), new(45, "Skyline", null)],
                LookupIssue.RateLimited, 2));
            await ClickAndWait(window, window.StartLookup);
            Assert.Contains("Added 2 names and 1 cover. 2 entries still need details.", window.LookupStatus.Text, StringComparison.Ordinal);
            Assert.Contains("limiting requests", window.LookupStatus.Text, StringComparison.Ordinal);
            Assert.Equal("_Try again", window.StartLookup.Content);
            Assert.False(window.Results.IsEnabled);
            await RenderAsync(window, $"online-partial-{width}", width, height);
            Assert.Equal(["My own name", "Skyline", "Summer Lake", "Steam App 68"], Rows(window).Select(r => r.Title));
            Assert.Same(own, Row(window, 2).Cover);

            online.Reply = _ => Task.FromResult(new LookupReport(
                [new(68, "Orchard Test", Grid(40, 77)), new(45, null, Grid(140, 45045))], LookupIssue.None, 0));
            await ClickAndWait(window, window.StartLookup);
            Assert.Equal([new(45, false, true), new(68, true, true)], online.Calls[^1].Requests);
            Assert.False(Shown(window.LookupPanel));
            Assert.Equal("Added 1 name and 2 covers.", window.DetailStatus.Text);
            Assert.All(online.Calls, call => Assert.Equal(DetailsProvider.SteamGridDb, call.Provider));
            Assert.Equal<bool?>([true, false, true, false], Rows(window).Select(r => r.Included));
            Assert.Equal<uint>([902, 45, 17, 68], VisibleIds(window));
            await RenderAsync(window, $"online-done-{width}", width, height);

            Click(window.UndoEdit); // the retry
            Assert.Equal("Steam App 68", Row(window, 3).Title);
            Assert.Null(Row(window, 1).Cover);
            Assert.NotNull(Row(window, 0).Cover);
            Click(window.UndoEdit); // the partial lookup
            Assert.Null(Row(window, 0).Cover);
            Assert.Equal("Steam App 45", Row(window, 1).Title);
            Assert.Equal("My own name", Row(window, 0).Title);
            Assert.Same(own, Row(window, 2).Cover);
            Click(window.RedoEdit);
            Click(window.RedoEdit);

            // A lookup never reviews the count or writes a file.
            Assert.False(window.CountReview.IsChecked);
            Assert.False(window.SaveCollection.IsEnabled);
            Assert.False(File.Exists(copy));
            Check(window.CountReview);
            var expected = Rows(window).Select(r => (r.GameId, r.Title, r.Cover, r.Included, r.CoverCredit)).ToArray();
            await ClickAndWait(window, window.SaveCollection);
            Assert.DoesNotContain(FakeKey, System.Text.Encoding.Latin1.GetString(await File.ReadAllBytesAsync(copy, token)), StringComparison.Ordinal);
            Click(window.Back);
            await ClickAndWait(window, window.OpenCollection);
            Assert.False(Shown(window.DetailTools));
            Click(window.EditCopy);
            Assert.Equal(expected, Rows(window).Select(r => (r.GameId, r.Title, r.Cover, r.Included, r.CoverCredit)));
            var restored = CollectionStore.Open(copy, token).Entries;
            Assert.Null(restored[2].Cover!.SteamGridId);
            Assert.Null(restored[0].SourceTitle); // Unrequested title stayed out of the copy.
            Assert.Equal(3, online.Calls.Count);

            Click(window.FindDetails);
            Assert.False(window.StartLookup.IsEnabled);
            Assert.Contains("already has a name and cover", window.LookupScope.Text, StringComparison.Ordinal);
            window.Close();
            Assert.Empty(window.ApiKey.Password);
        }
        finally
        {
            window.Close();
            folder.Delete(true);
        }
    });

    [Fact]
    public Task OnlineFailuresStayFixedTextWithoutChangingProviderOrRows() => OnDispatcher(async () =>
    {
        var path = Path.GetTempFileName();
        var online = new FakeOnline();
        var window = new MainWindow(new ReplayImporter(), _ => Assert.Fail(), confirmDiscard: () => true, online: online);
        try
        {
            await File.WriteAllTextAsync(path, Page(), TestContext.Current.CancellationToken);
            await window.PreviewFileAsync(path, 2026, null);
            Click(window.FindDetails);
            window.ApiKey.Password = FakeKey;
            for (int pass = 0; pass < 2; pass++)
            {
                bool grids = pass == 0;
                (grids ? window.UseSteamGrid : window.UseWikidata).IsChecked = true;
                var texts = new HashSet<string>();
                foreach (var problem in Enum.GetValues<LookupIssue>().Where(i => i != LookupIssue.None))
                {
                    online.Reply = call => Task.FromResult(new LookupReport([], problem, call.Requests.Length));
                    await ClickAndWait(window, window.StartLookup);
                    Assert.StartsWith("Nothing new was added.", window.LookupStatus.Text, StringComparison.Ordinal);
                    Assert.True(texts.Add(window.LookupStatus.Text), problem.ToString());
                    Assert.True(window.StartLookup.IsEnabled);
                    await RenderAsync(window, $"online-{(grids ? "grid" : "name")}-{problem}", 904, 530);
                }
                online.Reply = _ => throw new HttpRequestException($"https://example.invalid/?key={FakeKey}");
                await ClickAndWait(window, window.StartLookup);
                Assert.Contains("could not read", window.LookupStatus.Text, StringComparison.Ordinal);
                Assert.DoesNotContain(FakeKey, window.LookupStatus.Text, StringComparison.Ordinal);
                Assert.DoesNotContain("://", window.LookupStatus.Text, StringComparison.Ordinal);
            }
            Assert.All(online.Calls.Take(8), call => Assert.Equal(DetailsProvider.SteamGridDb, call.Provider));
            Assert.All(online.Calls.Skip(8), call =>
            {
                Assert.Equal(DetailsProvider.Wikidata, call.Provider);
                Assert.Null(call.Key);
                Assert.DoesNotContain(call.Requests, r => r.NeedCover);
            });
            Assert.Equal(16, online.Calls.Count);
            Assert.False(window.UndoEdit.IsEnabled);

            online.Reply = _ => Task.FromResult(new LookupReport([new(902, "Skyline", null), new(45, "Skyline", null),
                new(17, "Summer Lake", null), new(68, "Orchard Test", null)], LookupIssue.None, 0));
            await ClickAndWait(window, window.StartLookup);
            Assert.False(Shown(window.LookupPanel));
            Assert.Equal("Added 4 names.", window.DetailStatus.Text);
            Click(window.FindDetails);
            Assert.True(window.UseWikidata.IsChecked);
            Assert.False(window.StartLookup.IsEnabled);
            Assert.Contains("no covers", window.LookupScope.Text, StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
            File.Delete(path);
        }
    });

    [Fact]
    public Task OnlineCancellationDiscardsLateResultsAndTransportErrors() => OnDispatcher(async () =>
    {
        var path = Path.GetTempFileName();
        var token = TestContext.Current.CancellationToken;
        var online = new FakeOnline();
        var window = new MainWindow(new ReplayImporter(), _ => Assert.Fail(), confirmDiscard: () => true, online: online);
        try
        {
            await File.WriteAllTextAsync(path, Page(), token);
            await window.PreviewFileAsync(path, 2026, null);
            Click(window.FindDetails);
            window.UseWikidata.IsChecked = true;
            for (int pass = 0; pass < 2; pass++)
            {
                bool fail = pass == 1;
                var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var reply = new TaskCompletionSource<LookupReport>(TaskCreationOptions.RunContinuationsAsynchronously);
                online.Reply = _ => { started.SetResult(); return reply.Task; };
                var pending = ClickAndWait(window, window.StartLookup);
                await started.Task.WaitAsync(token);
                Click(window.CloseLookup);
                if (fail) reply.SetException(new IOException("Synthetic failure"));
                else reply.SetResult(new([new(902, "Too late", null)], LookupIssue.Missing, 3));
                await pending;
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                Assert.Contains("cancelled", window.LookupStatus.Text, StringComparison.Ordinal);
                Assert.False(window.UndoEdit.IsEnabled);
                Assert.Equal("Steam App 902", Row(window, 0).Title);
            }
        }
        finally
        {
            window.Close();
            File.Delete(path);
        }
    });

    [Fact]
    public Task OnlineCoversCreditTheirGridInBothTooltips() => OnDispatcher(async () =>
    {
        var token = TestContext.Current.CancellationToken;
        var folder = Directory.CreateTempSubdirectory("gtl-credit-");
        string path = Path.Combine(folder.FullName, "credit.gamerank");
        var source = LongList();
        new CollectionStore().SaveNew(path, source with
        {
            Entries = [.. source.Entries.Select((e, i) => e with { Included = true, Cover = i == 0 ? Grid(200, 4321) : i == 1 ? Grid(20, null) : null })]
        }, token);
        var window = new MainWindow(new ReplayImporter(), _ => Assert.Fail(), openPath: () => path, confirmDiscard: () => true, online: new FakeOnline());
        try
        {
            await ClickAndWait(window, window.OpenCollection);
            await RenderAsync(window, "credit-saved", 904, 530);
            await CheckCredit(index => CellControl<Image>(window, window.TitleColumn, index).ToolTip);
            Click(window.EditCopy);
            await RenderAsync(window, "credit-edit", 904, 530);
            await CheckCredit(index => CellControl<Button>(window, window.TitleColumn, index).ToolTip);

            async Task CheckCredit(Func<int, object> tooltip)
            {
                for (int i = 0; i < 2; i++)
                {
                    var tip = Assert.IsType<StackPanel>(tooltip(i));
                    tip.DataContext = Row(window, i);
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    var credit = tip.Children.OfType<TextBlock>().First();
                    Assert.Equal(i == 0 ? Visibility.Visible : Visibility.Collapsed, credit.Visibility);
                    Assert.Equal(i == 0 ? "SteamGridDB · Grid #4321\nCredit: https://www.steamgriddb.com/grid/4321" : "", credit.Text);
                }
            }
        }
        finally
        {
            window.Close();
            folder.Delete(true);
        }
    });
}
