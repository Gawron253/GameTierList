using System.Collections.Immutable;
using System.Text.Json;
using GameTierList.Core;

namespace GameTierList.Infrastructure;

internal static class ReplayStoreItems
{
    // Match only StoreItem applications in successful cache records. An
    // ambiguous field is discarded independently of the other field.
    internal static ReplayPreview Join(ReplayPreview preview, JsonElement queries, CancellationToken token)
    {
        var annual = preview.Regular.Concat(preview.Demos).Concat(preview.Playtests).Concat(preview.Unknown)
            .Select(g => g.AppId).ToHashSet();
        Dictionary<uint, string?> titles = [], portraits = [];
        foreach (var query in queries.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            var key = Field(query, "queryKey");
            var state = Field(query, "state");
            if (key.ValueKind != JsonValueKind.Array || key.GetArrayLength() < 1 ||
                Text(key[0]) is not ("StoreItem" or "StoreBrowse" or "StoreItems") ||
                Text(Field(state, "status")) != "success") continue;

            var data = Field(state, "data");
            var items = data.ValueKind == JsonValueKind.Array ? data : Field(data, "store_items");
            if (items.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in items.EnumerateArray()) Consider(item);
            }
            else Consider(data);
        }
        return preview with { Titles = Resolved(titles), PortraitNames = Resolved(portraits) };

        void Consider(JsonElement item)
        {
            token.ThrowIfCancellationRequested();
            if (Number(item, "item_type") != 0 || Number(item, "appid") is not uint app ||
                Number(item, "id") != app || !annual.Contains(app) ||
                (item.TryGetProperty("success", out _) && Number(item, "success") != 1)) return;

            var name = Text(Field(item, "name"))?.Trim();
            if (name != null && CollectionSnapshot.IsValidTitle(name)) Merge(titles, app, name);
            var asset = Text(Field(Field(item, "assets"), "library_capsule"));
            if (asset != null && IsPortraitName(asset)) Merge(portraits, app, asset);
        }
    }

    // Never use a path or URL supplied by a page.
    internal static bool IsPortraitName(string name) =>
        name == "library_600x900.jpg" || (name.Length >= 40 && name[40..] is ".jpg" or "/library_600x900.jpg"
            && IsHash(name[..40]));

    internal static bool IsHash(string name) => name.Length == 40 && name.All(char.IsAsciiHexDigit);

    private static JsonElement Field(JsonElement value, string key) =>
        value.ValueKind == JsonValueKind.Object && value.TryGetProperty(key, out var item) ? item : default;

    private static string? Text(JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.String) return null;
        try { return item.GetString(); }
        catch (InvalidOperationException) { return null; } // Broken escape in optional text
    }

    private static uint? Number(JsonElement item, string key) =>
        Field(item, key) is { ValueKind: JsonValueKind.Number } value && value.TryGetUInt32(out uint id) ? id : null;

    private static void Merge(Dictionary<uint, string?> values, uint app, string value)
    {
        if (!values.TryAdd(app, value) && values[app] != value) values[app] = null;
    }

    private static ImmutableDictionary<uint, string> Resolved(Dictionary<uint, string?> values) =>
        values.Where(kv => kv.Value != null).ToImmutableDictionary(kv => kv.Key, kv => kv.Value!);
}
