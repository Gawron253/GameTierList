using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using GameTierList.Core;

namespace GameTierList.Infrastructure;

// Experimental, user-initiated Store Browse. The service is not listed in
// Valve's public reference. See docs/REUSE.md for protocol sources and limits.
internal sealed partial class SteamStore(IProviderHttp http, Func<byte[], Cover> decode, string? region = null)
{
    private const string DefaultCountry = "US";
    internal const int BatchSize = 20;
    private const string Api = "https://api.steampowered.com/IStoreBrowseService/GetItems/v1/?input_json=";
    private const string Cdn = "https://shared.akamai.steamstatic.com/store_item_assets/";
    private static readonly string[] Fields = ["library_capsule_2x", "library_capsule"];
    private static readonly JsonDocumentOptions Options = new() { AllowDuplicateProperties = false, MaxDepth = 24 };
    internal sealed record Item(string? Name, List<Uri> Portraits, StoreOverview? Overview = null);
    internal sealed record Reply(Dictionary<uint, Item> Items, LookupIssue Issue);

    [GeneratedRegex(@"^(?:[a-fA-F0-9]{40}/)?[a-zA-Z0-9_-]{1,100}\.(?:png|jpe?g)\z", RegexOptions.CultureInvariant)]
    private static partial Regex Filename();

    [GeneratedRegex(@"^https://shared\.akamai\.steamstatic\.com/store_item_assets/steam/apps/[1-9][0-9]{0,9}/(?:[a-fA-F0-9]{40}/)?[a-zA-Z0-9_-]{1,100}\.(?:png|jpe?g)(?:\?t=[0-9]{1,16})?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Destination();

    internal static bool IsImage(Uri uri) => Destination().IsMatch(uri.OriginalString);

    internal static Uri? Portrait(uint appId, string? format, string? file)
    {
        if (appId == 0 || format == null || format.Length > 120 || file == null || file.Length > 150 ||
            !Filename().IsMatch(file)) return null;
        string folder = "steam/apps/" + appId.ToString(CultureInfo.InvariantCulture) + "/";
        const string placeholder = "${FILENAME}";
        if (!format.StartsWith(folder + placeholder, StringComparison.Ordinal)) return null;
        string url = Cdn + format.Replace(placeholder, file, StringComparison.Ordinal);
        return Destination().IsMatch(url) ? new Uri(url) : null;
    }

    // Two-letter country from Windows, or null for a world or numeric region.
    internal static string? HomeCountry()
    {
        try
        {
            string code = RegionInfo.CurrentRegion.TwoLetterISORegionName;
            return code.Length == 2 && code.All(char.IsAsciiLetterUpper) ? code : null;
        }
        catch (ArgumentException) { return null; }
    }

    public async Task<Reply> BrowseAsync(DetailRequest[] batch, CancellationToken token, bool overview = false)
    {
        if (batch.Length is 0 or > BatchSize || batch.Any(r => r.AppId == 0)) throw new ArgumentException("Invalid batch.");
        var blocked = new HashSet<uint>();
        var reply = await BrowseAsync(batch, DefaultCountry, blocked, overview, token).ConfigureAwait(false);
        if (blocked.Count == 0 || region is null or DefaultCountry) return reply;

        // Some editions are listed only in their own countries. Ask once for just those IDs.
        // If that fails, keep the first results and leave the restricted games unresolved.
        var local = await BrowseAsync([.. batch.Where(r => blocked.Contains(r.AppId))], region, [], overview, token).ConfigureAwait(false);
        foreach (var (id, item) in local.Items) reply.Items.TryAdd(id, item);
        return reply;
    }

    private async Task<Reply> BrowseAsync(DetailRequest[] batch, string country, HashSet<uint> blocked, bool overview, CancellationToken token)
    {
        var payload = JsonSerializer.Serialize(new
        {
            ids = batch.Select(r => new { appid = r.AppId }),
            context = new { language = "english", country_code = country, steam_realm = 1 },
            data_request = overview ? (object)new { include_basic_info = true, include_release = true } : new { include_assets = batch.Any(r => r.NeedCover) }
        });
        var reply = await http.GetAsync(new Uri(Api + Uri.EscapeDataString(payload)), "application/json",
            1024 * 1024, null, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (reply.Issue != LookupIssue.None)
            return new([], reply.Issue == LookupIssue.Missing ? LookupIssue.InvalidResponse : reply.Issue);
        try
        {
            using var document = JsonDocument.Parse(reply.Body, Options);
            var results = document.RootElement.GetProperty("response").GetProperty("store_items");
            if (results.GetArrayLength() > BatchSize * 2) return new([], LookupIssue.InvalidResponse);
            var requests = batch.ToDictionary(r => r.AppId);
            var items = new Dictionary<uint, Item>();
            var seen = new HashSet<uint>();
            var issue = LookupIssue.None;
            foreach (var row in results.EnumerateArray())
            {
                if (row.ValueKind != JsonValueKind.Object || !row.TryGetProperty("appid", out var app) ||
                    app.ValueKind != JsonValueKind.Number || !app.TryGetUInt32(out uint id) || !requests.TryGetValue(id, out var request))
                {
                    issue = LookupIssue.InvalidResponse;
                    continue;
                }
                if (!seen.Add(id) || !Matches(row, "id", id) || !Matches(row, "item_type", 0))
                {
                    items.Remove(id);
                    blocked.Remove(id);
                    issue = LookupIssue.InvalidResponse;
                    continue;
                }
                if (!row.TryGetProperty("success", out var success) || success.ValueKind != JsonValueKind.Number ||
                    !success.TryGetInt32(out int code) || code != 1 ||
                    (row.TryGetProperty("visible", out var visible) && visible.ValueKind != JsonValueKind.True))
                {
                    // Steam's own spelling.
                    if (row.TryGetProperty("unvailable_for_country_restriction", out var restricted) &&
                        restricted.ValueKind == JsonValueKind.True) blocked.Add(id);
                    continue;
                }

                var name = request.NeedTitle ? Text(row, "name")?.Trim() : null;
                if (name != null && !CollectionSnapshot.IsValidTitle(name)) name = null;
                var portraits = new List<Uri>(2);
                if (request.NeedCover && row.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Object)
                {
                    var format = Text(assets, "asset_url_format");
                    foreach (string field in Fields)
                    {
                        if (Text(assets, field) is not { Length: > 0 } file) continue;
                        if (Portrait(id, format, file) is not Uri uri) { issue = LookupIssue.InvalidResponse; continue; }
                        if (!portraits.Contains(uri)) portraits.Add(uri);
                    }
                }
                items.Add(id, new(name, portraits, overview ? ReadOverview(row) : null));
            }
            return new(items, issue);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException)
        {
            return new([], LookupIssue.InvalidResponse);
        }
    }

    private static StoreOverview? ReadOverview(JsonElement row)
    {
        string? text = null, studios = null;
        DateOnly? date = null;
        if (row.TryGetProperty("basic_info", out var info) && info.ValueKind == JsonValueKind.Object)
        {
            if (Text(info, "short_description")?.Trim() is { } description && StoreOverview.IsText(description, 1200))
                text = description;
            if (info.TryGetProperty("developers", out var developers) && developers.ValueKind == JsonValueKind.Array &&
                developers.GetArrayLength() <= 20)
            {
                var names = developers.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Object)
                    .Select(x => Text(x, "name")?.Trim()).OfType<string>().Where(x => StoreOverview.IsText(x, 120));
                var label = string.Join(", ", names.Distinct());
                if (StoreOverview.IsText(label, 400)) studios = label;
            }
        }
        // Exclude provisional, abridged and custom dates. This is the Steam listing date in UTC.
        if (row.TryGetProperty("release", out var release) && release.ValueKind == JsonValueKind.Object &&
            release.TryGetProperty("steam_release_date", out var stamp) && stamp.ValueKind == JsonValueKind.Number &&
            stamp.TryGetUInt32(out uint seconds) && seconds > 0 && seconds <= DateTimeOffset.UtcNow.ToUnixTimeSeconds() &&
            (!release.TryGetProperty("is_coming_soon", out var soon) || soon.ValueKind == JsonValueKind.False) &&
            (!release.TryGetProperty("is_abridged_release_date", out var partial) || partial.ValueKind == JsonValueKind.False) &&
            !release.TryGetProperty("custom_release_date_message", out _))
            date = DateOnly.FromDateTime(DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime);
        return (text, studios, date) == (null, null, null) ? null :
            new StoreOverview(text, studios, date, DateOnly.FromDateTime(DateTime.UtcNow));
    }

    private static bool Matches(JsonElement row, string property, uint expected) =>
        !row.TryGetProperty(property, out var value) ||
        (value.ValueKind == JsonValueKind.Number && value.TryGetUInt32(out uint number) && number == expected);

    private static string? Text(JsonElement row, string field) =>
        row.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    internal async Task<(Cover? Cover, LookupIssue Issue)> DownloadAsync(Item item, CancellationToken token)
    {
        var issue = LookupIssue.Missing;
        foreach (var uri in item.Portraits)
        {
            var type = uri.AbsolutePath.EndsWith(".png", StringComparison.Ordinal) ? "image/png" : "image/jpeg";
            var reply = await http.GetAsync(uri, type, 8 * 1024 * 1024, null, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (reply.Issue == LookupIssue.Missing) continue;
            if (reply.Issue is not (LookupIssue.None or LookupIssue.InvalidImage)) return (null, reply.Issue);
            issue = LookupIssue.InvalidImage;
            if (reply.MediaType != type) continue;
            try
            {
                var image = decode(reply.Body);
                token.ThrowIfCancellationRequested();
                return (image, LookupIssue.None);
            }
            catch (InvalidDataException) { }
        }
        return (null, issue);
    }
}
