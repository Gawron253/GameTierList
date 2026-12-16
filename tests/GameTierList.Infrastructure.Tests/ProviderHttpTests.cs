using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Xunit;

namespace GameTierList.Infrastructure.Tests;

public sealed class ProviderHttpTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static readonly Uri Api = new("https://www.steamgriddb.com/api/v2/games/steam/7");
    private static readonly Uri Image = new("https://cdn2.steamgriddb.com/grid/sample.png");
    private static readonly Uri Names = new("https://query-next.wikidata.org/sparql?query=example");
    private const string Dummy = "synthetic";

    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        internal int Sent { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Sent++;
            return send(request, token);
        }
    }

    private static ProviderHttp Client(Handler fake, ProviderPacing? pacing = null, TimeSpan? timeout = null) =>
        new(fake, pacing ?? new(TimeProvider.System, TimeSpan.Zero), timeout ?? TimeSpan.FromSeconds(5));

    [Theory]
    [InlineData("https://api.steampowered.com/IStoreBrowseService/GetItems/v1/?input_json=example", true)]
    [InlineData("https://api.steampowered.com/IStoreBrowseService/GetItems/v1/?input_json=example&key=synthetic", false)]
    [InlineData("https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/7/sample.png", true)]
    [InlineData("https://shared.akamai.steamstatic.com.invalid/store_item_assets/steam/apps/7/sample.png", false)]
    [InlineData("https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/7/../8/sample.png", false)]
    [InlineData("http://www.steamgriddb.com/api/v2/games/steam/7", true)]
    [InlineData("https://www.steamgriddb.com/api/v1/", true)]
    [InlineData("https://www.steamgriddb.com.invalid/api/v2/", true)]
    [InlineData("https://www.steamgriddb.com:444/api/v2/", true)]
    [InlineData("https://www.steamgriddb.com/api/v2/", false)]
    [InlineData("https://query-next.wikidata.org/sparql", true)]
    [InlineData("https://cdn2.steamgriddb.com/grid/example.png", true)]
    [InlineData("https://cdn2.steamgriddb.com/grid/example.png?query=1", false)]
    [InlineData("https://cdn2.steamgriddb.com/other/example.png", false)]
    [InlineData("https://sample@cdn2.steamgriddb.com/grid/example.png", false)]
    public async Task RejectedBeforeRequest(string url, bool withBearer)
    {
        using var fake = new Handler((_, _) => throw new InvalidOperationException());
        using var client = Client(fake);
        var result = await client.GetAsync(new Uri(url), "application/json", 100, withBearer ? Dummy : null, Token);
        Assert.NotEqual(LookupIssue.None, result.Issue);
        Assert.Equal(0, fake.Sent);
    }

    [Fact]
    public async Task AuthorizationIsScopedPerRequestAndNeverReusedForImagesOrNames()
    {
        using var fake = new Handler((request, _) =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Null(request.Headers.Referrer);
            Assert.False(request.Headers.Contains("Cookie"));
            Assert.Contains("GameTierList", request.Headers.UserAgent.ToString(), StringComparison.Ordinal);
            if (request.RequestUri == Api)
            {
                Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
                Assert.Equal(Dummy, request.Headers.Authorization?.Parameter);
            }
            else Assert.Null(request.Headers.Authorization);
            var content = new ByteArrayContent([1]);
            content.Headers.ContentType = new(request.RequestUri == Image ? "image/png" : "application/json");
            return Task.FromResult(new HttpResponseMessage { Content = content });
        });
        using var client = Client(fake);
        Assert.Equal(LookupIssue.None, (await client.GetAsync(Api, "application/json", 100, Dummy, Token)).Issue);
        Assert.Equal(LookupIssue.None, (await client.GetAsync(Image, "image/png, image/jpeg", 100, null, Token)).Issue);
        Assert.Equal(LookupIssue.None, (await client.GetAsync(Names, "application/sparql-results+json", 100, null, Token)).Issue);
        Assert.Equal(3, fake.Sent);
    }

    [Theory]
    [InlineData(301, LookupIssue.InvalidResponse)]
    [InlineData(302, LookupIssue.InvalidResponse)]
    [InlineData(307, LookupIssue.InvalidResponse)]
    [InlineData(308, LookupIssue.InvalidResponse)]
    [InlineData(401, LookupIssue.InvalidKey)]
    [InlineData(403, LookupIssue.InvalidKey)]
    [InlineData(404, LookupIssue.Missing)]
    [InlineData(429, LookupIssue.RateLimited)]
    [InlineData(503, LookupIssue.Network)]
    public async Task NoRedirectsOrRetries(int status, LookupIssue expected)
    {
        using var fake = new Handler((_, _) => Task.FromResult(new HttpResponseMessage((HttpStatusCode)status)
        {
            Headers = { Location = new Uri("https://elsewhere.invalid/") },
            Content = new StringContent("Never surface provider errors")
        }));
        using var client = Client(fake);
        var result = await client.GetAsync(Api, "application/json", 100, Dummy, Token);
        Assert.Equal(expected, result.Issue);
        Assert.Empty(result.Body);
        Assert.Equal(1, fake.Sent);
    }

    [Fact]
    public async Task ExplicitRetryRespectsCooldownWithoutBlockingUnrelatedProvider()
    {
        var gate = new ProviderPacing(TimeProvider.System, TimeSpan.Zero);
        using var fake = new Handler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.TooManyRequests)
        {
            Headers = { RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromMinutes(2)) }
        }));
        using var client = Client(fake, gate);
        Assert.Equal(LookupIssue.RateLimited, (await client.GetAsync(Api, "application/json", 100, Dummy, Token)).Issue);
        Assert.Equal(LookupIssue.RateLimited, (await client.GetAsync(Image, "image/png", 100, null, Token)).Issue);
        Assert.Equal(1, fake.Sent);
        Assert.Equal(LookupIssue.RateLimited, (await client.GetAsync(Names, "application/json", 100, null, Token)).Issue);
        Assert.Equal(2, fake.Sent);
    }

    [Theory]
    [InlineData("application/json", 2, LookupIssue.None)]
    [InlineData("text/html", 2, LookupIssue.InvalidResponse)]
    [InlineData("application/json", 1, LookupIssue.InvalidResponse)]
    [InlineData("application/json", 3, LookupIssue.InvalidResponse)]
    public async Task ChecksDeclaredAndActualLengthAndType(string mime, int declared, LookupIssue expected)
    {
        using var fake = new Handler((_, _) =>
        {
            var content = new StringContent("{}", Encoding.UTF8, mime);
            content.Headers.ContentLength = declared;
            return Task.FromResult(new HttpResponseMessage { Content = content });
        });
        using var client = Client(fake);
        var result = await client.GetAsync(Api, "application/json", 2, Dummy, Token);
        Assert.Equal(expected, result.Issue);
        if (expected != LookupIssue.None) Assert.Empty(result.Body);
    }

    private sealed class Unseekable : MemoryStream
    {
        public override bool CanSeek => false;
    }

    [Fact]
    public async Task UnknownLengthIsBoundedWhileReading()
    {
        using var stream = new Unseekable();
        stream.Write(new byte[1024]);
        stream.Position = 0;
        using var fake = new Handler((_, _) =>
        {
            var content = new StreamContent(stream);
            content.Headers.ContentType = new("image/jpeg");
            return Task.FromResult(new HttpResponseMessage { Content = content });
        });
        using var client = Client(fake);
        var response = await client.GetAsync(Image, "image/jpeg", 20, null, Token);
        Assert.Equal(LookupIssue.InvalidImage, response.Issue);
        Assert.Empty(response.Body);
    }

    [Fact]
    public async Task TimeoutAndExternalCancellationAreDistinct()
    {
        using var fake = new Handler(async (_, token) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            throw new InvalidOperationException();
        });
        using var client = Client(fake, timeout: TimeSpan.FromMilliseconds(30));
        var result = await client.GetAsync(Names, "application/json", 100, null, Token);
        Assert.Equal(LookupIssue.Network, result.Issue);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            client.GetAsync(Names, "application/json", 100, null, new(true)));
        Assert.Equal(1, fake.Sent);
    }
}
