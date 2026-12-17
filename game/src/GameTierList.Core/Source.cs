using System.Collections.Immutable;

namespace GameTierList.Core;

public readonly record struct SnapshotId(Guid Value)
{
    public static SnapshotId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString("D");
}

public sealed record SourceTitles(string Displayed);
public readonly record struct OccurrenceRef(SnapshotId Snapshot, int Ordinal);
public readonly record struct SequencedItem(SteamAppId Item, OccurrenceRef FirstOccurrence);
public sealed record SourceOccurrence(ReplayGame Facts, string? EmbeddedTitle, bool Included)
{
    public SteamAppId Item => new(Facts.AppId);
    public int Ordinal => Facts.SourceOrdinal;
    public SourceTitles Titles => new(EmbeddedTitle ?? $"Steam App {Item}");
    private static string Flag(bool? value) => value switch { true => "Yes", false => "No", _ => "—" };
    public string Sessions => Facts.TotalSessions?.ToString(System.Globalization.CultureInfo.CurrentCulture) ?? "—";
    public string Share => Facts.TotalPlaytimePercentageX100 is int n ? $"{n / 100m:0.##}%" : "—";
    public string Description => $"{Facts.Kind}   ·   {Sessions} sessions   ·   {Share} playtime";
    public string Devices => $"Controller   {Flag(Facts.PlayedController)}     VR   {Flag(Facts.PlayedVr)}     Deck   {Flag(Facts.PlayedDeck)}";
}

// One complete, reviewed year. An AppID can occur once per year and on
// many snapshots. Only typed Replay observations enter a project.
public sealed class SourceSnapshot
{
    private readonly Dictionary<SteamAppId, OccurrenceRef> _first;
    public SourceSnapshot(SnapshotId id, AcquisitionContext context, ImmutableArray<SourceOccurrence> rows,
        int? gamesPlayed, bool manual, bool reviewed)
    {
        if (id.Value == Guid.Empty || rows.IsDefaultOrEmpty || rows.Any(r => r?.Facts == null) ||
            rows.Where((row, i) => row.Ordinal != i).Any()) throw new ArgumentException("Invalid annual sequence.");
        var preview = new ReplayPreview(context.Year, rows.Select(x => x.Facts), gamesPlayed) { IsManualCountOnly = manual };
        if ((preview.Comparison != CountComparison.Match || manual) && !reviewed)
            throw new ArgumentException("Review the annual total first.");
        if (gamesPlayed < 0 || context.Year is < 1900 or > 2200 ||
            rows.Any(r => r.Facts.TotalSessions < 0 || r.Facts.TotalPlaytimePercentageX100 is < 0 or > 10000 ||
                r.EmbeddedTitle != null && !CollectionSnapshot.IsValidTitle(r.EmbeddedTitle))) throw new ArgumentException("Invalid annual data.");
        Id = id;
        Context = context;
        GamesPlayed = gamesPlayed;
        Manual = manual;
        Reviewed = reviewed;
        Rows = rows;
        Sequence = [.. rows.Select(r => new SequencedItem(r.Item, new OccurrenceRef(id, r.Ordinal)))];
        _first = Sequence.ToDictionary(r => r.Item, r => r.FirstOccurrence);
    }

    public SnapshotId Id { get; }
    public AcquisitionContext Context { get; }
    public int? GamesPlayed { get; }
    public bool Manual { get; }
    public bool Reviewed { get; }
    public ImmutableArray<SourceOccurrence> Rows { get; }
    public ImmutableArray<SequencedItem> Sequence { get; }
    public int OccurrenceCount => Rows.Length;
    public SourceOccurrence Occurrence(OccurrenceRef reference) =>
        reference.Snapshot == Id && reference.Ordinal >= 0 && reference.Ordinal < Rows.Length
            ? Rows[reference.Ordinal] : throw new ArgumentException("Invalid snapshot reference.");
    public bool TryGetFirstOccurrence(SteamAppId item, out OccurrenceRef occurrence) => _first.TryGetValue(item, out occurrence);
    public bool Contains(SteamAppId item) => _first.ContainsKey(item);
}
