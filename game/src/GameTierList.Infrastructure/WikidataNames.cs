using System.Globalization;
using System.Text.Json;
using GameTierList.Core;

namespace GameTierList.Infrastructure;

// Key-free names joined on the exact Steam application ID (P1733). Sends only the
// requested AppIDs. An AppID without one unambiguous item and title stays unresolved.
internal sealed class WikidataNames(IProviderHttp http) : INameSource
{
    internal const int MaxBatch = 20;
    internal const int MaxRows = 100;
    internal const int MaxBytes = 256 * 1024;
    internal const string Accept = "application/sparql-results+json";
    private const string Endpoint = "https://query-next.wikidata.org/sparql?query=";
    private const string EntityPrefix = "http://www.wikidata.org/entity/Q";
    private static readonly JsonDocumentOptions JsonOptions = new() { AllowDuplicateProperties = false, MaxDepth = 16 };

    public async Task<NameBatch> FindAsync(IReadOnlyList<uint> appIds, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (appIds.Count > MaxBatch || appIds.Contains(0u))
            throw new ArgumentException("Expected at most 20 nonzero AppIDs.", nameof(appIds));
        var requested = appIds.Distinct().ToDictionary(id => id.ToString(CultureInfo.InvariantCulture), StringComparer.Ordinal);
        if (requested.Count == 0) return Fail(LookupIssue.None);

        var reply = await http.GetAsync(CreateUri(requested.Keys), Accept, MaxBytes, null, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        // Absent games are an empty 200 result. A 404 means the endpoint itself is gone.
        if (reply.Issue == LookupIssue.Missing) return Fail(LookupIssue.InvalidResponse);
        if (reply.Issue != LookupIssue.None) return Fail(reply.Issue);
        try
        {
            using var document = JsonDocument.Parse(reply.Body, JsonOptions);
            return Read(document.RootElement, requested);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException)
        {
            return Fail(LookupIssue.InvalidResponse);
        }
    }

    // wdt: matches best-rank statements only, so deprecated IDs never join. Return a count
    // of the item's IDs, not the unrelated IDs. Standard SPARQL 1.1 without Blazegraph
    // extensions, as the v1 backend is being replaced.
    internal static Uri CreateUri(IEnumerable<string> ids) => new(Endpoint + Uri.EscapeDataString(
        "PREFIX wdt: <http://www.wikidata.org/prop/direct/> " +
        "PREFIX rdfs: <http://www.w3.org/2000/01/rdf-schema#> " +
        "SELECT ?app ?item ?en ?mul (COUNT(DISTINCT ?id) AS ?ids) WHERE { " +
        $"VALUES ?app {{ {string.Join(' ', ids.Select(id => $"\"{id}\""))} }} " +
        "?item wdt:P1733 ?app . ?item wdt:P1733 ?id . " +
        "OPTIONAL { ?item rdfs:label ?en . FILTER(LANG(?en) = \"en\") } " +
        "OPTIONAL { ?item rdfs:label ?mul . FILTER(LANG(?mul) = \"mul\") } " +
        $"}} GROUP BY ?app ?item ?en ?mul LIMIT {MaxRows}"));

    private static NameBatch Read(JsonElement root, Dictionary<string, uint> requested)
    {
        var rows = root.GetProperty("results").GetProperty("bindings");
        // A full page may hide a second item for an otherwise accepted AppID.
        if (rows.GetArrayLength() >= MaxRows) return Fail(LookupIssue.InvalidResponse);

        var titles = new Dictionary<uint, string>();
        var seen = new HashSet<uint>();
        bool malformed = false;
        foreach (var row in rows.EnumerateArray())
        {
            // A row that cannot be tied to a requested ID could conflict with any of them.
            var app = row.GetProperty("app");
            if (app.GetProperty("type").GetString() != "literal" ||
                !requested.TryGetValue(app.GetProperty("value").GetString() ?? "", out uint id))
                return Fail(LookupIssue.InvalidResponse);
            if (!seen.Add(id))
            {
                titles.Remove(id);
                continue;
            }
            if (!TryTitle(row, out string? title)) malformed = true;
            else if (title != null) titles.Add(id, title);
        }
        return new(titles, malformed ? LookupIssue.InvalidResponse
            : titles.Count == requested.Count ? LookupIssue.None : LookupIssue.Missing);
    }

    // False only for a malformed row. A null title is missing, unusable or shared by several IDs.
    private static bool TryTitle(JsonElement row, out string? title)
    {
        title = null;
        try
        {
            var item = row.GetProperty("item");
            string entity = item.GetProperty("value").GetString() ?? "";
            if (item.GetProperty("type").GetString() != "uri" ||
                !entity.StartsWith(EntityPrefix, StringComparison.Ordinal) || entity.Length == EntityPrefix.Length ||
                entity.AsSpan(EntityPrefix.Length).ContainsAnyExceptInRange('0', '9') ||
                !int.TryParse(row.GetProperty("ids").GetProperty("value").GetString(), NumberStyles.None,
                    CultureInfo.InvariantCulture, out int ids) || ids < 1)
                return false;
            // "mul" is Wikidata's default label wherever a language has none of its own.
            string language = row.TryGetProperty("en", out var label) ? "en" : "mul";
            if (language == "mul" && !row.TryGetProperty("mul", out label)) return true;
            if (label.GetProperty("type").GetString() != "literal" || label.GetProperty("xml:lang").GetString() != language)
                return false;
            string? text = label.GetProperty("value").GetString()?.Trim();
            if (text == null) return false;
            // One item can cover several editions, so its label may not name this AppID.
            if (ids == 1 && CollectionSnapshot.IsValidTitle(text)) title = text;
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
        {
            return false;
        }
    }

    private static NameBatch Fail(LookupIssue issue) => new(new Dictionary<uint, string>(), issue);
}
