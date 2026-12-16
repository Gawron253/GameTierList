using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GameTierList.Infrastructure;
using Xunit;

namespace GameTierList.Desktop.Tests;

public sealed class ReplayWindowTests
{
    private const string SampleLink = "https://s.team/y26/example?l=english";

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
            window.Year.Text = "2024";
            window.Link.Text = "https://s.team/";
            window.Link.Text = SampleLink;
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Assert.Equal("2026", window.Year.Text);
            Assert.Empty(fake.Requests);
            var finished = ClickImport(window);
            await fake.Started.Task.WaitAsync(token);
            Assert.False(window.Import.IsEnabled);
            Assert.False(window.Choose.IsEnabled);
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
            Assert.Contains("Games Played matches the regular game count (2)", window.Status.Text, StringComparison.Ordinal);
            var linkRows = window.Games.Items.Cast<MainWindow.PreviewRow>().ToArray();
            var linkSummary = (window.Heading.Text, window.Summary.Text, window.Status.Text);
            await window.PreviewFileAsync(path, 2026, null);
            Assert.Equal(linkRows, window.Games.Items.Cast<MainWindow.PreviewRow>());
            Assert.Equal(linkSummary, (window.Heading.Text, window.Summary.Text, window.Status.Text));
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
            var finished = ClickImport(window);
            await fake.Started.Task.WaitAsync(TestContext.Current.CancellationToken);
            if (cancel)
                window.Cancel.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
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
                Assert.Contains("Open in browser", window.Status.Text, StringComparison.Ordinal);
                Assert.Contains("Choose HTML file", window.Status.Text, StringComparison.Ordinal);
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

    private static Task ClickImport(MainWindow window)
    {
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        window.Inputs.IsEnabledChanged += (_, e) =>
        {
            if (e.NewValue is true)
                finished.TrySetResult();
        };
        window.Import.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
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
        var window = new MainWindow();
        var path = Path.GetTempFileName();
        try
        {
            window.Year.Text = "2026";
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

            window.Year.Text = "2025";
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

    private static IEnumerable<uint> VisibleIds(MainWindow window) =>
        window.Games.Items.Cast<MainWindow.PreviewRow>().Select(item => item.AppId);

    private static string Page()
    {
        var playtime = JsonSerializer.Deserialize<JsonElement>("""
            {"game_summary":[
              {"appid":902,"demo":false,"playtest":false,"total_sessions":3,"total_playtime_percentagex100":1250},
              {"appid":45,"demo":true,"playtest":false},
              {"appid":17,"demo":false,"playtest":false},
              {"appid":68,"demo":false,"playtest":true}
            ]}
            """);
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
        Assert.True(window.Choose.TranslatePoint(new Point(0, window.Choose.ActualHeight), root).Y <= height);
        Assert.True(window.Status.ActualHeight > 0);
        if (window.Results.Visibility == Visibility.Visible)
        {
            Assert.True(window.Games.ActualHeight > 100);
            Assert.True(window.Games.Columns[0].ActualWidth >= 56);
            var columnsWidth = window.Games.Columns.Sum(column => column.ActualWidth);
            Assert.True(columnsWidth <= window.Games.ActualWidth + 1, $"{columnsWidth} in {window.Games.ActualWidth}");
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
