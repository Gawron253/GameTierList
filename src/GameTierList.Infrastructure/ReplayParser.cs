using System.Text.Json;
using GameTierList.Core;

namespace GameTierList.Infrastructure;

public static class ReplayParser
{
    public static ReplayResult Parse(string annualJson, int? gamesPlayed = null)
    {
        JsonDocument document;
        try
        {
            // Reject ambiguous keys before property lookup can silently select the last value.
            document = JsonDocument.Parse(annualJson, new JsonDocumentOptions { AllowDuplicateProperties = false });
        }
        // Invalid UTF-16 can fail during transcoding or while unescaping property names.
        catch (Exception ex) when (ex is JsonException or InvalidOperationException
            or ArgumentException { InnerException: System.Text.EncoderFallbackException })
        {
            return new ReplayFailure(ReplayError.MalformedJson);
        }

        using (document)
            return ParseAnnualObject(document.RootElement, document.RootElement, gamesPlayed);
    }

    internal static ReplayResult ParseAnnualObject(JsonElement root, JsonElement playtimeStats, int? gamesPlayed,
        int? expectedYear = null, CancellationToken cancellationToken = default)
    {
        if (gamesPlayed < 0)
            return new ReplayFailure(ReplayError.InvalidGamesPlayed);
        if (root.ValueKind != JsonValueKind.Object)
            return new ReplayFailure(ReplayError.InvalidRoot);

        if (!root.TryGetProperty("year", out var yearField) || yearField.ValueKind != JsonValueKind.Number ||
            !yearField.TryGetInt32(out int year) || year is < 1 or > 9999)
            return new ReplayFailure(ReplayError.InvalidYear);

        if (expectedYear.HasValue && year != expectedYear)
            return new ReplayFailure(ReplayError.YearMismatch);

        if (!playtimeStats.TryGetProperty("game_summary", out var summary))
            return new ReplayFailure(ReplayError.MissingSummary);
        if (summary.ValueKind != JsonValueKind.Array)
            return new ReplayFailure(ReplayError.InvalidSummary);

        var rows = new List<ReplayGame>(summary.GetArrayLength());
        var seen = new HashSet<uint>();
        foreach (var row in summary.EnumerateArray())
        {
            cancellationToken.ThrowIfCancellationRequested();
            int ordinal = rows.Count;
            if (row.ValueKind != JsonValueKind.Object)
                return new ReplayFailure(ReplayError.InvalidRow, ordinal);

            if (!row.TryGetProperty("appid", out var id) || id.ValueKind != JsonValueKind.Number ||
                !id.TryGetUInt32(out uint appId) || appId == 0)
                return new ReplayFailure(ReplayError.InvalidAppId, ordinal);
            if (!seen.Add(appId))
                return new ReplayFailure(ReplayError.DuplicateAppId, ordinal);

            if (!TryReadFlag(row, "demo", out var demo) || !TryReadFlag(row, "playtest", out var playtest) ||
                !TryReadFlag(row, "played_controller", out var controller) ||
                !TryReadFlag(row, "played_vr", out var vr) || !TryReadFlag(row, "played_deck", out var deck))
                return new ReplayFailure(ReplayError.InvalidFlag, ordinal);
            if (!TryReadStat(row, "total_playtime_percentagex100", 10000, out var playtime))
                return new ReplayFailure(ReplayError.InvalidPlaytime, ordinal);
            if (!TryReadStat(row, "total_sessions", int.MaxValue, out var sessions))
                return new ReplayFailure(ReplayError.InvalidSessions, ordinal);

            rows.Add(new ReplayGame(ordinal, appId, demo, playtest, playtime, sessions, controller, vr, deck));
        }

        return new ReplayPreview(year, rows, gamesPlayed);
    }

    private static bool TryReadFlag(JsonElement row, string name, out bool? flag)
    {
        flag = null;
        if (!row.TryGetProperty(name, out var field) || field.ValueKind == JsonValueKind.Null)
            return true;
        if (field.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            return false;

        flag = field.GetBoolean();
        return true;
    }

    private static bool TryReadStat(JsonElement row, string name, int maximum, out int? stat)
    {
        stat = null;
        if (!row.TryGetProperty(name, out var field) || field.ValueKind == JsonValueKind.Null)
            return true;
        if (field.ValueKind != JsonValueKind.Number || !field.TryGetInt32(out int value) || value < 0 || value > maximum)
            return false;

        stat = value;
        return true;
    }
}
