using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using GameTierList.Core;

namespace GameTierList.Infrastructure;

// Experimental, user-initiated Store Browse. The service is not listed in
// Valve's public reference. See docs/REUSE.md for protocol sources and limits.
internal sealed partial class SteamStore(IProviderHttp http, Func<byte[], Cover> decode)
{
    internal const int BatchSize = 20;
    private const string Api = "https://api.steampowered.com/IStoreBrowseService/GetItems/v1/?input_json=";
    private const string Cdn = "https://shared.akamai.steamstatic.com/store_item_assets/";
    private static readonly string[] Fields = ["library_capsule_2x", "library_capsule"];
    private static readonly JsonDocumentOptions Options = new() { AllowDuplicateProperties = false, MaxDepth = 24 };
    internal sealed record Item(string? Name, List<Uri> Portraits);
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

    public async Task<Reply> BrowseAsync(DetailRequest[] batch, CancellationToken token)
    {
        if (batch.Length is 0 or > BatchSize || batch.Any(r => r.AppId == 0)) throw new ArgumentException("Invalid batch.");
        var payload = JsonSerializer.Serialize(new
        {
            ids = batch.Select(r => new { appid = r.AppId }),
            context = new { language = "english", country_code = "US", steam_realm = 1 },
            data_request = new { include_assets = batch.Any(r => r.NeedCover) }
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
                    issue = LookupIssue.InvalidResponse;
                    continue;
                }
                if (!row.TryGetProperty("success", out var success) || success.ValueKind != JsonValueKind.Number ||
                    !success.TryGetInt32(out int code) || code != 1 ||
                    (row.TryGetProperty("visible", out var visible) && visible.ValueKind != JsonValueKind.True)) continue;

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
                items.Add(id, new(name, portraits));
            }
            return new(items, issue);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException)
        {
            return new([], LookupIssue.InvalidResponse);
        }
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
