using System.Globalization;
using System.Text.Json;
using GameTierList.Core;

namespace GameTierList.Infrastructure;

// Exact Steam AppID lookups from https://www.steamgriddb.com/static/openapi.yml.
// No title search, extra pages or thumbnails. The key goes only to the API host.
internal sealed class SteamGridDb(IProviderHttp http, Func<byte[], Cover> decode) : IGridSource
{
    private const string Api = "https://www.steamgriddb.com/api/v2/";
    private const string Images = "https://cdn2.steamgriddb.com/grid/";
    private const int Width = 600;
    private const int Height = 900;
    private const int PageSize = 50;
    private const int MaxImages = 2;

    // 600x900 is the only documented portrait size that is exactly 2:3.
    private const string Filters = "?dimensions=600x900&mimes=image%2Fpng,image%2Fjpeg&types=static" +
        "&nsfw=false&humor=false&epilepsy=false&limit=50";

    private static readonly JsonDocumentOptions JsonOptions = new() { AllowDuplicateProperties = false, MaxDepth = 16 };
    private static readonly string[] UnsafeTags = ["nsfw", "adult", "humor", "humour", "epilepsy", "animated"];

    private readonly record struct Grid(long Id, long Score, string Url, string MediaType);

    public async Task<GridResult> FindAsync(DetailRequest request, string apiKey, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (request.AppId == 0) return new(null, null, null, LookupIssue.Missing);
        if (!ProviderHttp.ValidKey(apiKey)) return new(null, null, null, LookupIssue.InvalidKey);

        string app = request.AppId.ToString(CultureInfo.InvariantCulture);
        string? title = null;
        var issue = LookupIssue.None;
        if (request.NeedTitle)
        {
            (title, issue) = await GetJsonAsync($"games/steam/{app}", 64 * 1024, apiKey, ReadTitle, token).ConfigureAwait(false);
            // An unlisted game has no grids either. A malformed title can still have a valid cover.
            if (title?.Contains(apiKey, StringComparison.OrdinalIgnoreCase) == true)
                (title, issue) = (null, LookupIssue.InvalidResponse);
            if (issue is not (LookupIssue.None or LookupIssue.InvalidResponse)) return new(null, null, null, issue);
        }
        if (!request.NeedCover) return new(title, null, null, issue);

        var (cover, coverIssue) = await FindCoverAsync(request.AppId, apiKey, token).ConfigureAwait(false);
        if (issue == LookupIssue.None || coverIssue is not (LookupIssue.None or LookupIssue.Missing)) issue = coverIssue;
        return new(title, cover, cover?.SteamGridId, issue);
    }

    private async Task<(Cover?, LookupIssue)> FindCoverAsync(uint app, string apiKey, CancellationToken token)
    {
        var result = await PortraitsAsync(app, apiKey, false, token).ConfigureAwait(false);
        return (result.Options.Count == 0 ? null : result.Options[0], result.Issue);
    }

    internal async Task<PortraitResults> PortraitsAsync(uint app, string apiKey, bool multiple, CancellationToken token)
    {
        if (app == 0) return new([], LookupIssue.Missing);
        if (!ProviderHttp.ValidKey(apiKey)) return new([], LookupIssue.InvalidKey);
        var options = new List<Cover>();
        var (grids, issue) = await GetJsonAsync($"grids/steam/{app.ToString(CultureInfo.InvariantCulture)}{Filters}", 1024 * 1024, apiKey, ReadGrids, token)
            .ConfigureAwait(false);
        if (grids == null) return new(options, issue);

        issue = LookupIssue.Missing;
        // Equal scores keep the provider's order. One alternative covers a broken or removed file.
        foreach (var grid in grids.OrderByDescending(g => g.Score).Take(multiple ? 4 : MaxImages))
        {
            if (grid.Url.Contains(apiKey, StringComparison.OrdinalIgnoreCase)) return new(options, LookupIssue.InvalidResponse);
            const int limit = 8 * 1024 * 1024;
            var reply = await http.GetAsync(new Uri(grid.Url), grid.MediaType, limit, null, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (reply.Issue == LookupIssue.Missing) continue;
            if (reply.Issue is not (LookupIssue.None or LookupIssue.InvalidImage)) return new(options, reply.Issue);
            issue = LookupIssue.InvalidImage;
            if (reply.Issue != LookupIssue.None || reply.MediaType != grid.MediaType || reply.Body.Length is 0 or > limit)
                continue;
            try
            {
                var cover = decode(reply.Body);
                token.ThrowIfCancellationRequested();
                if (!options.Any(c => c.Checksum.SequenceEqual(cover.Checksum)))
                    options.Add(new Cover(cover.Pixels, grid.Id));
                if (!multiple || options.Count == 3) break;
            }
            catch (InvalidDataException) { }
        }
        return new(options, options.Count > 0 ? LookupIssue.None : issue);
    }

    private async Task<(T?, LookupIssue)> GetJsonAsync<T>(string path, int limit, string apiKey,
        Func<JsonElement, (T?, LookupIssue)> read, CancellationToken token) where T : class
    {
        var reply = await http.GetAsync(new Uri(Api + path), "application/json", limit, apiKey, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (reply.Issue != LookupIssue.None) return (null, reply.Issue);
        if (reply.MediaType != "application/json" || reply.Body.Length > limit) return (null, LookupIssue.InvalidResponse);
        try
        {
            using var document = JsonDocument.Parse(reply.Body, JsonOptions);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("success", out var success) || success.ValueKind != JsonValueKind.True ||
                (root.TryGetProperty("errors", out var errors) &&
                    (errors.ValueKind != JsonValueKind.Array || errors.GetArrayLength() != 0)) ||
                !root.TryGetProperty("data", out var data))
                return (null, LookupIssue.InvalidResponse);
            return read(data);
        }
        // Invalid UTF-8 or surrogate escapes surface as InvalidOperationException when read.
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            return (null, LookupIssue.InvalidResponse);
        }
    }

    private static (string?, LookupIssue) ReadTitle(JsonElement game)
    {
        if (game.ValueKind == JsonValueKind.Object && TryPositive(game, "id", out _) &&
            game.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String)
        {
            string title = name.GetString()!.Trim();
            if (CollectionSnapshot.IsValidTitle(title)) return (title, LookupIssue.None);
        }
        return (null, LookupIssue.InvalidResponse);
    }

    private static (List<Grid>?, LookupIssue) ReadGrids(JsonElement data)
    {
        if (data.ValueKind != JsonValueKind.Array || data.GetArrayLength() > PageSize)
            return (null, LookupIssue.InvalidResponse);
        if (data.GetArrayLength() == 0) return (null, LookupIssue.Missing);

        var ids = new HashSet<long>();
        var grids = new List<Grid>();
        foreach (var row in data.EnumerateArray())
        {
            if (row.ValueKind != JsonValueKind.Object || !TryPositive(row, "id", out long id)) continue;
            // One ID describing two grids leaves no reliable provenance.
            if (!ids.Add(id)) return (null, LookupIssue.InvalidResponse);
            if (ReadGrid(row, id) is Grid grid) grids.Add(grid);
        }
        // The request already filters, so rows that all break the filters are a bad response.
        return grids.Count == 0 ? (null, LookupIssue.InvalidResponse) : (grids, LookupIssue.None);
    }

    // The published schema omits flags, size and MIME type. Without them rely on
    // the request filters and the decoder. When present they must agree.
    private static Grid? ReadGrid(JsonElement row, long id)
    {
        long score = 0;
        if (row.TryGetProperty("score", out var votes) &&
            (votes.ValueKind != JsonValueKind.Number || !votes.TryGetInt64(out score))) return null;
        if (!row.TryGetProperty("url", out var link) || link.ValueKind != JsonValueKind.String) return null;
        string url = link.GetString()!;
        if (ImageType(url) is not string type) return null;

        if (!IsAbsentOrFalse(row, "nsfw") || !IsAbsentOrFalse(row, "humor") || !IsAbsentOrFalse(row, "epilepsy") ||
            !IsAbsentOrFalse(row, "adult") || !IsAbsentOrFalse(row, "animated") ||
            !IsAbsentOr(row, "width", Width) || !IsAbsentOr(row, "height", Height)) return null;
        if (row.TryGetProperty("mime", out var mime) &&
            (mime.ValueKind != JsonValueKind.String || mime.GetString() != type)) return null;
        if (row.TryGetProperty("tags", out var tags) && tags.ValueKind != JsonValueKind.Null)
        {
            if (tags.ValueKind != JsonValueKind.Array) return null;
            foreach (var tag in tags.EnumerateArray())
                if (tag.ValueKind != JsonValueKind.String ||
                    UnsafeTags.Contains(tag.GetString()!.Trim(), StringComparer.OrdinalIgnoreCase)) return null;
        }
        return new(id, score, url, type);
    }

    // Accept only a plain file directly under /grid/ on the image host.
    private static string? ImageType(string url)
    {
        if (url.Length > 256 || !url.StartsWith(Images, StringComparison.Ordinal)) return null;
        var file = url.AsSpan(Images.Length);
        int dot = file.IndexOf('.');
        if (dot <= 0) return null;
        foreach (char c in file[..dot])
            if (!char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_')) return null;
        return file[dot..] switch
        {
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            _ => null
        };
    }

    private static bool TryPositive(JsonElement item, string name, out long value)
    {
        value = 0;
        return item.TryGetProperty(name, out var field) && field.ValueKind == JsonValueKind.Number &&
            field.TryGetInt64(out value) && value > 0;
    }

    private static bool IsAbsentOrFalse(JsonElement row, string name) =>
        !row.TryGetProperty(name, out var field) || field.ValueKind == JsonValueKind.False;

    private static bool IsAbsentOr(JsonElement row, string name, int expected) =>
        !row.TryGetProperty(name, out var field) ||
        (field.ValueKind == JsonValueKind.Number && field.TryGetInt32(out int value) && value == expected);
}
