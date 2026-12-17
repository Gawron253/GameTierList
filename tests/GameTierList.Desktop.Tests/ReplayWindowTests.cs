using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GameTierList.Infrastructure;
using GameTierList.Infrastructure.Data;
using Xunit;

namespace GameTierList.Desktop.Tests;

public sealed partial class ReplayWindowTests
{
    private const string SampleLink = "https://s.team/y26/example?l=english";

    [Fact]
    public Task StartPageExplainsBothPathsAndKeepsTheCountOptional() => OnDispatcher(async () =>
    {
        using var fake = new PendingResponse();
        var launches = new List<Uri>();
        var window = new MainWindow(new ReplayImporter(() => fake, TimeSpan.FromSeconds(10)), launches.Add);
        try
        {
            Assert.False(window.CountOptions.IsExpanded);
            Assert.False(window.FileOptions.IsExpanded);
            Assert.Equal(Visibility.Visible, window.Start.Visibility);
            Assert.Equal(Visibility.Collapsed, window.Notice.Visibility);
            Assert.Equal(Visibility.Collapsed, window.Results.Visibility);
            await RenderAsync(window, "compact", 904, 530);

            window.Import.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.Contains("Paste a public link", window.Status.Text, StringComparison.Ordinal);
            Assert.Empty(launches);
            window.Link.Text = "https://store.steampowered.com/replay/";
            window.Import.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.Contains("full public link", window.Status.Text, StringComparison.Ordinal);
            window.Link.Clear();
            window.Browser.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.Equal(new Uri("https://store.steampowered.com/replay/"), Assert.Single(launches));
            window.FileOptions.IsExpanded = true;
            window.FileYear.Text = "";
            window.Choose.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.Contains("saved Replay", window.Status.Text, StringComparison.Ordinal);
            window.FileYear.Text = "2024";
            window.Link.Text = SampleLink;
            Assert.Equal(Visibility.Collapsed, window.Notice.Visibility);
            window.Count.Text = "abc";
            window.Import.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.True(window.CountOptions.IsExpanded);
            Assert.Contains("Games Played", window.Status.Text, StringComparison.Ordinal);
            window.Count.Text = "2";
            await RenderAsync(window, "options", 904, 530);
            Assert.Empty(fake.Requests);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task ChangedLinkSelectsItsOwnYearAndRejectsADifferentYearOnThePage() => OnDispatcher(async () =>
    {
        using var fake = new PendingResponse();
        var window = new MainWindow(new ReplayImporter(() => fake, TimeSpan.FromSeconds(10)), _ => Assert.Fail());
        try
        {
            const string earlierYear = "https://store.steampowered.com/replay/sample/2025";
            window.FileYear.Text = "2026";
            window.Link.Text = SampleLink;
            Assert.Equal("Steam Replay 2026", window.DetectedYear.Text);
            window.Link.Clear();
            Assert.Empty(window.DetectedYear.Text);
            window.Link.Text = earlierYear;
            Assert.Equal("Steam Replay 2025", window.DetectedYear.Text);
            Assert.Empty(fake.Requests);
            fake.Response.SetResult(new HttpResponseMessage
            {
                Content = new StringContent(Page(), Encoding.UTF8, "text/html")
            });
            await ClickImport(window);
            Assert.Equal([earlierYear], fake.Requests);
            Assert.Contains("doesn't match the link", window.Status.Text, StringComparison.Ordinal);
            Assert.Empty(window.Games.Items);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task OnlyAnExplicitImportStartsOneRequestAndMatchesTheFilePreview() => OnDispatcher(async () =>
    {
        var token = TestContext.Current.CancellationToken;
        using var fake = new PendingResponse();
        var launches = new List<Uri>();
        var window = new MainWindow(new ReplayImporter(() => fake, TimeSpan.FromSeconds(10)), launches.Add);
        var path = Path.GetTempFileName();
        try
        {
            var html = """
                <section><!--$?--><template id="B:2"></template><!--/$--></section>
                <div hidden id="S:3">
                  <div><span>Player</span>STEAM REPLAY<!-- -->2026</div>
                  <div><div>2</div><div>Games Played</div></div>
                </div><script>$RC("B:2","S:3")</script>
                """ + Page();
            await File.WriteAllTextAsync(path, html, token);
            window.FileYear.Text = "";
            window.Link.Text = "https://s.team/";
            window.Link.Text = SampleLink;
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Assert.Equal("Steam Replay 2026", window.DetectedYear.Text);
            Assert.Empty(window.FileYear.Text);
            Assert.False(window.FileOptions.IsExpanded);
            await RenderAsync(window, "link", 904, 530);
            Assert.Empty(fake.Requests);
            var finished = ClickImport(window);
            await fake.Started.Task.WaitAsync(token);
            Assert.False(window.Import.IsEnabled);
            Assert.False(window.FileOptions.IsEnabled);
            Assert.False(window.Browser.IsEnabled);
            Assert.Equal(Visibility.Visible, window.Cancel.Visibility);
            window.Import.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            await RenderAsync(window, "importing", 904, 530);
            fake.Response.SetResult(new HttpResponseMessage
            {
                Content = new StringContent(html, Encoding.UTF8, "text/html")
            });
            await finished;
            Assert.Equal([SampleLink], fake.Requests);
            Assert.Empty(launches);
            Assert.True(window.Inputs.IsEnabled);
            Assert.Equal(Visibility.Collapsed, window.Cancel.Visibility);
            Assert.Equal<uint>([902, 17], VisibleIds(window));
            Assert.Equal("The game count matches your Steam Replay (2).", window.Status.Text);
            Assert.Equal(Visibility.Collapsed, window.Start.Visibility);
            Assert.Equal(Visibility.Visible, window.Back.Visibility);
            // Separate imports assign fresh local IDs. Compare all displayed values and annual facts.
            static object[] Displayed(MainWindow view) => [.. view.Games.Items.Cast<MainWindow.PreviewRow>()
                .Select(r => new { r.Source, r.Position, r.Title, r.Included })];
            var linkRows = Displayed(window);
            var linkSummary = (window.Heading.Text, window.Summary.Text, window.Status.Text);
            await window.PreviewFileAsync(path, 2026, null);
            Assert.Equal(linkRows, Displayed(window));
            Assert.Equal(linkSummary, (window.Heading.Text, window.Summary.Text, window.Status.Text));
            window.Back.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.Equal(Visibility.Visible, window.Start.Visibility);
            Assert.Equal(Visibility.Collapsed, window.Back.Visibility);
            Assert.Equal(Visibility.Collapsed, window.Notice.Visibility);
            Assert.Empty(window.Games.Items);
            Assert.Equal(SampleLink, window.Link.Text);
            Assert.Equal([SampleLink], fake.Requests);
        }
        finally
        {
            File.Delete(path);
            window.Close();
        }
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task CancellationAndDenialRestoreExplicitFallbacks(bool cancel) => OnDispatcher(async () =>
    {
        using var fake = new PendingResponse();
        var launches = new List<Uri>();
        var window = new MainWindow(new ReplayImporter(() => fake, TimeSpan.FromSeconds(10)), launches.Add);
        try
        {
            window.Link.Text = SampleLink;
            if (cancel)
            {
                window.FileOptions.IsExpanded = true;
                await RenderAsync(window, "file", 904, 530);
            }
            var finished = ClickImport(window);
            await fake.Started.Task.WaitAsync(TestContext.Current.CancellationToken);
            if (cancel)
            {
                Assert.False(window.Choose.IsEnabled);
                window.Cancel.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            }
            else
                fake.Response.SetResult(new HttpResponseMessage(HttpStatusCode.Forbidden) { ReasonPhrase = SampleLink });
            await finished;
            Assert.Equal([SampleLink], fake.Requests);
            Assert.Empty(launches);
            Assert.Empty(window.Games.Items);
            Assert.True(window.Choose.IsEnabled);
            Assert.True(window.Browser.IsEnabled);
            Assert.True(window.Import.IsEnabled);
            Assert.DoesNotContain(SampleLink, window.Status.Text, StringComparison.Ordinal);
            if (cancel)
            {
                Assert.True(fake.Cancelled);
                Assert.Contains("cancelled", window.Status.Text, StringComparison.Ordinal);
            }
            else
            {
                Assert.Contains("Open Steam Replay", window.Status.Text, StringComparison.Ordinal);
                Assert.Contains("Choose saved file", window.Status.Text, StringComparison.Ordinal);
                Assert.True(window.FileOptions.IsExpanded);
                await RenderAsync(window, "denied", 904, 530);
                window.Browser.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Assert.Equal(new Uri(SampleLink), Assert.Single(launches));
                Assert.Equal([SampleLink], fake.Requests);
            }
        }
        finally
        {
            window.Close();
        }
    });

    private static Task ClickImport(MainWindow window) => ClickAndWait(window, window.Import);

    private static Task ClickAndWait(MainWindow window, Button button)
    {
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        window.Inputs.IsEnabledChanged += (_, e) =>
        {
            if (e.NewValue is true)
                finished.TrySetResult();
        };
        Assert.True(button.IsEnabled);
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        return finished.Task.WaitAsync(TimeSpan.FromSeconds(8), TestContext.Current.CancellationToken);
    }

    private sealed class PendingResponse : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<HttpResponseMessage> Response { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool Cancelled { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!.AbsoluteUri);
            Started.TrySetResult();
            try
            {
                return await Response.Task.WaitAsync(cancellationToken);
            }
            finally
            {
                Cancelled = cancellationToken.IsCancellationRequested;
            }
        }
    }

    [Fact]
    public Task PreviewFiltersAndWarningsRenderWithoutShowingAWindow() => OnDispatcher(async () =>
    {
        var window = new MainWindow(new ReplayImporter(), _ => Assert.Fail());
        var path = Path.GetTempFileName();
        try
        {
            await RenderAsync(window, "empty", 1044, 666);
            var token = TestContext.Current.CancellationToken;
            var page = Page();
            const string heading = "<h1>STEAM REPLAY 2026</h1><div><div>2</div><div>Games Played</div></div>";
            await File.WriteAllTextAsync(path, heading + page, token);
            await window.PreviewFileAsync(path, 2026, 2);
            Assert.Equal("Steam Replay 2026", window.Heading.Text);
            Assert.Contains("matches", window.Status.Text, StringComparison.Ordinal);
            Assert.Equal("2 games   ·   1 demo   ·   1 playtest   ·   0 unclassified", window.Summary.Text);
            Assert.Equal<uint>([902, 17], VisibleIds(window));

            window.Demos.IsChecked = true;
            window.Demos.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.Equal<uint>([902, 45, 17], VisibleIds(window));
            window.Playtests.IsChecked = true;
            window.Playtests.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.Equal<uint>([902, 45, 17, 68], VisibleIds(window));
            await RenderAsync(window, "preview", 1044, 666);

            await window.PreviewFileAsync(path, 2026, 3);
            Assert.Contains("conflicts", window.Status.Text, StringComparison.Ordinal);
            Assert.Empty(window.Games.Items);

            await File.WriteAllTextAsync(path, page, token);
            await window.PreviewFileAsync(path, 2026, null);
            Assert.Contains("unverified", window.Status.Text, StringComparison.OrdinalIgnoreCase);
            await window.PreviewFileAsync(path, 2026, 2);
            Assert.Contains("unverified", window.Status.Text, StringComparison.OrdinalIgnoreCase);
            await RenderAsync(window, "manual", 904, 530);
            await window.PreviewFileAsync(path, 2026, 3);
            Assert.Contains("unverified", window.Status.Text, StringComparison.OrdinalIgnoreCase);

            await File.WriteAllTextAsync(path, heading.Replace(">2<", ">3<", StringComparison.Ordinal) + page, token);
            await window.PreviewFileAsync(path, 2026, 2);
            Assert.Contains("Games Played (3)", window.Status.Text, StringComparison.Ordinal);
            Assert.Contains("2 regular games", window.Status.Text, StringComparison.Ordinal);
            Assert.Empty(window.Games.Items);
            await window.PreviewFileAsync(path, 2026, null);
            Assert.Contains("mismatch", window.Status.Text, StringComparison.Ordinal);
            Assert.Equal<uint>([902, 17], VisibleIds(window));
            await RenderAsync(window, "mismatch", 904, 530);

            window.FileYear.Text = "2025";
            Assert.Empty(window.Games.Items);
            await window.PreviewFileAsync(path, 2025, null);
            Assert.Contains("year could not be verified", window.Status.Text, StringComparison.Ordinal);
            Assert.Equal(Visibility.Collapsed, window.Results.Visibility);
        }
        finally
        {
            File.Delete(path);
            window.Close();
        }
    });

    [Theory]
    [InlineData(904, 530)]
    [InlineData(1044, 666)]
    public Task ExplicitSaveAndFreshWindowOfflineReopen(int width, int height) => OnDispatcher(async () =>
    {
        var folder = Directory.CreateTempSubdirectory("gtl-");
        string path = Path.Combine(folder.FullName, "test.gamerank");
        using var fake = new PendingResponse();
        fake.Response.SetResult(new HttpResponseMessage
        {
            Content = new StringContent("<h1>STEAM REPLAY 2026</h1><div><div>3</div><div>Games Played</div></div>" +
                Page(unknown: true), Encoding.UTF8, "text/html")
        });
        bool choose = false;
        int prompts = 0;
        var window = new MainWindow(new ReplayImporter(() => fake, TimeSpan.FromSeconds(10)), _ => Assert.Fail(),
            savePath: () => { prompts++; return choose ? path : null; }, confirmDiscard: () => true);
        try
        {
            window.Link.Text = SampleLink;
            await ClickImport(window);
            await RenderAsync(window, $"review-{width}", width, height);
            Assert.Equal<uint>([902, 17], VisibleIds(window));
            Assert.Contains("mismatch", window.Status.Text, StringComparison.Ordinal);
            Assert.False(window.SaveCollection.IsEnabled);
            Assert.Null(CellControl<CheckBox>(window, window.ChoiceColumn, 0).IsChecked);
            Click(CellControl<Button>(window, window.ChoiceColumn, 0));
            await RenderAsync(window, $"resolved-{width}", width, height);
            var title = CellControl<TextBox>(window, window.TitleColumn, 1);
            Assert.Equal("Steam App 17", title.Text);
            title.SetCurrentValue(TextBox.TextProperty, "My game");
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Assert.False(window.SaveCollection.IsEnabled);
            Check(window.CountReview);
            Assert.True(window.SaveCollection.IsEnabled);
            Check(window.Demos);
            await RenderAsync(window, $"choices-{width}", width, height);
            var demo = CellControl<CheckBox>(window, window.ChoiceColumn, 1);
            Assert.False(demo.IsChecked);
            Check(demo);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Assert.Contains("2 selected", window.Feedback.Text, StringComparison.Ordinal);
            window.Demos.IsChecked = false;
            window.Demos.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.Contains("1 hidden", window.Feedback.Text, StringComparison.Ordinal);
            window.SaveCollection.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.Equal(1, prompts);
            Assert.Empty(folder.GetFiles());
            choose = true;
            await ClickAndWait(window, window.SaveCollection);
            Assert.Contains("saved", window.Status.Text, StringComparison.Ordinal);
            Assert.Single(folder.GetFiles());
            Assert.Equal<uint>([45, 17], VisibleIds(window));
            Assert.Equal([1, 2], window.Games.Items.Cast<MainWindow.PreviewRow>().Select(r => r.Position));
            Assert.Equal([1, 2], window.Games.Items.Cast<MainWindow.PreviewRow>().Select(r => r.Source.SourceOrdinal));
            window.Close();
            var bytes = Encoding.UTF8.GetString(File.ReadAllBytes(path));
            Assert.DoesNotContain(SampleLink, bytes, StringComparison.Ordinal);
            Assert.DoesNotContain("valve-ssr-data", bytes, StringComparison.Ordinal);

            string destination = path;
            window = new MainWindow(new ReplayImporter(() => throw new InvalidOperationException(), TimeSpan.FromSeconds(1)),
                _ => Assert.Fail(), openPath: () => path, savePath: () => destination, confirmDiscard: () => true);
            await ClickAndWait(window, window.OpenCollection);
            await RenderAsync(window, $"collection-{width}", width, height);
            Assert.Contains("offline", window.Status.Text, StringComparison.Ordinal);
            Assert.Equal([1, 2], window.Games.Items.Cast<MainWindow.PreviewRow>().Select(r => r.Position));
            Assert.Equal<uint>([45, 17], VisibleIds(window));
            Assert.Equal(["Steam App 45", "My game"], window.Games.Items.Cast<MainWindow.PreviewRow>().Select(r => r.Title));
            Assert.Empty(window.Link.Text);
            window.EditCopy.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            await RenderAsync(window, $"edit-{width}", width, height);
            Assert.Equal<uint>([902, 45, 17, 68], VisibleIds(window));
            Assert.True(window.CountReview.IsChecked);
            Assert.False(CellControl<CheckBox>(window, window.ChoiceColumn, 0).IsChecked);
            Assert.True(CellControl<CheckBox>(window, window.ChoiceColumn, 1).IsChecked);
            CellControl<TextBox>(window, window.TitleColumn, 2).SetCurrentValue(TextBox.TextProperty, "Discard me");
            await ClickAndWait(window, window.SaveCollection);
            Assert.Contains("already exists", window.Feedback.Text, StringComparison.Ordinal);
            Assert.False(window.Games.IsEnabled);
            await RenderAsync(window, $"failed-{width}", width, height);
            window.Discard.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.Equal("My game", ((MainWindow.PreviewRow)window.Games.Items[1]).Title);
            var original = CollectionStore.Open(path, TestContext.Current.CancellationToken);
            Assert.Equal("My game", original.Entries[2].Title);
            destination = Path.Combine(folder.FullName, "copy.gamerank");
            window.EditCopy.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            await RenderAsync(window, $"copy-{width}", width, height);
            Assert.Equal<uint>([902, 45, 17, 68], VisibleIds(window));
            CellControl<TextBox>(window, window.TitleColumn, 2).SetCurrentValue(TextBox.TextProperty, "New title");
            await ClickAndWait(window, window.SaveCollection);
            var copy = CollectionStore.Open(destination, TestContext.Current.CancellationToken);
            Assert.Equal("New title", copy.Entries[2].Title);
            Assert.Equal(original.Entries.Select(e => e.GameId), copy.Entries.Select(e => e.GameId));
            Assert.Equal(original.Entries.Select(e => e.Observation), copy.Entries.Select(e => e.Observation));
            Assert.Equal("My game", CollectionStore.Open(path, TestContext.Current.CancellationToken).Entries[2].Title);
            window.Back.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.True(window.OpenCollection.IsEnabled);
            Assert.Empty(window.Games.Items);
            Assert.Equal([SampleLink], fake.Requests);
        }
        finally
        {
            window.Close();
            folder.Delete(true);
        }
    });

    [Fact]
    public Task IncompleteTitleCharactersBlockSaveUntilCorrected() => OnDispatcher(async () =>
    {
        var path = Path.GetTempFileName();
        var window = new MainWindow(new ReplayImporter(), _ => Assert.Fail(), savePath: () => null, confirmDiscard: () => true);
        try
        {
            await File.WriteAllTextAsync(path, Page(), TestContext.Current.CancellationToken);
            await window.PreviewFileAsync(path, 2026, null);
            await RenderAsync(window, "title-validation", 904, 530);
            Check(window.CountReview);
            var title = CellControl<TextBox>(window, window.TitleColumn, 0);
            CheckInvalid('\uD800');
            CheckInvalid('\uDC00');

            void CheckInvalid(char invalid)
            {
                title.SetCurrentValue(TextBox.TextProperty, "Ancient Tales " + invalid);
                Assert.False(window.SaveCollection.IsEnabled);
                Assert.Contains("incomplete character", window.Feedback.Text, StringComparison.OrdinalIgnoreCase);
                Assert.Contains("#1", window.Feedback.Text, StringComparison.Ordinal);
                title.SetCurrentValue(TextBox.TextProperty, "雪 🎮");
                Assert.True(window.SaveCollection.IsEnabled);
                Assert.DoesNotContain("incomplete character", window.Feedback.Text, StringComparison.OrdinalIgnoreCase);
            }
        }
        finally
        {
            window.Close();
            File.Delete(path);
        }
    });

    [Fact]
    public Task BackRequiresDiscardingChangesAndCancelledDialogsDoNotWrite() => OnDispatcher(async () =>
    {
        var folder = Directory.CreateTempSubdirectory("gtl-");
        var path = Path.Combine(folder.FullName, "input.html");
        bool discard = false;
        var window = new MainWindow(new ReplayImporter(), _ => Assert.Fail(), savePath: () => null,
            openPath: () => null, confirmDiscard: () => discard);
        try
        {
            window.OpenCollection.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.Empty(folder.GetFiles());
            await File.WriteAllTextAsync(path, Page(), TestContext.Current.CancellationToken);
            await window.PreviewFileAsync(path, 2026, null);
            await RenderAsync(window, "review-unverified", 904, 530);
            Assert.False(window.SaveCollection.IsEnabled);
            Check(window.CountReview);
            var title = CellControl<TextBox>(window, window.TitleColumn, 0);
            title.SetCurrentValue(TextBox.TextProperty, " ");
            Assert.False(window.SaveCollection.IsEnabled);
            title.SetCurrentValue(TextBox.TextProperty, "Temporary");
            Assert.True(window.SaveCollection.IsEnabled);
            window.Back.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.Equal(Visibility.Visible, window.Results.Visibility);
            discard = true;
            window.Back.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.Empty(window.Games.Items);
            Assert.Equal(Visibility.Visible, window.Start.Visibility);
            Assert.Single(folder.GetFiles());
            Assert.Equal(Page(), await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
        }
        finally
        {
            discard = true;
            window.Close();
            folder.Delete(true);
        }
    });

    [Fact]
    public Task CancelDuringCommitThenRetryAfterWriteFailure() => OnDispatcher(async () =>
    {
        var folder = Directory.CreateTempSubdirectory("gtl-");
        var page = Path.Combine(folder.FullName, "input.html");
        var path = Path.Combine(folder.FullName, "result.gamerank");
        var token = TestContext.Current.CancellationToken;
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var resume = new ManualResetEventSlim();
        int attempts = 0;
        var store = new CollectionStore(beforeCommit: (_, _) =>
        {
            if (++attempts == 1)
            {
                started.SetResult();
                Assert.True(resume.Wait(TimeSpan.FromSeconds(5), token));
            }
            else if (attempts == 2) throw new IOException("Synthetic failure");
        });
        var window = new MainWindow(new ReplayImporter(), _ => Assert.Fail(), store, () => path, () => page, () => true);
        try
        {
            await File.WriteAllTextAsync(page, Page(), token);
            await ClickAndWait(window, window.OpenCollection);
            Assert.Contains("Could not open", window.Status.Text, StringComparison.Ordinal);
            Assert.Equal(Page(), await File.ReadAllTextAsync(page, token));
            await window.PreviewFileAsync(page, 2026, 2);
            Assert.False(window.SaveCollection.IsEnabled);
            Check(window.CountReview);
            var pending = ClickAndWait(window, window.SaveCollection);
            await started.Task.WaitAsync(token);
            Assert.False(window.Back.IsEnabled);
            Assert.False(window.SaveCollection.IsEnabled);
            Assert.False(File.Exists(path));
            Assert.DoesNotContain("saved", window.Status.Text, StringComparison.OrdinalIgnoreCase);
            window.SaveCollection.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            window.Cancel.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            resume.Set();
            await pending;
            Assert.Contains("cancelled", window.Feedback.Text, StringComparison.Ordinal);
            Assert.False(File.Exists(path));
            await ClickAndWait(window, window.SaveCollection);
            Assert.False(window.Games.IsEnabled);
            Assert.Contains("Retry", window.SaveCollection.Content.ToString(), StringComparison.Ordinal);
            Assert.False(File.Exists(path));
            await ClickAndWait(window, window.SaveCollection);
            Assert.Equal(3, attempts);
            Assert.Contains("saved", window.Status.Text, StringComparison.Ordinal);
            Assert.True(CollectionStore.Open(path, token).IsManualCountOnly);
            Assert.Equal(2, folder.GetFiles().Length);
        }
        finally
        {
            resume.Set();
            window.Close();
            folder.Delete(true);
        }
    });

    private static void Check(CheckBox box)
    {
        box.IsChecked = true;
        box.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    private static T CellControl<T>(MainWindow window, DataGridColumn column, int index) where T : FrameworkElement
    {
        var content = column.GetCellContent(window.Games.Items[index]);
        Assert.NotNull(content);
        var child = VisualTreeHelper.GetChild(content, 0);
        if (child is Panel panel) return Assert.Single(panel.Children.OfType<T>());
        return Assert.IsType<T>(child);
    }

    private static IEnumerable<uint> VisibleIds(MainWindow window) =>
        window.Games.Items.Cast<MainWindow.PreviewRow>().Select(item => item.AppId);

    private static string Page(bool unknown = false)
    {
        var playtime = JsonSerializer.Deserialize<JsonElement>("""
            {"game_summary":[
              {"appid":902,"demo":false,"playtest":false,"total_sessions":3,"total_playtime_percentagex100":1250},
              {"appid":45,"demo":true,"playtest":false},
              {"appid":17,"demo":false,"playtest":false},
              {"appid":68,"demo":false,"playtest":true}
            ]}
            """.Replace("\"appid\":902,\"demo\":false", unknown ? "\"appid\":902" : "\"appid\":902,\"demo\":false", StringComparison.Ordinal));
        var query = new
        {
            queryKey = new object[] { "YIR", "Get", "sample", 2026 },
            state = new { status = "success", data = new { eResult = 1, stats = new { year = 2026, playtime_stats = playtime } } }
        };
        var payload = JsonSerializer.Serialize(new
        {
            route = "/replay/:steamid/:year",
            renderContext = new { queryData = JsonSerializer.Serialize(new { queries = new[] { query } }) }
        });
        return $"<script type='application/json' id='valve-ssr-data'>{payload}</script>";
    }

    private static async Task RenderAsync(MainWindow window, string name, int width, int height)
    {
        // Only the app's visual tree is rendered. No HWND, desktop capture or input injection.
        var root = (FrameworkElement)window.Content;
        var size = new Size(width, height);
        // A detached visual has no host to repeat layout after the grid sizes its columns.
        for (int pass = 0; pass < 3; pass++)
        {
            root.Measure(size);
            root.Arrange(new Rect(size));
            root.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        }
        if (window.Start.Visibility == Visibility.Visible)
        {
            List<FrameworkElement> controls = [window.Link, window.Import, window.Browser, window.FileOptions, window.OpenCollection];
            if (window.FileOptions.IsExpanded)
                controls.AddRange([window.FileYear, window.Choose]);
            if (window.CountOptions.IsExpanded)
                controls.Add(window.Count);
            foreach (var control in controls)
            {
                var bounds = control.TransformToAncestor(root).TransformBounds(new Rect(control.RenderSize));
                Assert.True(bounds.Width > 0 && bounds.Height > 0 && new Rect(size).Contains(bounds),
                    $"{control.Name} extends outside the {size} window at {bounds}.");
            }
        }
        if (window.Notice.Visibility == Visibility.Visible)
            Assert.True(window.Status.ActualHeight > 0);
        if (window.Results.Visibility == Visibility.Visible && !Shown(window.PosterArea))
        {
            Assert.True(window.Games.ActualHeight > 100);
            Assert.True(window.Games.Columns[0].ActualWidth >= 56);
            var columnsWidth = window.Games.Columns.Where(column => column.Visibility == Visibility.Visible).Sum(column => column.ActualWidth);
            Assert.True(columnsWidth <= window.Games.ActualWidth + 1, $"{columnsWidth} in {window.Games.ActualWidth}");
            List<FrameworkElement> controls = [window.Back, window.SaveCollection, window.EditCopy, window.Discard,
                window.CountReview, window.Feedback, window.FindIssue, window.Search, window.ClearSearch,
                window.MatchCount, window.Demos, window.Playtests, window.ResetView, window.ManualOrder];
            if (window.ReviewOptions.Visibility == Visibility.Visible)
                controls.AddRange([window.FindDetails, window.RemoveCover, window.GamesOnly, window.IncludeMatches, window.SkipMatches, window.MoveUp, window.MoveDown, window.UndoEdit, window.RedoEdit]);
            foreach (var control in controls.Where(control => control.Visibility == Visibility.Visible))
            {
                var bounds = control.TransformToAncestor(root).TransformBounds(new Rect(control.RenderSize));
                Assert.True(bounds.Width > 0 && bounds.Height > 0 && new Rect(size).Contains(bounds),
                    $"{control.Name} extends outside the {size} window at {bounds}.");
            }
        }

        if (Shown(window.PosterArea))
        {
            Assert.True(window.Posters.ActualHeight > 85);
            foreach (var item in new FrameworkElement[] {window.Posters, window.ViewSwitch, window.CardSize, window.Details,
                window.ShowHeaders, window.Inspector, window.SaveCollection, window.Search, window.UndoEdit}.Where(Shown))
            {
                var bounds = item.TransformToAncestor(root).TransformBounds(new Rect(item.RenderSize));
                Assert.True(bounds.Width > 0 && bounds.Height > 0 && new Rect(size).Contains(bounds), item.Name);
            }
        }
        if (window.LookupPanel.Visibility == Visibility.Visible)
        {
            List<FrameworkElement> controls = [window.UseSteam, window.SteamNote, window.UseSteamGrid, window.UseWikidata, window.OpenKeyPage, window.ApiKey, window.LookupScope,
                window.NamesNote, window.LookupStatus, window.LookupProgressBar, window.SteamFolder, window.CloseLookup, window.StartLookup];
            foreach (var control in controls.Where(Shown))
            {
                var bounds = control.TransformToAncestor(root).TransformBounds(new Rect(control.RenderSize));
                Assert.True(bounds.Width > 0 && bounds.Height > 0 && new Rect(size).Contains(bounds),
                    $"{control.Name} extends outside the {size} window at {bounds}.");
            }
            Assert.Equal(0, window.LookupScroll.ScrollableHeight);
        }

        if (Environment.GetEnvironmentVariable("GTL_PREVIEW_IMAGES") is not { Length: > 0 } directory)
            return;

        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(root);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        Directory.CreateDirectory(directory);
        using var output = File.Create(Path.Combine(directory, name + ".png"));
        encoder.Save(output);
    }

    // IsVisible stays false without a presentation source, so check each ancestor.
    private static bool Shown(FrameworkElement control)
    {
        for (DependencyObject? item = control; item != null; item = VisualTreeHelper.GetParent(item))
            if (item is UIElement { Visibility: not Visibility.Visible }) return false;
        return true;
    }

    private static Task OnDispatcher(Func<Task> test)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            dispatcher.InvokeAsync(async () =>
            {
                try
                {
                    await test();
                    completion.SetResult();
                }
                catch (Exception ex)
                {
                    completion.SetException(ex);
                }
                finally
                {
                    dispatcher.InvokeShutdown();
                }
            });
            Dispatcher.Run();
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return completion.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
    }
}
