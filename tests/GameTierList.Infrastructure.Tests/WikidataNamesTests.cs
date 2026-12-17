using System.Globalization;
using System.Text;
using System.Text.Json;
using Xunit;

namespace GameTierList.Infrastructure.Tests;

// Synthetic IDs and labels only. Nothing here reaches the network.
public sealed class WikidataNamesTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private sealed class FakeHttp(Func<ProviderReply> reply) : IProviderHttp
    {
        internal List<(Uri Uri, string Accept, int MaxBytes, string? Bearer)> Calls { get; } = [];

        public Task<ProviderReply> GetAsync(Uri uri, string accept, int maxBytes, string? bearer, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            Calls.Add((uri, accept, maxBytes, bearer));
            return Task.FromResult(reply());
        }
    }

    private static FakeHttp Json(string json) =>
        new(() => new(LookupIssue.None, "application/sparql-results+json", Encoding.UTF8.GetBytes(json)));

    private static string Results(params string[] rows) =>
        $$$"""{"head":{"vars":["app","item","en","mul","ids"]},"results":{"bindings":[{{{string.Join(',', rows)}}}]}}""";

    private static string Label(string name, string value, string? language = null) =>
        $$$""","{{{name}}}":{"xml:lang":"{{{language ?? name}}}","type":"literal","value":{{{JsonSerializer.Serialize(value)}}}}""";

    private static string Row(string app, int item, string labels, string ids = "1") =>
        $$$"""
        {"app":{"type":"literal","value":"{{{app}}}"},
         "item":{"type":"uri","value":"http://www.wikidata.org/entity/Q{{{item}}}"}{{{labels}}},
         "ids":{"datatype":"http://www.w3.org/2001/XMLSchema#integer","type":"literal","value":"{{{ids}}}"}}
        """;

    private static Task<NameBatch> Find(FakeHttp http, params uint[] ids) => new WikidataNames(http).FindAsync(ids, Token);

    [Fact]
    public async Task SendsOneExactGetWithOnlyTheRequestedIds()
    {
        var http = Json(Results());
        await Find(http, 7, 4294967295, 7);

        var call = Assert.Single(http.Calls);
        Assert.Equal("application/sparql-results+json", call.Accept);
        Assert.Equal(256 * 1024, call.MaxBytes);
        Assert.Null(call.Bearer);
        const string prefix = "https://query-next.wikidata.org/sparql?query=";
        Assert.StartsWith(prefix, call.Uri.OriginalString, StringComparison.Ordinal);
        Assert.Equal("PREFIX wdt: <http://www.wikidata.org/prop/direct/> " +
            "PREFIX rdfs: <http://www.w3.org/2000/01/rdf-schema#> " +
            "SELECT ?app ?item ?en ?mul (COUNT(DISTINCT ?id) AS ?ids) WHERE { " +
            "VALUES ?app { \"7\" \"4294967295\" } " +
            "?item wdt:P1733 ?app . ?item wdt:P1733 ?id . " +
            "OPTIONAL { ?item rdfs:label ?en . FILTER(LANG(?en) = \"en\") } " +
            "OPTIONAL { ?item rdfs:label ?mul . FILTER(LANG(?mul) = \"mul\") } " +
            "} GROUP BY ?app ?item ?en ?mul LIMIT 100",
            Uri.UnescapeDataString(call.Uri.OriginalString[prefix.Length..]));
    }

    [Fact]
    public async Task LargestBatchFitsTheTransportUrlRules()
    {
        var http = Json(Results());
        await Find(http, [.. Enumerable.Range(0, 20).Select(i => uint.MaxValue - (uint)i)]);
        var uri = Assert.Single(http.Calls).Uri;
        Assert.True(uri.IsWellFormedOriginalString());
        Assert.True(uri.OriginalString.Length <= 8192);
        Assert.Equal("/sparql", uri.AbsolutePath);
        Assert.Empty(uri.Fragment);
    }

    [Fact]
    public async Task RejectsOversizedOrZeroBatchesBeforeAnyRequest()
    {
        var http = Json(Results());
        await Assert.ThrowsAsync<ArgumentException>(() => Find(http, [.. Enumerable.Range(1, 21).Select(i => (uint)i)]));
        await Assert.ThrowsAsync<ArgumentException>(() => Find(http, 7, 0));
        var empty = await Find(http);
        Assert.Equal(LookupIssue.None, empty.Issue);
        Assert.Empty(empty.Titles);
        Assert.Empty(http.Calls);
    }

    [Fact]
    public async Task JoinsByIdRegardlessOfRowOrder()
    {
        var result = await Find(Json(Results(
            Row("9", 2, Label("en", "Sample Nine")), Row("7", 1, Label("en", " Sample: Seven™ ")))), 7, 9);
        Assert.Equal(LookupIssue.None, result.Issue);
        Assert.Equal(2, result.Titles.Count);
        Assert.Equal("Sample: Seven™", result.Titles[7]);
        Assert.Equal("Sample Nine", result.Titles[9]);
    }

    [Fact]
    public async Task PrefersEnglishThenTheDefaultLabel()
    {
        var result = await Find(Json(Results(
            Row("7", 1, Label("mul", "Default Seven") + Label("en", "English Seven")),
            Row("8", 2, Label("mul", "Default Eight")))), 7, 8);
        Assert.Equal(LookupIssue.None, result.Issue);
        Assert.Equal("English Seven", result.Titles[7]);
        Assert.Equal("Default Eight", result.Titles[8]);
    }

    [Fact]
    public async Task KeepsGoodTitlesWhenOthersAreMissingOrAmbiguous()
    {
        var result = await Find(Json(Results(
            Row("1", 1, Label("en", "Good")),
            Row("2", 2, Label("en", "First")), Row("2", 3, Label("en", "Second")),
            Row("3", 4, Label("en", "Same")), Row("3", 5, Label("en", "Same")), Row("3", 6, Label("en", "Same")),
            Row("4", 7, Label("en", "Several editions"), ids: "2"),
            Row("5", 8, ""),
            Row("6", 9, ""), Row("6", 10, Label("en", "One of two items")))), 1, 2, 3, 4, 5, 6, 7);
        Assert.Equal(LookupIssue.Missing, result.Issue);
        Assert.Equal("Good", Assert.Single(result.Titles).Value);
        Assert.True(result.Titles.ContainsKey(1));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Two\nlines")]
    [InlineData("https://example.invalid/")]
    [InlineData("store.steampowered.com/app/7")]
    public async Task DropsUnusableTitles(string title)
    {
        var result = await Find(Json(Results(Row("7", 1, Label("en", title) + Label("mul", "Not a substitute")),
            Row("8", 2, Label("en", "Good")))), 7, 8);
        Assert.Equal(LookupIssue.Missing, result.Issue);
        Assert.Equal(8u, Assert.Single(result.Titles).Key);
    }

    [Theory]
    [InlineData("""{"app":{"type":"literal","value":"7"}}""")]
    [InlineData("""{"app":{"type":"literal","value":"7"},"item":1,"ids":2}""")]
    [InlineData("""{"app":{"type":"literal","value":"7"},"item":{"type":"uri","value":"http://www.wikidata.org/entity/Q1"},"ids":{"type":"literal","value":"1"},"en":{"type":"literal","xml:lang":"en","value":"\ud800"}}""")]
    public async Task BadRowRejectsOnlyItsOwnId(string row)
    {
        var result = await Find(Json(Results(row, Row("8", 2, Label("en", "Good")))), 7, 8);
        Assert.Equal(LookupIssue.InvalidResponse, result.Issue);
        Assert.Equal(8u, Assert.Single(result.Titles).Key);
    }

    [Fact]
    public async Task RejectsWrongLanguageEntityOrCount()
    {
        string good = Row("7", 1, Label("en", "Sample"));
        foreach (var row in new[]
        {
            Row("7", 1, Label("en", "Beispiel", "de")),
            good.Replace("entity/Q1", "entity/P1", StringComparison.Ordinal),
            good.Replace("entity/Q1", "entity/Q", StringComparison.Ordinal),
            good.Replace("www.wikidata.org", "example.invalid", StringComparison.Ordinal),
            good.Replace("\"uri\"", "\"bnode\"", StringComparison.Ordinal),
            Row("7", 1, Label("en", "Sample"), ids: "0"),
            Row("7", 1, Label("en", "Sample"), ids: "many"),
        })
        {
            var result = await Find(Json(Results(row)), 7);
            Assert.Equal(LookupIssue.InvalidResponse, result.Issue);
            Assert.Empty(result.Titles);
        }
    }

    [Theory]
    [InlineData("8")]
    [InlineData("07")]
    [InlineData(" 7")]
    [InlineData("7.0")]
    public async Task UnrequestedIdRejectsTheWholeResponse(string app)
    {
        var result = await Find(Json(Results(Row("7", 1, Label("en", "Good")), Row(app, 2, Label("en", "Other")))), 7);
        Assert.Equal(LookupIssue.InvalidResponse, result.Issue);
        Assert.Empty(result.Titles);
    }

    [Theory]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("""{"head":{},"boolean":true}""")]
    [InlineData("""{"results":{"bindings":{}}}""")]
    [InlineData("""{"results":{"bindings":[]},"results":{"bindings":[]}}""")]
    [InlineData("""{"results":{"bindings":[null]}}""")]
    [InlineData("""{"results":{"bindings":[{"item":{"type":"uri","value":"http://www.wikidata.org/entity/Q1"}}]}}""")]
    public async Task RejectsMalformedDocuments(string json)
    {
        var result = await Find(Json(json), 7);
        Assert.Equal(LookupIssue.InvalidResponse, result.Issue);
        Assert.Empty(result.Titles);
    }

    [Fact]
    public async Task RejectsATimeoutTraceAppendedToASuccessfulBody()
    {
        var result = await Find(Json(Results(Row("7", 1, Label("en", "Sample"))) + "\njava.util.concurrent.TimeoutException"), 7);
        Assert.Equal(LookupIssue.InvalidResponse, result.Issue);
        Assert.Empty(result.Titles);
    }

    [Theory]
    [InlineData(99, LookupIssue.Missing, 1)]
    [InlineData(100, LookupIssue.InvalidResponse, 0)]
    public async Task RejectsAPossiblyTruncatedResult(int count, LookupIssue issue, int found)
    {
        var rows = Enumerable.Range(1, count).Select(i =>
            Row(i == 1 ? "7" : "8", i, Label("en", i.ToString(CultureInfo.InvariantCulture))));
        var result = await Find(Json(Results([.. rows])), 7, 8);
        Assert.Equal(issue, result.Issue);
        Assert.Equal(found, result.Titles.Count);
    }

    [Theory]
    [InlineData(LookupIssue.RateLimited, LookupIssue.RateLimited)]
    [InlineData(LookupIssue.Network, LookupIssue.Network)]
    [InlineData(LookupIssue.Limit, LookupIssue.Limit)]
    [InlineData(LookupIssue.InvalidResponse, LookupIssue.InvalidResponse)]
    [InlineData(LookupIssue.Missing, LookupIssue.InvalidResponse)]
    public async Task ReportsTransportFailureWithoutRetry(LookupIssue issue, LookupIssue expected)
    {
        var http = new FakeHttp(() => new(issue, "", []));
        var result = await Find(http, 7);
        Assert.Equal(expected, result.Issue);
        Assert.Empty(result.Titles);
        Assert.Single(http.Calls);
    }

    [Fact]
    public async Task EmptyResultIsMissing()
    {
        var result = await Find(Json(Results()), 7);
        Assert.Equal(LookupIssue.Missing, result.Issue);
        Assert.Empty(result.Titles);
    }

    [Fact]
    public async Task CancellationBeforeOrDuringTheRequestPublishesNothing()
    {
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var http = new FakeHttp(() =>
        {
            source.Cancel();
            return new(LookupIssue.None, "application/json", Encoding.UTF8.GetBytes(Results(Row("7", 1, Label("en", "Late")))));
        });
        var names = new WikidataNames(http);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => names.FindAsync([7], source.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => names.FindAsync([7], source.Token));
        Assert.Single(http.Calls);
    }
}
