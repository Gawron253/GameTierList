using System.Text;
using System.Text.Json;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using GameTierList.Core;

namespace GameTierList.Infrastructure;

public static class SavedReplayPage
{
    public const int MaxBytes = 16 * 1024 * 1024;
    private const int MaxDepth = 128;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private static readonly JsonDocumentOptions JsonOptions = new() { AllowDuplicateProperties = false, MaxDepth = 64 };

    public static async Task<ReplayResult> ReadAsync(Stream source, int year, int? gamesPlayed, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (gamesPlayed < 0)
            return new ReplayFailure(ReplayError.InvalidGamesPlayed);
        if (year is < 1 or > 9999)
            return new ReplayFailure(ReplayError.InvalidYear);
        if (source.CanSeek && source.Length - source.Position > MaxBytes)
            return new ReplayFailure(ReplayError.PageTooLarge);

        using var buffer = new MemoryStream();
        var chunk = new byte[65536];
        while (true)
        {
            int remaining = MaxBytes - (int)buffer.Length;
            int read = await source.ReadAsync(chunk.AsMemory(0, Math.Min(chunk.Length, remaining + 1)), cancellationToken)
                .ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (read == 0)
                break;
            if (read > remaining)
                return new ReplayFailure(ReplayError.PageTooLarge);
            buffer.Write(chunk, 0, read);
        }

        string html;
        try
        {
            html = StrictUtf8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
        }
        catch (DecoderFallbackException)
        {
            return new ReplayFailure(ReplayError.UnsupportedPage);
        }

        // A standalone parser has no resource loader, browser or JavaScript engine.
        int elements = 0;
        int noscriptDepth = 0;
        var parser = new HtmlParser(new HtmlParserOptions
        {
            MaximumDepth = MaxDepth,
            IsScripting = false,
            // The streamed annual headline uses comment boundaries and a title separator.
            SkipComments = false,
            // With scripting disabled, HTML error recovery can move children of a head
            // noscript into the body. Preserve their inactive status across that move.
            OnToken = (token, _) =>
            {
                if (token.Name != "noscript")
                    return;
                if (token.Type == HtmlTokenType.StartTag)
                    noscriptDepth++;
                else if (token.Type == HtmlTokenType.EndTag && noscriptDepth > 0)
                    noscriptDepth--;
            },
            OnCreated = (element, _) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (++elements > 150_000)
                    throw new PageLimitException();
                if (noscriptDepth > 0 && element.LocalName is not ("html" or "head" or "body"))
                    element.SetAttribute("hidden", "");
            }
        });

        try
        {
            using var document = await parser.ParseDocumentAsync(html, cancellationToken).ConfigureAwait(false);
            if (document.QuerySelectorAll("form input[type=password]").Any(ReplayHeadline.IsActive))
                return new ReplayFailure(ReplayError.AccessRequired);

            var blocks = document.QuerySelectorAll("#valve-ssr-data");
            if (blocks.Length > 1)
                return new ReplayFailure(ReplayError.AmbiguousPage);
            if (blocks.Length == 0 || !blocks[0].Matches("script[type='application/json']:not([src])") ||
                blocks[0].Closest("noscript, template, svg, [hidden]") != null)
                return new ReplayFailure(ReplayError.UnsupportedPage);

            int depth = 0;
            for (var node = blocks[0].ParentElement; node != null; node = node.ParentElement)
                if (++depth >= MaxDepth - 1)
                    return new ReplayFailure(ReplayError.PageTooLarge);

            var result = Decode(blocks[0].TextContent, document, year, gamesPlayed, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            return result;
        }
        catch (PageLimitException)
        {
            return new ReplayFailure(ReplayError.PageTooLarge);
        }
    }

    private static ReplayResult Decode(string payload, IDocument document, int year, int? gamesPlayed,
        CancellationToken cancellationToken)
    {
        try
        {
            using var context = JsonDocument.Parse(payload, JsonOptions);
            var route = Field(context.RootElement, "route");
            if (route.ValueKind != JsonValueKind.String || !route.ValueEquals("/replay/:steamid/:year"))
                return new ReplayFailure(ReplayError.UnsupportedPage);
            var queryData = Field(Field(context.RootElement, "renderContext"), "queryData");
            if (queryData.ValueKind != JsonValueKind.String)
                return new ReplayFailure(ReplayError.UnsupportedPage);

            cancellationToken.ThrowIfCancellationRequested();
            using var cache = JsonDocument.Parse(queryData.GetString()!, JsonOptions);
            var queries = Field(cache.RootElement, "queries");
            if (queries.ValueKind != JsonValueKind.Array)
                return new ReplayFailure(ReplayError.UnsupportedPage);

            JsonElement selected = default;
            bool otherYear = false;
            foreach (var query in queries.EnumerateArray())
            {
                cancellationToken.ThrowIfCancellationRequested();
                var key = Field(query, "queryKey");
                if (key.ValueKind != JsonValueKind.Array || key.GetArrayLength() < 2 ||
                    key[0].ValueKind != JsonValueKind.String || !key[0].ValueEquals("YIR") ||
                    key[1].ValueKind != JsonValueKind.String || !key[1].ValueEquals("Get"))
                    continue;

                if (key.GetArrayLength() != 4 || key[2].ValueKind != JsonValueKind.String ||
                    string.IsNullOrWhiteSpace(key[2].GetString()) || key[3].ValueKind != JsonValueKind.Number ||
                    !key[3].TryGetInt32(out int queryYear) || queryYear is < 1 or > 9999)
                    return new ReplayFailure(ReplayError.UnsupportedPage);
                if (queryYear != year)
                {
                    otherYear = true;
                    continue;
                }
                if (selected.ValueKind != JsonValueKind.Undefined)
                    return new ReplayFailure(ReplayError.AmbiguousPage);
                selected = query;
            }

            if (selected.ValueKind == JsonValueKind.Undefined)
                return new ReplayFailure(otherYear ? ReplayError.YearMismatch : ReplayError.UnsupportedPage);

            var state = Field(selected, "state");
            var status = Field(state, "status");
            var data = Field(state, "data");
            var result = Field(data, "eResult");
            if (result.ValueKind != JsonValueKind.Number || !result.TryGetInt32(out int code))
                return new ReplayFailure(ReplayError.UnsupportedPage);
            if (code == 15) // Access denied
                return new ReplayFailure(ReplayError.AccessRequired);
            if (code != 1 || status.ValueKind != JsonValueKind.String || !status.ValueEquals("success"))
                return new ReplayFailure(ReplayError.UnsupportedPage);

            var stats = Field(data, "stats");
            var playtime = Field(stats, "playtime_stats");
            if (playtime.ValueKind != JsonValueKind.Object)
                return new ReplayFailure(ReplayError.UnsupportedPage);
            var displayed = ReplayHeadline.ReadCount(document, year, cancellationToken);
            var parsed = ReplayParser.ParseAnnualObject(stats, playtime, displayed ?? gamesPlayed, year, cancellationToken);
            if (parsed is ReplayFailure { Error: ReplayError.InvalidYear })
                return new ReplayFailure(ReplayError.UnsupportedPage);
            if (parsed is not ReplayPreview preview)
                return parsed;
            preview = ReplayStoreItems.Join(preview, queries, cancellationToken);
            if (gamesPlayed == null)
                return preview;
            if (displayed == null)
                return preview with { IsManualCountOnly = true };
            if (displayed != gamesPlayed)
                return new ReplayFailure(ReplayError.CountConflict)
                {
                    ConflictingCounts = (displayed.Value, gamesPlayed.Value, preview.Regular.Length)
                };
            return preview;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            return new ReplayFailure(ReplayError.UnsupportedPage);
        }
    }

    private static JsonElement Field(JsonElement obj, string name) =>
        obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(name, out var value) ? value : default;

    private sealed class PageLimitException : Exception;
}
