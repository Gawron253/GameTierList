using System.Net;
using System.Text;
using System.Text.Json;
using GameTierList.Core;
using Xunit;

namespace GameTierList.Infrastructure.Tests;

public sealed class SteamStoreTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private const DetailsProvider Mode = DetailsProvider.Steam;
    private const string Dummy = "unrelated-key";
    private const string Format = "steam/apps/7/${FILENAME}";
    private const string Hash = "0123456789abcdef0123456789abcdef01234567";
    private const string Cdn = "https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/";
    private const string Api = "https://api.steampowered.com/IStoreBrowseService/GetItems/v1/?input_json=";
    private sealed class Handler(Func<Uri, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Assert.Null(request.Headers.Authorization);
            Assert.Null(request.Headers.Referrer);
            Assert.False(request.Headers.Contains("Cookie"));
            Assert.Null(request.Content);
            Assert.DoesNotContain(Dummy, request.ToString(), StringComparison.Ordinal);
            Assert.Equal(HttpMethod.Get, request.Method);
            return send(request.RequestUri!, token);
        }
    }

    private static OnlineDetails Client(Func<Uri, CancellationToken, Task<HttpResponseMessage>> send, string? region = null) =>
        new(_ => throw new InvalidOperationException(), _ => throw new InvalidOperationException(),
            () => new Handler(send), new(TimeProvider.System, TimeSpan.Zero),
            b => b is [42] ? new Cover(new byte[Cover.ByteCount]) : throw new InvalidDataException(), region);

    private static Task<HttpResponseMessage> Json(params object[] items) => Task.FromResult(new HttpResponseMessage
    {
        Content = new StringContent(JsonSerializer.Serialize(new { response = new { store_items = items } }), Encoding.UTF8, "application/json")
    });

    private static Task<HttpResponseMessage> Image(byte b)
    {
        var content = new ByteArrayContent([b]);
        content.Headers.ContentType = new("image/jpeg");
        return Task.FromResult(new HttpResponseMessage { Content = content });
    }

    private static object Item(string? large = "tall.jpg", string? small = "small.jpg", string format = Format) =>
        new { appid = 7, id = 7, item_type = 0, success = 1, name = "Seven",
            assets = new { asset_url_format = format, library_capsule_2x = large, library_capsule = small } };

    [Fact]
    public async Task OutOfOrderExactJoinsUseOnlyNeededIdsAndPreferTheReturnedHashedPortrait()
    {
        var calls = new List<Uri>();
        var service = Client((uri, _) =>
        {
            calls.Add(uri);
            if (calls.Count == 1)
            {
                Assert.StartsWith(Api, uri.AbsoluteUri, StringComparison.Ordinal);
                string json = Uri.UnescapeDataString(uri.AbsoluteUri[Api.Length..]);
                Assert.Equal("""{"ids":[{"appid":3},{"appid":7},{"appid":19}],"context":{"language":"english","country_code":"US","steam_realm":1},"data_request":{"include_assets":true}}""", json);
                return Json(new { appid = 19, success = 15 }, Item(Hash + "/special.jpg", format: Format + "?t=789"),
                    new { appid = 3, name = "Three", success = 1, assets = new { library_capsule = "unneeded.jpg" } });
            }
            Assert.Equal(Cdn + "7/" + Hash + "/special.jpg?t=789", uri.AbsoluteUri);
            return Image(42);
        });
        var result = await service.FindAsync([new(19,true,true),new(7,false,true),new(3,true,false),new(7,false,true),new(5,false,false)],
            Mode, Dummy, null, Token);
        Assert.Equal(2, calls.Count);
        Assert.Equal(1, result.Unresolved);
        Assert.Equal(LookupIssue.Missing, result.Issue);
        Assert.Equal<uint>([3,7], result.Results.Select(r => r.AppId));
        Assert.Equal("Three", result.Results[0].Title);
        Assert.Null(result.Results[0].Cover);
        Assert.Null(result.Results[1].Title);
        Assert.NotNull(result.Results[1].Cover);
    }

    private static readonly object RegionLocked = new { appid = 7, id = 7, item_type = 0, success = 15, visible = false,
        unvailable_for_country_restriction = true, name = "Seven" };

    [Fact]
    public async Task RegionalEditionIsRequestedOnceMoreFromTheHomeCountryWithOnlyItsOwnId()
    {
        var queries = new List<string>();
        var service = Client((uri, _) =>
        {
            if (!uri.AbsoluteUri.StartsWith(Api, StringComparison.Ordinal)) return Image(42);
            queries.Add(Uri.UnescapeDataString(uri.AbsoluteUri[Api.Length..]));
            return queries.Count == 1 ? Json(RegionLocked, new { appid = 9, success = 15, visible = false }, new { appid = 3, name = "Three", success = 1 })
                : Json(Item());
        }, region: "PL");
        var result = await service.FindAsync([new(3, true, false), new(7, true, true), new(9, true, false)], Mode, null, null, Token);
        Assert.Equal(2, queries.Count);
        Assert.Contains("\"country_code\":\"US\"", queries[0], StringComparison.Ordinal);
        Assert.Equal("""{"ids":[{"appid":7}],"context":{"language":"english","country_code":"PL","steam_realm":1},"data_request":{"include_assets":true}}""", queries[1]);
        Assert.Equal<uint>([3, 7], result.Results.Select(r => r.AppId));
        Assert.Equal("Seven", result.Results[1].Title);
        Assert.NotNull(result.Results[1].Cover);
        Assert.Equal(1, result.Unresolved);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("US")]
    public async Task RegionalEditionStaysUnresolvedWithoutAnotherCountry(string? region)
    {
        int calls = 0;
        var service = Client((_, _) => { calls++; return Json(RegionLocked); }, region);
        var result = await service.FindAsync([new(7, true, true)], Mode, null, null, Token);
        Assert.Equal(1, calls);
        Assert.Empty(result.Results);
        Assert.Equal(LookupIssue.Missing, result.Issue);
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task FailedRegionalRequestKeepsTheFirstResults(HttpStatusCode status)
    {
        int calls = 0;
        var service = Client((_, _) => ++calls == 1 ? Json(RegionLocked, new { appid = 3, name = "Three", success = 1 })
            : Task.FromResult(new HttpResponseMessage(status)), region: "PL");
        var result = await service.FindAsync([new(3, true, false), new(7, true, true)], Mode, null, null, Token);
        Assert.Equal(2, calls);
        Assert.Equal("Three", Assert.Single(result.Results).Title);
        Assert.Equal(1, result.Unresolved);
    }

    [Theory]
    [InlineData("steam/apps/8/${FILENAME}", "pic.jpg")]
    [InlineData("steam/apps/7/${FILENAME}?t=1&token=x", "pic.jpg")]
    [InlineData("steam/apps/7/${FILENAME}?t=-1", "pic.jpg")]
    [InlineData("https://elsewhere.invalid/steam/apps/7/${FILENAME}", "pic.jpg")]
    [InlineData("steam/apps/7/header.jpg", "pic.jpg")]
    [InlineData(Format, "https://elsewhere.invalid/pic.jpg")]
    [InlineData(Format, "//host/pic.jpg")]
    [InlineData(Format, "../pic.jpg")]
    [InlineData(Format, "a\\pic.jpg")]
    [InlineData(Format, "a%2fpic.jpg")]
    [InlineData(Format, "not-a-hash/pic.jpg")]
    [InlineData(Format, "file.jpg#other")]
    [InlineData(Format, "file.gif")]
    [InlineData(Format, "file.png?secret")]
    [InlineData(Format, "file.png\n")]
    public async Task UnsafeArtworkNeverLeavesApiAndValidTitleSurvives(string format, string file)
    {
        int calls = 0;
        var client = Client((uri, _) =>
        {
            Assert.StartsWith(Api, uri.AbsoluteUri, StringComparison.Ordinal);
            calls++;
            return Json(Item(file, null, format));
        });
        var result = await client.FindAsync([new(7,true,true)], Mode, null, null, Token);
        Assert.Equal(1, calls);
        Assert.Equal("Seven", Assert.Single(result.Results).Title);
        Assert.Null(result.Results[0].Cover);
        Assert.Equal(LookupIssue.InvalidResponse, result.Issue);
    }

    [Theory]
    [InlineData(404)]
    [InlineData(200)]
    public async Task OnlyAnExplicitSmallerAssetCanReplaceMissingOrBrokenLargePortrait(int firstStatus)
    {
        var paths = new List<string>();
        var client = Client((uri, _) =>
        {
            if (uri.Host == "api.steampowered.com") return Json(Item());
            paths.Add(uri.AbsoluteUri);
            if (paths.Count == 1 && firstStatus != 200) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            return Image(paths.Count == 1 ? (byte)0 : (byte)42);
        });
        var result = await client.FindAsync([new(7,true,true)], Mode, Dummy, null, Token);
        Assert.Equal([Cdn+"7/tall.jpg", Cdn+"7/small.jpg"], paths);
        Assert.NotNull(Assert.Single(result.Results).Cover);
        Assert.Equal(0, result.Unresolved);
    }

    [Fact]
    public async Task AmbiguousMismatchedAndNonAppRecordsDoNotResolveOrStartDownloads()
    {
        var client = Client((uri, _) =>
        {
            Assert.StartsWith(Api, uri.AbsoluteUri, StringComparison.Ordinal);
            return Json(Item(), Item(), new { appid = 1, id = 2, success = 1, name = "Conflict" },
                new { appid = 2, success = 1, name = "Not an app", item_type = 1 },
                new { appid = 3, success = 1, name = "Delisted", visible = false },
                new { appid = 4, success = 1, name = "Unrequested" });
        });
        var result = await client.FindAsync([new(7,true,true),new(1,true,true),new(2,true,true),new(3,true,true)], Mode, null, null, Token);
        Assert.Empty(result.Results);
        Assert.Equal(4, result.Unresolved);
    }

    [Theory]
    [InlineData(301)]
    [InlineData(307)]
    [InlineData(401)]
    [InlineData(403)]
    [InlineData(429)]
    [InlineData(500)]
    public async Task FailingApiStopsWithoutRetriesCredentialsOrProviderFallback(int code)
    {
        int calls = 0;
        var client = Client((_, _) =>
        {
            calls++;
            return Task.FromResult(new HttpResponseMessage((HttpStatusCode)code) { Headers = { Location = new Uri(Cdn + "7/tall.jpg") } });
        });
        var requests = Enumerable.Range(1, 21).Select(i => new DetailRequest((uint)i, true, true)).ToArray();
        var result = await client.FindAsync(requests, Mode, Dummy, null, Token);
        if (code == 429)
        {
            Assert.Equal(LookupIssue.RateLimited, result.Issue);
            await client.FindAsync(requests, Mode, null, null, Token);
        }
        Assert.Equal(1, calls);
        Assert.Equal(21, result.Unresolved);
        Assert.Empty(result.Results);
    }

    [Fact]
    public async Task CoverThrottleKeepsAllNamesInResponseAndStopsRequests()
    {
        int calls = 0;
        var client = Client((_, _) => ++calls == 1 ? Json(Item(), new { appid = 9, success = 1, name = "Nine" })
            : Task.FromResult(new HttpResponseMessage(HttpStatusCode.TooManyRequests)));
        var result = await client.FindAsync([new(7,true,true),new(9,true,true)], Mode, null, null, Token);
        Assert.Equal(LookupIssue.RateLimited, result.Issue);
        Assert.Equal(["Seven","Nine"], result.Results.Select(r => r.Title));
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task NamesOnlyRequestsNoAssetsAndChunksWithoutSendingPlaceholders()
    {
        var batches = new List<int>();
        var client = Client((uri, _) =>
        {
            using var json = JsonDocument.Parse(Uri.UnescapeDataString(uri.AbsoluteUri[Api.Length..]));
            Assert.False(json.RootElement.GetProperty("data_request").GetProperty("include_assets").GetBoolean());
            batches.Add(json.RootElement.GetProperty("ids").GetArrayLength());
            return Json();
        });
        var requests = Enumerable.Range(1, 42).Select(i => new DetailRequest((uint)i, true, false)).ToArray();
        var result = await client.FindAsync(requests, Mode, null, null, Token);
        Assert.Equal(42, result.Unresolved);
        Assert.Equal([20,20,2], batches);
    }

    [Fact]
    public async Task CancellationDuringImageStopsTheWholeLookup()
    {
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var client = Client((uri, _) =>
        {
            if (uri.Host == "api.steampowered.com") return Json(Item());
            cancel.Cancel();
            return Image(42);
        });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.FindAsync([new(7,true,true)], Mode, null, null, cancel.Token));
    }

    [Theory]
    [InlineData(true, false, false, 1704067200L)]
    [InlineData(false, true, false, 1704067200L)]
    [InlineData(false, false, true, 1704067200L)]
    [InlineData(false, false, false, 4294967295L)]
    [InlineData(false, false, false, 0L)]
    public async Task UncertainReleaseDoesNotBecomeAPlayOrReleaseDate(bool upcoming, bool abridged, bool custom, long seconds)
    {
        var release = new Dictionary<string, object>
        {
            ["steam_release_date"] = seconds,
            ["is_coming_soon"] = upcoming,
            ["is_abridged_release_date"] = abridged
        };
        if (custom) release.Add("custom_release_date_message", "Next year");
        var service = Client((_, _) => Json(new { appid = 7, success = 1, release,
            basic_info = new { short_description = "Adventure" } }));
        var information = await service.OverviewAsync(7, Token);
        Assert.Equal("Adventure", information!.Description);
        Assert.Null(information.SteamRelease);
    }
}
