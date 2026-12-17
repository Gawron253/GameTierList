using System.Text.Json;
using GameTierList.Core;

namespace GameTierList.Infrastructure.Storage;

// V4 readers expect dense ordinals and a reviewed subset when the saved row
// count differs from the headline. Extend the first retained row's JSON with
// the original count decision and positions. No skipped game IDs are needed.
internal sealed record ReplayStorage(int RegularCount, bool CountReviewed, int[] Positions)
{
    public static byte[]? Write(SourceSnapshot snapshot, SourceOccurrence row)
    {
        if (row.Annual is not { } play) return null;
        if (snapshot.FullRegularCount is not int count) return JsonSerializer.SerializeToUtf8Bytes(play);
        var stored = play with { SourceOrdinal = row.Ordinal };
        if (row.Ordinal != 0) return JsonSerializer.SerializeToUtf8Bytes(stored);

        var selection = new ReplayStorage(count, snapshot.Reviewed, [.. snapshot.Rows.Select(r => r.Annual!.SourceOrdinal)]);
        var json = JsonSerializer.SerializeToNode(stored)!.AsObject();
        json["ReplaySelection"] = JsonSerializer.SerializeToNode(selection);
        return JsonSerializer.SerializeToUtf8Bytes(json);
    }

    public static ReplayStorage? Read(byte[] data)
    {
        using var document = JsonDocument.Parse(data);
        return document.RootElement.TryGetProperty("ReplaySelection", out var value)
            ? value.Deserialize<ReplayStorage>() ?? throw new InvalidDataException("Missing selection.")
            : null;
    }

    public void Restore(List<SourceOccurrence> rows)
    {
        if (Positions == null || rows.Count != Positions.Length) throw new InvalidDataException("Invalid selection size.");
        for (int i = 0; i < rows.Count; i++)
        {
            if (rows[i].Annual is not { } play || play.SourceOrdinal != i)
                throw new InvalidDataException("Invalid selection order.");
            rows[i] = rows[i] with { Annual = play with { SourceOrdinal = Positions[i] } };
        }
    }
}
