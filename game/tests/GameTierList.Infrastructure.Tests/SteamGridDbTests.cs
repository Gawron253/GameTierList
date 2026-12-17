using System.Text;
using GameTierList.Core;
using Xunit;

namespace GameTierList.Infrastructure.Tests;

public sealed class SteamGridDbTests
{
    private const string Dummy = "synthetic";
    private const string Json = "application/json";
    private const string Game = "https://www.steamgriddb.com/api/v2/games/steam/7";
    private const string Grids = "https://www.steamgriddb.com/api/v2/grids/steam/7" +
        "?dimensions=600x900&mimes=image%2Fpng,image%2Fjpeg&types=static&nsfw=false&humor=false&epilepsy=false&limit=50";
    private const string Cdn = "https://cdn2.steamgriddb.com/grid/";
    private const string GoodGame = """{"success":true,"data":{"id":31,"name":" Example Game ","types":["steam"],"verified":true}}""";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private sealed record Call(string Url, string Accept, int MaxBytes, string? Bearer);

    // Replies are consumed in order. An unexpected extra GET fails the test.
    private sealed class FakeHttp(params ProviderReply[] replies) : IProviderHttp
    {
        internal List<Call> Calls { get; } = [];
        internal Action? AfterCall { get; init; }

        public Task<ProviderReply> GetAsync(Uri uri, string accept, int maxBytes, string? bearer, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            Calls.Add(new(uri.OriginalString, accept, maxBytes, bearer));
            Assert.True(Calls.Count <= replies.Length, "Unexpected request");
            AfterCall?.Invoke();
            return Task.FromResult(replies[Calls.Count - 1]);
        }
    }

    private static ProviderReply Ok(string json) => new(LookupIssue.None, Json, Encoding.UTF8.GetBytes(json));
    private static ProviderReply Fail(LookupIssue issue) => new(issue, "", []);
    private static ProviderReply Picture(byte value, string type = "image/png") => new(LookupIssue.None, type, [value]);
    private static ProviderReply Page(params string[] rows) => Ok($$"""{"success":true,"page":0,"total":9,"limit":50,"data":[{{string.Join(',', rows)}}]}""");
    private static string Row(long id, string file = "a.png", int score = 0, string extra = "") =>
        $$"""{"id":{{id}},"score":{{score}},"style":"alternate","url":"{{Cdn}}{{file}}"{{extra}}}""";

    // Stand-in decoder: zero is a broken file, any other byte fills the pixels.
    private static Cover Decode(byte[] bytes)
    {
        if (bytes[0] == 0) throw new InvalidDataException();
        var pixels = new byte[Cover.ByteCount];
        Array.Fill(pixels, bytes[0]);
        return new Cover(pixels);
    }

    private static Task<GridResult> Find(FakeHttp http, bool title, bool cover, uint app = 7, string key = Dummy) =>
        new SteamGridDb(http, Decode).FindAsync(new(app, title, cover), key, Token);

    private static string[] Urls(FakeHttp http) => [.. http.Calls.Select(c => c.Url)];

    [Fact]
    public async Task FindsTitleAndCoverWithExactRequestsAndNoKeyOnTheImageHost()
    {
        var http = new FakeHttp(Ok(GoodGame), Page(Row(41, "0a-B_9.png")), Picture(5));
        var result = await Find(http, title: true, cover: true);

        Assert.Equal("Example Game", result.Title);
        Assert.Equal(41, result.GridId);
        Assert.Equal(41, result.Cover!.SteamGridId);
        Assert.Equal(5, result.Cover.Pixels[0]);
        Assert.Equal(LookupIssue.None, result.Issue);
        Assert.Equal(
        [
            new Call(Game, Json, 64 * 1024, Dummy),
            new Call(Grids, Json, 1024 * 1024, Dummy),
            new Call(Cdn + "0a-B_9.png", "image/png", 8 * 1024 * 1024, null)
        ], http.Calls);
        // The shared transport must accept the same URIs unchanged.
        Assert.All(http.Calls, c => Assert.True(new Uri(c.Url).IsWellFormedOriginalString()));
        Assert.DoesNotContain(Dummy, result.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RequestsOnlyNeededFields()
    {
        var names = new FakeHttp(Ok(GoodGame));
        var named = await Find(names, title: true, cover: false);
        Assert.Equal([Game], Urls(names));
        Assert.Equal("Example Game", named.Title);
        Assert.Null(named.Cover);
        Assert.Null(named.GridId);

        var covers = new FakeHttp(Page(Row(1, "a.jpg")), Picture(1, "image/jpeg"));
        var covered = await Find(covers, title: false, cover: true);
        Assert.Equal([Grids, Cdn + "a.jpg"], Urls(covers));
        Assert.Equal("image/jpeg", covers.Calls[1].Accept);
        Assert.Null(covered.Title);
        Assert.NotNull(covered.Cover);

        var none = new FakeHttp();
        Assert.Equal(LookupIssue.None, (await Find(none, title: false, cover: false)).Issue);
        Assert.Empty(none.Calls);
    }

    [Theory]
    [InlineData(0u, Dummy, LookupIssue.Missing)]
    [InlineData(7u, "", LookupIssue.InvalidKey)]
    [InlineData(7u, "line\nbreak", LookupIssue.InvalidKey)]
    public async Task InvalidInputMakesNoRequest(uint app, string key, LookupIssue expected)
    {
        var http = new FakeHttp();
        Assert.Equal(expected, (await Find(http, true, true, app, key)).Issue);
        Assert.Empty(http.Calls);
    }

    [Theory]
    [InlineData(LookupIssue.Missing)]
    [InlineData(LookupIssue.InvalidKey)]
    [InlineData(LookupIssue.RateLimited)]
    [InlineData(LookupIssue.Network)]
    [InlineData(LookupIssue.Limit)]
    public async Task StopsAtTheFirstFailureAndKeepsAnEarlierTitle(LookupIssue issue)
    {
        var first = new FakeHttp(Fail(issue));
        Assert.Equal(new GridResult(null, null, null, issue), await Find(first, true, true));
        Assert.Single(first.Calls);

        var second = new FakeHttp(Ok(GoodGame), Fail(issue));
        Assert.Equal(new GridResult("Example Game", null, null, issue), await Find(second, true, true));
        Assert.Equal(2, second.Calls.Count);

        // A removed image may use the alternative. Everything else stops.
        var image = new FakeHttp(Ok(GoodGame), Page(Row(1), Row(2, "b.png")), Fail(issue), Fail(issue));
        Assert.Equal(new GridResult("Example Game", null, null, issue), await Find(image, true, true));
        Assert.Equal(issue == LookupIssue.Missing ? 4 : 3, image.Calls.Count);
    }

    [Theory]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("{")]
    [InlineData("""{"data":{"id":1,"name":"A"}}""")]
    [InlineData("""{"success":false,"data":{"id":1,"name":"A"}}""")]
    [InlineData("""{"success":"true","data":{"id":1,"name":"A"}}""")]
    [InlineData("""{"success":true,"errors":["conflict"],"data":{"id":1,"name":"A"}}""")]
    [InlineData("""{"success":true,"success":true,"data":{"id":1,"name":"A"}}""")]
    [InlineData("""{"success":true}""")]
    [InlineData("""{"success":true,"data":[]}""")]
    [InlineData("""{"success":true,"data":{"name":"A"}}""")]
    [InlineData("""{"success":true,"data":{"id":0,"name":"A"}}""")]
    [InlineData("""{"success":true,"data":{"id":1}}""")]
    [InlineData("""{"success":true,"data":{"id":1,"name":5}}""")]
    [InlineData("""{"success":true,"data":{"id":1,"name":"  "}}""")]
    [InlineData("""{"success":true,"data":{"id":1,"name":"A","name":"B"}}""")]
    [InlineData("""{"success":true,"data":{"id":1,"name":"https://example.invalid"}}""")]
    [InlineData("""{"success":true,"data":{"id":1,"name":"\ud800"}}""")]
    public async Task MalformedTitleIsDiscardedWithoutLosingTheCover(string json)
    {
        var http = new FakeHttp(Ok(json), Page(Row(3)), Picture(1));
        var result = await Find(http, true, true);
        Assert.Null(result.Title);
        Assert.Equal(3, result.GridId);
        Assert.Equal(LookupIssue.InvalidResponse, result.Issue);

        // A missing cover does not hide the malformed title. A rate limit does.
        Assert.Equal(LookupIssue.InvalidResponse, (await Find(new(Ok(json), Page()), true, true)).Issue);
        Assert.Equal(LookupIssue.RateLimited, (await Find(new(Ok(json), Fail(LookupIssue.RateLimited)), true, true)).Issue);
    }

    [Fact]
    public async Task RejectsWrongMediaTypeAndOversizedJson()
    {
        var html = Ok(GoodGame) with { MediaType = "text/html" };
        Assert.Equal(LookupIssue.InvalidResponse, (await Find(new(html), true, false)).Issue);
        var large = Ok(GoodGame + new string(' ', 64 * 1024));
        Assert.Equal(LookupIssue.InvalidResponse, (await Find(new(large), true, false)).Issue);
    }

    [Theory]
    [InlineData(""","adult":true""")]
    [InlineData(""","animated":true""")]
    [InlineData(""","nsfw":true""")]
    [InlineData(""","humor":true""")]
    [InlineData(""","epilepsy":true""")]
    [InlineData(""","nsfw":null""")]
    [InlineData(""","nsfw":"false" """)]
    [InlineData(""","tags":["NSFW"]""")]
    [InlineData(""","tags":[" adult "]""")]
    [InlineData(""","tags":["humor"]""")]
    [InlineData(""","tags":["epilepsy"]""")]
    [InlineData(""","tags":[1]""")]
    [InlineData(""","tags":"none" """)]
    [InlineData(""","width":660,"height":930""")]
    [InlineData(""","width":600,"height":600""")]
    [InlineData(""","width":"600" """)]
    [InlineData(""","mime":"image/webp" """)]
    [InlineData(""","mime":"image/jpeg" """)]
    public async Task SkipsRowsThatContradictTheFilters(string extra)
    {
        var alone = new FakeHttp(Page(Row(1, score: 99, extra: extra)));
        Assert.Equal(new GridResult(null, null, null, LookupIssue.InvalidResponse), await Find(alone, false, true));
        Assert.Single(alone.Calls);

        var http = new FakeHttp(Page(Row(1, score: 99, extra: extra), Row(2, "safe.png")), Picture(1));
        Assert.Equal(2, (await Find(http, false, true)).GridId);
        Assert.Equal([Grids, Cdn + "safe.png"], Urls(http));
    }

    [Fact]
    public async Task AcceptsMatchingOptionalMetadata()
    {
        var row = Row(8, extra: ""","width":600,"height":900,"nsfw":false,"humor":false,"epilepsy":false,"mime":"image/png","tags":["space"]""");
        Assert.Equal(8, (await Find(new(Page(row), Picture(1)), false, true)).GridId);
        Assert.Equal(9, (await Find(new(Page(Row(9, extra: ""","tags":null""")), Picture(1)), false, true)).GridId);
    }

    [Theory]
    [InlineData("http://cdn2.steamgriddb.com/grid/a.png")]
    [InlineData("https://cdn2.steamgriddb.com.invalid/grid/a.png")]
    [InlineData("https://cdn2.steamgriddb.com:444/grid/a.png")]
    [InlineData("https://user@cdn2.steamgriddb.com/grid/a.png")]
    [InlineData("https://cdn.steamgriddb.com/grid/a.png")]
    [InlineData("https://cdn2.steamgriddb.com/thumb/a.png")]
    [InlineData("https://cdn2.steamgriddb.com/grid/../api/a.png")]
    [InlineData("https://cdn2.steamgriddb.com/grid/%2e%2e/a.png")]
    [InlineData("https://cdn2.steamgriddb.com/grid/folder/a.png")]
    [InlineData("https://cdn2.steamgriddb.com/grid/a.png?size=1")]
    [InlineData("https://cdn2.steamgriddb.com/grid/a.png#top")]
    [InlineData("https://cdn2.steamgriddb.com/grid/a.webp")]
    [InlineData("https://cdn2.steamgriddb.com/grid/a.webp.png")]
    [InlineData("https://cdn2.steamgriddb.com/grid/.png")]
    [InlineData("https://cdn2.steamgriddb.com/grid/a")]
    [InlineData("/grid/a.png")]
    [InlineData("")]
    public async Task NeverRequestsUnexpectedImageUrls(string url)
    {
        var http = new FakeHttp(Page($$"""{"id":1,"url":"{{url}}"}"""));
        Assert.Equal(LookupIssue.InvalidResponse, (await Find(http, false, true)).Issue);
        Assert.Equal([Grids], Urls(http));
    }

    [Theory]
    [InlineData("""{"success":true,"data":{}}""")]
    [InlineData("""{"success":true,"data":[null,5,{}]}""")]
    [InlineData("""{"success":true,"data":[{"id":1}]}""")]
    [InlineData("""{"success":true,"data":[{"id":-1,"url":"https://cdn2.steamgriddb.com/grid/a.png"}]}""")]
    [InlineData("""{"success":true,"data":[{"id":1.5,"url":"https://cdn2.steamgriddb.com/grid/a.png"}]}""")]
    [InlineData("""{"success":true,"data":[{"id":1,"score":"9","url":"https://cdn2.steamgriddb.com/grid/a.png"}]}""")]
    public async Task MalformedGridsNeverReachTheImageHost(string json)
    {
        var http = new FakeHttp(Ok(json));
        Assert.Equal(new GridResult(null, null, null, LookupIssue.InvalidResponse), await Find(http, false, true));
        Assert.Single(http.Calls);
    }

    [Fact]
    public async Task RejectsRepeatedIdsAndOversizedPages()
    {
        Assert.Equal(LookupIssue.InvalidResponse,
            (await Find(new(Page(Row(1), Row(1, "b.png"))), false, true)).Issue);
        Assert.Equal(LookupIssue.InvalidResponse,
            (await Find(new(Page([.. Enumerable.Range(1, 51).Select(i => Row(i))])), false, true)).Issue);
        Assert.Equal(50,
            (await Find(new(Page([.. Enumerable.Range(1, 50).Select(i => Row(i, score: i))]), Picture(1)), false, true)).GridId);
    }

    [Fact]
    public async Task EmptyPageIsMissingAndKeepsTheTitle()
    {
        Assert.Equal(new GridResult("Example Game", null, null, LookupIssue.Missing),
            await Find(new(Ok(GoodGame), Page()), true, true));
    }

    [Fact]
    public async Task PicksHighestScoreThenProviderOrder()
    {
        var http = new FakeHttp(Page(Row(1, "a.png", -2), Row(9, "b.png", 4), Row(3, "c.png", 4)), Picture(1));
        Assert.Equal(9, (await Find(http, false, true)).GridId);
        Assert.Equal([Grids, Cdn + "b.png"], Urls(http));
    }

    [Fact]
    public async Task EchoedCredentialCannotBecomeATitleOrImageRequest()
    {
        var http = new FakeHttp(Ok(GoodGame.Replace("Example Game", Dummy, StringComparison.Ordinal)),
            Page(Row(2, Dummy + ".png")));
        var result = await Find(http, true, true);
        Assert.Equal(LookupIssue.InvalidResponse, result.Issue);
        Assert.Null(result.Title);
        Assert.Equal([Game, Grids], Urls(http));
    }

    [Fact]
    public async Task BrokenImageUsesOneAlternativeWithItsOwnId()
    {
        var page = Page(Row(1, "a.png", 3), Row(2, "b.png", 2), Row(3, "c.png", 1));
        ProviderReply[] broken =
        [
            Fail(LookupIssue.Missing), Fail(LookupIssue.InvalidImage), Picture(0), Picture(5, "image/jpeg"),
            Picture(5) with { Body = [] }, Picture(5) with { Body = new byte[8 * 1024 * 1024 + 1] }
        ];
        foreach (var bad in broken)
        {
            var http = new FakeHttp(page, bad, Picture(6));
            var result = await Find(http, false, true);
            Assert.Equal(LookupIssue.None, result.Issue);
            Assert.Equal(2, result.GridId);
            Assert.Equal(2, result.Cover!.SteamGridId);
            Assert.Equal(6, result.Cover.Pixels[0]);
            Assert.Equal([Grids, Cdn + "a.png", Cdn + "b.png"], Urls(http));
        }

        var bounded = new FakeHttp(page, Picture(0), Fail(LookupIssue.Missing));
        Assert.Equal(new GridResult(null, null, null, LookupIssue.InvalidImage), await Find(bounded, false, true));
        Assert.Equal(3, bounded.Calls.Count);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task CancellationStopsBeforeTheNextRequest(int completed)
    {
        using var source = new CancellationTokenSource();
        if (completed == 0) await source.CancelAsync();
        int calls = 0;
        var http = new FakeHttp(Ok(GoodGame), Page(Row(1), Row(2, "b.png")), Picture(1), Picture(1))
        {
            AfterCall = () => { if (++calls == completed) source.Cancel(); }
        };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new SteamGridDb(http, Decode).FindAsync(new(7, true, true), Dummy, source.Token));
        Assert.Equal(completed, http.Calls.Count);
    }

    [Fact]
    public async Task CancellationWhileDecodingDiscardsTheCover()
    {
        using var source = new CancellationTokenSource();
        var http = new FakeHttp(Page(Row(1)), Picture(1));
        var provider = new SteamGridDb(http, bytes => { source.Cancel(); return Decode(bytes); });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => provider.FindAsync(new(7, false, true), Dummy, source.Token));
    }
    [Fact]
    public async Task GalleryKeepsThreeDistinctSafePortraitsAndSendsKeyOnlyToApi()
    {
        var http = new FakeHttp(Page(Row(8, "eight.png", 1), Row(9, "nine.png", 8),
            Row(10, "ten.png", 6), Row(11, "eleven.png", 4), Row(12, "adult.png", 11, ",\"nsfw\":true")),
            Picture(9), Picture(9), Picture(11), Picture(8));
        var provider = new SteamGridDb(http, Decode);
        var invalid = await provider.PortraitsAsync(7, "", true, Token);
        Assert.Equal(LookupIssue.InvalidKey, invalid.Issue);
        Assert.Empty(http.Calls);
        var found = await provider.PortraitsAsync(7, Dummy, true, Token);
        Assert.Equal(LookupIssue.None, found.Issue);
        Assert.Equal<long?>([9,11,8], found.Options.Select(x => x.SteamGridId));
        Assert.Equal<string>([Grids, Cdn + "nine.png", Cdn + "ten.png", Cdn + "eleven.png", Cdn + "eight.png"],
            http.Calls.Select(c => c.Url));
        Assert.Equal(Dummy, http.Calls[0].Bearer);
        Assert.All(http.Calls.Skip(1), c => Assert.Null(c.Bearer));
    }
}
