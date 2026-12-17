using System.Collections.Immutable;

namespace GameTierList.Core;

public readonly record struct SnapshotId(Guid Value)
{
    public static SnapshotId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString("D");
}

public sealed record SourceTitles(string Displayed);
public readonly record struct OccurrenceRef(SnapshotId Snapshot, int Ordinal);
public readonly record struct SequencedItem(GameId Item, OccurrenceRef FirstOccurrence);
public sealed record SourceOccurrence(GameId Item, int Ordinal, ReplayGame? Annual, string? EmbeddedTitle, bool Included)
{
    public SourceOccurrence(ReplayGame facts, string? embeddedTitle, bool included)
        : this(new GameId(facts.AppId), facts.SourceOrdinal, facts, embeddedTitle, included) { }

    public GameKind? Kind => Annual?.Kind;
    public SourceTitles Titles => new(EmbeddedTitle ?? $"Steam App {Item}");
    private static string Flag(bool? value) => value switch { true => "Yes", false => "No", _ => "—" };
    public string Sessions => Annual?.TotalSessions?.ToString(System.Globalization.CultureInfo.CurrentCulture) ?? "—";
    public string Share => Annual?.TotalPlaytimePercentageX100 is int n ? $"{n / 100m:0.##}%" : "—";
    public string Description => Annual == null ? "No annual play data" : $"{Annual?.Kind}   ·   {Sessions} sessions   ·   {Share} playtime";
    public string Devices => Annual == null ? "" : $"Controller   {Flag(Annual?.PlayedController)}     VR   {Flag(Annual?.PlayedVr)}     Deck   {Flag(Annual?.PlayedDeck)}";
}

// One complete, reviewed year. An AppID can occur once per year and on
// many snapshots. Only typed Replay observations enter a project.
public sealed class SourceSnapshot
{
    private readonly Dictionary<GameId, OccurrenceRef> _first;
    public SourceSnapshot(SnapshotId id, AcquisitionContext context, ImmutableArray<SourceOccurrence> rows,
        int? gamesPlayed, bool manual, bool reviewed)
    {
        if (id.Value == Guid.Empty || rows.IsDefault ||
            rows.Where((row, i) => row.Ordinal != i || row.Item.LocalId == Guid.Empty ||
                (row.EmbeddedTitle != null && !CollectionSnapshot.IsValidTitle(row.EmbeddedTitle))).Any())
            throw new ArgumentException("Invalid source rows.");
        if (context.Year is int year)
        {
            if (year is < 1900 or > 2200 || rows.IsEmpty || gamesPlayed < 0 ||
                rows.Any(r => r.Annual is not { } play || play.AppId != r.Item.SteamId ||
                    play.SourceOrdinal != r.Ordinal || play.TotalSessions < 0 ||
                    play.TotalPlaytimePercentageX100 is < 0 or > 10000))
                throw new ArgumentException("Invalid annual data.");
            var preview = new ReplayPreview(year, rows.Select(x => x.Annual!), gamesPlayed) { IsManualCountOnly = manual };
            if ((preview.Comparison != CountComparison.Match || manual) && !reviewed)
                throw new ArgumentException("Review the annual total first.");
        }
        else if (gamesPlayed != null || manual || reviewed || rows.Any(r => r.Annual != null ||
            (r.Item.SteamId == null && r.EmbeddedTitle == null)))
            throw new ArgumentException("Invalid manual source.");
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
    public bool TryGetFirstOccurrence(GameId item, out OccurrenceRef occurrence) => _first.TryGetValue(item, out occurrence);
    public bool Contains(GameId item) => _first.ContainsKey(item);
}
