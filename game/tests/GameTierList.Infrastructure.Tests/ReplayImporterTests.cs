using System.Net;
using System.Text;
using System.Text.Json;
using GameTierList.Core;
using Xunit;

namespace GameTierList.Infrastructure.Tests;

public sealed class ReplayImporterTests
{
    private const string Short = "https://s.team/y26/example?l=english";
    private const string Store = "https://store.steampowered.com";
    private const string Shared = Store + "/yearinreview/sample/2026/testshare?l=english";
    private const string Final = Store + "/replay/sample/2026";
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void ProductionHandlerHasNoRedirectCookieOrCredentialState()
    {
        using var handler = ReplayImporter.CreateHandler();
        Assert.False(handler.AllowAutoRedirect);
        Assert.False(handler.UseCookies);
        Assert.False(handler.UseProxy);
        Assert.Null(handler.Credentials);
        Assert.Null(handler.ActivityHeadersPropagator);
        Assert.Equal(0, handler.MaxResponseDrainSize);
        Assert.Equal(TimeSpan.Zero, handler.PooledConnectionLifetime);
    }

    [Theory]
    [InlineData("http://s.team/y26/example")]
    [InlineData("https://s.team/y26/example/../other")]
    [InlineData("https://s.team/y26/%2e%2e")]
    [InlineData("https://s.team/y26/example?redirect=other")]
    [InlineData("https://s.team:443/y26/example")]
    [InlineData("https://s.team.evil.invalid/y26/example")]
    [InlineData("https://s.team@evil.invalid/y26/example")]
    [InlineData("https://user:pass@store.steampowered.com/replay/sample/2026")]
    [InlineData("https://store.steampowered.com/replay/my/2026")]
    [InlineData("https://store.steampowered.com/replay/")]
    [InlineData("https://store.steampowered.com/login")]
    [InlineData("https://store.steampowered.com/replay/sample/2026#fragment")]
    [InlineData("https://store.steampowered.com/replay/sample/2026\n")]
    [InlineData("file:///sample.html")]
    public async Task InvalidLinkSendsNothing(string input)
    {
        using var fake = new Transport();
        Assert.Equal(new ReplayFailure(ReplayError.InvalidLink), await fake.Import(input));
        Assert.Empty(fake.Requests);
    }

    [Fact]
    public async Task InvalidInputAndPreCancellationNeverConnect()
    {
        using var fake = new Transport();
        Assert.Equal(new ReplayFailure(ReplayError.YearMismatch), await fake.Import(Short, year: 2025));
        Assert.Equal(new ReplayFailure(ReplayError.InvalidGamesPlayed), await fake.Import(Shared, count: -1));
        Assert.Equal(new ReplayFailure(ReplayError.InvalidLink), await fake.Import(Short + new string('a', 2048)));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fake.Importer.ImportAsync(Short, 2026, null, new(true)));
        Assert.Empty(fake.Requests);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public async Task OnlyRequestedRedirectsAreFollowedAndPreviewMatchesFile(int headline)
    {
        var html = Page(headline);
        using var file = new MemoryStream(Encoding.UTF8.GetBytes(html));
        var expected = Assert.IsType<ReplayPreview>(await SavedReplayPage.ReadAsync(file, 2026, null, Token));
        using var fake = new Transport(Redirect(Shared), Redirect("/replay/sample/2026", 308), Html(html));
        var actual = Assert.IsType<ReplayPreview>(await fake.Import(Short));

        Assert.Equal([Short, Shared, Final], fake.Requests);
        Assert.Equal(expected.Year, actual.Year);
        Assert.Equal(headline, actual.GamesPlayed);
        Assert.Equal(headline == 2 ? CountComparison.Match : CountComparison.Mismatch, actual.Comparison);
        Assert.Equal(expected.CanAcceptAutomatically, actual.CanAcceptAutomatically);
        Assert.Equal<ReplayGame>(expected.Regular, actual.Regular);
        Assert.Equal<ReplayGame>(expected.Demos, actual.Demos);
        Assert.Equal<ReplayGame>(expected.Playtests, actual.Playtests);
        Assert.Equal<ReplayGame>(expected.Unknown, actual.Unknown);
        Assert.Equal<uint>([14, 3], actual.Regular.Select(game => game.AppId));
        Assert.True(fake.Disposed);
    }

    [Theory]
    [InlineData("https://elsewhere.invalid/replay/sample/2026")]
    [InlineData("http://store.steampowered.com/replay/sample/2026")]
    [InlineData("https://store.steampowered.com/replay/../replay/sample/2026")]
    [InlineData("https://store.steampowered.com/replay/sample/2025")]
    [InlineData("//elsewhere.invalid/replay/sample/2026")]
    [InlineData("/login")]
    [InlineData("/replay/unrelated/2026")]
    [InlineData("https://s.team/y26/other")]
    [InlineData("/replay/%2e%2e/2026")]
    [InlineData("/replay/sample/2026?l=english&next=other")]
    [InlineData("/replay/sample/2026\\other")]
    [InlineData(null)]
    public async Task InvalidRedirectStopsBeforeTheRejectedDestination(string? location)
    {
        using var fake = new Transport(Redirect(Shared), Redirect(location));
        Assert.Equal(new ReplayFailure(ReplayError.RedirectRejected), await fake.Import(Short));
        Assert.Equal([Short, Shared], fake.Requests);
    }

    [Fact]
    public async Task StoreRedirectCanResolveAVanityNameButCannotSwitchNumericProfiles()
    {
        const string canonical = Store + "/replay/10000000000000000/2026";
        const string other = Store + "/replay/10000000000000001/2026";
        using var fake = new Transport(Redirect(canonical, 301), Redirect(other, 307));
        Assert.Equal(new ReplayFailure(ReplayError.RedirectRejected), await fake.Import(Shared));
        Assert.Equal([Shared, canonical], fake.Requests);
    }

    [Fact]
    public async Task AmbiguousLocationOrLoopStopsBeforeAnotherGet()
    {
        var redirect = Redirect(Final);
        redirect.Headers.TryAddWithoutValidation("Location", Shared);
        using var ambiguous = new Transport(redirect);
        Assert.Equal(new ReplayFailure(ReplayError.RedirectRejected), await ambiguous.Import(Short));
        Assert.Equal([Short], ambiguous.Requests);

        using var loop = new Transport(Redirect(Final), Redirect(Shared));
        Assert.Equal(new ReplayFailure(ReplayError.RedirectRejected), await loop.Import(Shared));
        Assert.Equal([Shared, Final], loop.Requests);
    }

    [Fact]
    public async Task StopsAfterFourRedirects()
    {
        string[] hops = [Final, Final + "?l=french", Final + "?l=german", Final + "?l=english", Final + "?l=polish"];
        using var fake = new Transport(hops.Select(url => Redirect(url)).ToArray());
        Assert.Equal(new ReplayFailure(ReplayError.RedirectRejected), await fake.Import(Short));
        Assert.Equal([Short, .. hops.Take(4)], fake.Requests);
    }

    [Theory]
    [InlineData(401, ReplayError.AccessRequired)]
    [InlineData(403, ReplayError.AccessRequired)]
    [InlineData(429, ReplayError.RateLimited)]
    [InlineData(503, ReplayError.NetworkFailure)]
    [InlineData(404, ReplayError.NetworkFailure)]
    [InlineData(206, ReplayError.UnsupportedPage)]
    public async Task HttpFailureIsFinalEvenWithRetryAfter(int status, ReplayError expected)
    {
        var response = Html(Page(2));
        response.StatusCode = (HttpStatusCode)status;
        response.Headers.RetryAfter = new(TimeSpan.Zero);
        using var fake = new Transport(response);
        Assert.Equal(new ReplayFailure(expected), await fake.Import(Final));
        Assert.Equal([Final], fake.Requests);
    }

    [Theory]
    [InlineData("<form><input type=password></form>", "text/html", ReplayError.AccessRequired)]
    [InlineData("<div>unrecognized</div>", "text/html", ReplayError.UnsupportedPage)]
    [InlineData("{}", "application/json", ReplayError.UnsupportedPage)]
    public async Task PrivateOrUnsupportedContentStops(string body, string type, ReplayError expected)
    {
        using var fake = new Transport(Html(body, type));
        Assert.Equal(new ReplayFailure(expected), await fake.Import(Final));
        Assert.Equal([Final], fake.Requests);
    }

    [Fact]
    public async Task ManualInputCannotOverrideTheLinkedPageOrAnUnverifiedCount()
    {
        using var conflict = new Transport(Html(Page(3)));
        var failure = Assert.IsType<ReplayFailure>(await conflict.Import(Shared, count: 2));
        Assert.Equal(ReplayError.CountConflict, failure.Error);
        Assert.Equal((3, 2, 2), failure.ConflictingCounts);
        Assert.Equal([Shared], conflict.Requests);

        using var inactive = new Transport(Html(Page(2).Replace("<h1>", "<h1 hidden>", StringComparison.Ordinal)));
        var preview = Assert.IsType<ReplayPreview>(await inactive.Import(Final, count: 2));
        Assert.True(preview.IsManualCountOnly);
        Assert.False(preview.CanAcceptAutomatically);
        Assert.Equal([Final], inactive.Requests);
    }

    [Fact]
    public async Task WrongYearInTheHtmlIsRejectedAfterOneGet()
    {
        using var fake = new Transport(Html(Page(2).Replace("2026", "2025", StringComparison.Ordinal)));
        Assert.Equal(new ReplayFailure(ReplayError.YearMismatch), await fake.Import(Short));
        Assert.Equal([Short], fake.Requests);
    }

    [Fact]
    public async Task PartialOrEncodedBodiesDoNotBecomePreviews()
    {
        var partial = Html(Page(2));
        partial.Content.Headers.ContentRange = new(0, 100, 200);
        using var range = new Transport(partial);
        Assert.Equal(new ReplayFailure(ReplayError.UnsupportedPage), await range.Import(Shared));
        Assert.Equal([Shared], range.Requests);

        var encoded = Html(Page(2));
        encoded.Content.Headers.ContentEncoding.Add("gzip");
        using var compressed = new Transport(encoded);
        Assert.Equal(new ReplayFailure(ReplayError.UnsupportedPage), await compressed.Import(Shared));
        Assert.Equal([Shared], compressed.Requests);
    }

    [Fact]
    public async Task AClaimedLengthCannotBypassTheStreamLimit()
    {
        var oversized = Html(Page(2));
        oversized.Content.Headers.ContentLength = SavedReplayPage.MaxBytes + 1;
        using var declared = new Transport(oversized);
        Assert.Equal(new ReplayFailure(ReplayError.PageTooLarge), await declared.Import(Final));
        Assert.Equal([Final], declared.Requests);

        var stream = new OversizedStream();
        var body = new StreamContent(stream);
        body.Headers.ContentType = new("text/html");
        using var streamed = new Transport(new HttpResponseMessage { Content = body });
        Assert.Equal(new ReplayFailure(ReplayError.PageTooLarge), await streamed.Import(Shared));
        Assert.Equal(SavedReplayPage.MaxBytes + 1, stream.BytesRead);
        Assert.Equal([Shared], streamed.Requests);
    }

    [Fact]
    public async Task TransportErrorDoesNotReturnExceptionTextOrRetry()
    {
        using var fake = new Transport { OnSend = _ => throw new HttpRequestException(Shared) };
        Assert.Equal(new ReplayFailure(ReplayError.NetworkFailure), await fake.Import(Shared));
        Assert.Equal([Shared], fake.Requests);
    }

    [Fact]
    public async Task CancellationAtRedirectPreventsTheNextRequest()
    {
        using var cancellation = new CancellationTokenSource();
        using var fake = new Transport
        {
            OnSend = _ =>
            {
                cancellation.Cancel();
                return Task.FromResult(Redirect(Shared));
            }
        };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fake.Importer.ImportAsync(Short, 2026, null, cancellation.Token));
        Assert.Equal([Short], fake.Requests);
    }

    [Fact]
    public async Task DeadlineIncludesStreamingTheFinalResponse()
    {
        var stream = new WaitingStream();
        var content = new StreamContent(stream);
        content.Headers.ContentType = new("text/html");
        using var fake = new Transport(Redirect(Shared), new HttpResponseMessage { Content = content });
        var importer = new ReplayImporter(() => fake, TimeSpan.FromSeconds(1));
        var result = await importer.ImportAsync(Short, 2026, null, Token).WaitAsync(TimeSpan.FromSeconds(5), Token);
        Assert.Equal(new ReplayFailure(ReplayError.ImportTimedOut), result);
        Assert.True(stream.Started);
        Assert.Equal([Short, Shared], fake.Requests);
    }

    private static string Page(int count)
    {
        var annual = new
        {
            year = 2026,
            playtime_stats = new { game_summary = new object[]
            {
                new { appid = 14, demo = false, playtest = false, total_sessions = 3 },
                new { appid = 7, demo = true, playtest = false },
                new { appid = 6, demo = false, playtest = true },
                new { appid = 3, demo = false, playtest = false }
            } }
        };
        var query = new
        {
            queryKey = new object[] { "YIR", "Get", "sample", 2026 },
            state = new { status = "success", data = new { eResult = 1, stats = annual } }
        };
        var payload = JsonSerializer.Serialize(new
        {
            route = "/replay/:steamid/:year",
            renderContext = new { queryData = JsonSerializer.Serialize(new { queries = new[] { query } }) }
        });
        return $"""
            <h1>STEAM REPLAY 2026</h1><div><div>{count}</div><div>Games Played</div></div>
            <script src="unused.js"></script><img src="unused.jpg">
            <script type="application/json" id="valve-ssr-data">{payload}</script>
            """;
    }

    private static HttpResponseMessage Html(string html, string type = "text/html") =>
        new() { Content = new StringContent(html, Encoding.UTF8, type) };

    private static HttpResponseMessage Redirect(string? location, int code = 302)
    {
        var response = new HttpResponseMessage((HttpStatusCode)code);
        if (location != null)
            response.Headers.TryAddWithoutValidation("Location", location);
        response.Headers.TryAddWithoutValidation("Set-Cookie", "sample=ignored");
        return response;
    }

    private sealed class Transport(params HttpResponseMessage[] responses) : HttpMessageHandler
    {
        public ReplayImporter Importer => new(() => this, TimeSpan.FromSeconds(10));
        public List<string> Requests { get; } = [];
        public Func<CancellationToken, Task<HttpResponseMessage>>? OnSend { get; init; }
        public bool Disposed { get; private set; }

        public Task<ReplayResult> Import(string url, int year = 2026, int? count = null) =>
            Importer.ImportAsync(url, year, count, Token);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!.AbsoluteUri);
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.True(request.Headers.ConnectionClose);
            Assert.Equal(HttpVersionPolicy.RequestVersionExact, request.VersionPolicy);
            Assert.Null(request.Content);
            Assert.Null(request.Headers.Authorization);
            Assert.Null(request.Headers.ProxyAuthorization);
            Assert.Null(request.Headers.Referrer);
            Assert.False(request.Headers.Contains("Cookie"));
            return OnSend?.Invoke(cancellationToken) ?? Task.FromResult(responses[Requests.Count - 1]);
        }

        protected override void Dispose(bool disposing)
        {
            Disposed = true;
            base.Dispose(disposing);
        }
    }

    private sealed class OversizedStream : MemoryStream
    {
        public override bool CanSeek => false;
        public long BytesRead { get; private set; }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            BytesRead += buffer.Length;
            return ValueTask.FromResult(buffer.Length);
        }
    }

    private sealed class WaitingStream : MemoryStream
    {
        public override bool CanSeek => false;
        public bool Started { get; private set; }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            Started = true;
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }
    }
}
