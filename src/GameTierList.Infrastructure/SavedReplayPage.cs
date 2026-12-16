using System.Globalization;
using System.Text;
using System.Text.Json;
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
        if (source.CanSeek && source.Length - source.Position > MaxBytes)
            return new ReplayFailure(ReplayError.PageTooLarge);

        using var buffer = new MemoryStream();
        var chunk = new byte[65536];
        while (true)
        {
            int read = await source.ReadAsync(chunk, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (read == 0)
                break;
            if (buffer.Length + read > MaxBytes)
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
        var parser = new HtmlParser(new HtmlParserOptions
        {
            MaximumDepth = MaxDepth,
            IsScripting = false,
            SkipComments = true,
            OnCreated = (_, _) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (++elements > 150_000)
                    throw new PageLimitException();
            }
        });

        try
        {
            using var document = await parser.ParseDocumentAsync(html, cancellationToken).ConfigureAwait(false);
            if (document.QuerySelector("input[type=password]") != null)
                return new ReplayFailure(ReplayError.AccessRequired);

            var blocks = document.QuerySelectorAll("#valve-ssr-data");
            if (blocks.Length > 1)
                return new ReplayFailure(ReplayError.AmbiguousPage);
            if (blocks.Length == 0 || !blocks[0].Matches("script[type='application/json']:not([src])") ||
                blocks[0].Closest("noscript, template, svg") != null)
                return new ReplayFailure(ReplayError.UnsupportedPage);

            int depth = 0;
            for (var node = blocks[0].ParentElement; node != null; node = node.ParentElement)
                if (++depth >= MaxDepth - 1)
                    return new ReplayFailure(ReplayError.PageTooLarge);

            // The English headline is independent of the array. Other layouts need a manual count.
            int? displayed = null;
            foreach (var label in document.QuerySelectorAll("div"))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (label.ChildElementCount != 0 || label.TextContent.Trim() != "Games Played" ||
                    label.PreviousElementSibling is not { LocalName: "div", ChildElementCount: 0 } number ||
                    !int.TryParse(number.TextContent.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int count))
                    continue;

                if ((displayed.HasValue && displayed != count) || (gamesPlayed.HasValue && gamesPlayed != count))
                    return new ReplayFailure(ReplayError.CountConflict);
                displayed = count;
            }

            var result = Decode(blocks[0].TextContent, year, displayed ?? gamesPlayed, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            return result;
        }
        catch (PageLimitException)
        {
            return new ReplayFailure(ReplayError.PageTooLarge);
        }
    }

    private static ReplayResult Decode(string payload, int year, int? gamesPlayed, CancellationToken cancellationToken)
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
            foreach (var query in queries.EnumerateArray())
            {
                cancellationToken.ThrowIfCancellationRequested();
                var key = Field(query, "queryKey");
                if (key.ValueKind != JsonValueKind.Array || key.GetArrayLength() < 2 ||
                    key[0].ValueKind != JsonValueKind.String || !key[0].ValueEquals("YIR") ||
                    key[1].ValueKind != JsonValueKind.String || !key[1].ValueEquals("Get"))
                    continue;

                if (selected.ValueKind != JsonValueKind.Undefined)
                    return new ReplayFailure(ReplayError.AmbiguousPage);
                selected = query;
            }

            if (selected.ValueKind == JsonValueKind.Undefined)
                return new ReplayFailure(ReplayError.UnsupportedPage);
            var queryKey = selected.GetProperty("queryKey");
            if (queryKey.GetArrayLength() != 4 || queryKey[3].ValueKind != JsonValueKind.Number ||
                !queryKey[3].TryGetInt32(out int queryYear) || queryYear != year)
                return new ReplayFailure(ReplayError.YearMismatch);

            var state = Field(selected, "state");
            var status = Field(state, "status");
            var data = Field(state, "data");
            if (status.ValueKind == JsonValueKind.String && status.ValueEquals("error"))
                return new ReplayFailure(ReplayError.AccessRequired);
            var result = Field(data, "eResult");
            if (status.ValueKind != JsonValueKind.String || !status.ValueEquals("success") ||
                result.ValueKind != JsonValueKind.Number || !result.TryGetInt32(out int code))
                return new ReplayFailure(ReplayError.UnsupportedPage);
            if (code != 1)
                return new ReplayFailure(ReplayError.AccessRequired);

            var stats = Field(data, "stats");
            var playtime = Field(stats, "playtime_stats");
            if (playtime.ValueKind != JsonValueKind.Object)
                return new ReplayFailure(ReplayError.UnsupportedPage);
            return ReplayParser.ParseAnnualObject(stats, playtime, gamesPlayed, year, cancellationToken);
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
