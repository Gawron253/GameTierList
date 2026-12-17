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
public sealed record YearRecord(Guid SourceId, string SourceName, int Year, ReplayGame Play, bool Included, bool Unlisted)
{
    public string Label => $"{Year} · {SourceName}" + (Unlisted ? " · last seen" : "") + (!Included ? " · excluded" : "");
    public string Detail => $"{Play.Kind}   ·   {Play.TotalSessions?.ToString(System.Globalization.CultureInfo.CurrentCulture) ?? "—"} sessions   ·   " +
        (Play.TotalPlaytimePercentageX100 is int n ? $"{n / 100m:0.##}%" : "—") + " playtime";
    public string Devices => SourceOccurrence.DeviceSummary(Play);
}

public sealed record SourceOccurrence(GameId Item, int Ordinal, ReplayGame? Annual, string? EmbeddedTitle, bool Included,
    ImmutableArray<YearRecord> Years = default, string? Product = null)
{
    public SourceOccurrence(ReplayGame facts, string? embeddedTitle, bool included)
        : this(new GameId(facts.AppId), facts.SourceOrdinal, facts, embeddedTitle, included) { }

    public GameKind? Kind => Annual?.Kind;
    public SourceTitles Titles => new(EmbeddedTitle ?? $"Steam App {Item}");
    private static string Flag(bool? value) => value switch { true => "Yes", false => "No", _ => "—" };
    public string Sessions => Annual?.TotalSessions?.ToString(System.Globalization.CultureInfo.CurrentCulture) ?? "—";
    public string Share => Annual?.TotalPlaytimePercentageX100 is int n ? $"{n / 100m:0.##}%" : "—";
    public string Description => Annual == null ? "No annual play data" : $"{Annual?.Kind}   ·   {Sessions} sessions   ·   {Share} playtime";
    public static string DeviceSummary(ReplayGame play) =>
        $"Controller   {Flag(play.PlayedController)}     VR   {Flag(play.PlayedVr)}     Deck   {Flag(play.PlayedDeck)}";
    public string Devices => Annual == null ? "" : DeviceSummary(Annual);
    public IReadOnlyList<YearRecord> YearRows => Years.IsDefault ? [] : Years;
    public string YearsPlayed => Years.IsDefaultOrEmpty ? "" : string.Join(", ", Years.Select(x => x.Year).Distinct().Order());
}

// Validate the full Replay before projecting the user's choices. Occurrence indexes
// are dense inside a snapshot. Annual.SourceOrdinal is the position on Steam.
public sealed class SourceSnapshot
{
    private readonly Dictionary<GameId, OccurrenceRef> _first;
    public SourceSnapshot(SnapshotId id, AcquisitionContext context, ImmutableArray<SourceOccurrence> rows,
        int? gamesPlayed, bool manual, bool reviewed, int? fullRegularCount = null)
    {
        if (id.Value == Guid.Empty || rows.IsDefault ||
            rows.Where((row, i) => row.Ordinal != i || row.Item.LocalId == Guid.Empty ||
                (row.EmbeddedTitle != null && !CollectionSnapshot.IsValidTitle(row.EmbeddedTitle))).Any())
            throw new ArgumentException("Invalid source rows.");
        if (context.Library is LibraryStore.GOG or LibraryStore.Epic)
        {
            if (context.IsReplay || context.IsCombined || rows.IsEmpty ||
                rows.Any(row => row.EmbeddedTitle == null || !ProductKey.Valid(context.Library, row.Product)) ||
                rows.DistinctBy(row => row.Product).Count() != rows.Length)
                throw new ArgumentException("Invalid product list.");
        }
        else if (rows.Any(row => row.Product != null) || (context.Library != LibraryStore.None &&
            (context.Library != LibraryStore.Steam || context.IsReplay || context.IsCombined ||
             rows.IsEmpty || rows.Any(row => row.Item.SteamId == null))))
            throw new ArgumentException("Invalid library source.");
        if (context.IsCombined)
        {
            if (context.IsReplay || rows.IsEmpty || rows.Any(row => row.Years.IsDefaultOrEmpty ||
                row.Years.Any(y => y is null) || row.Years.DistinctBy(y => y.SourceId).Count() != row.Years.Length ||
                row.Years.Any(y => y.SourceId == Guid.Empty || !CollectionSnapshot.IsValidTitle(y.SourceName)
                    || y.Year is < 1900 or > 2200 || y.Play == null || y.Play.AppId != row.Item.SteamId
                    || y.Play.SourceOrdinal < 0 || y.Play.TotalSessions < 0 ||
                    y.Play.TotalPlaytimePercentageX100 is < 0 or > 10000)))
                throw new ArgumentException("Invalid combined play history.");
            var groups = rows.SelectMany(r => r.Years).GroupBy(y => y.SourceId).ToArray();
            if (groups.Length < 2 || groups.Any(g => g.Select(y => (y.SourceName, y.Year)).Distinct().Count() != 1))
                throw new ArgumentException("Inconsistent source collections.");
        }
        else if (rows.Any(r => !r.Years.IsDefaultOrEmpty))
            throw new ArgumentException("Year groups require a combined collection.");
        if (context.Year is int year)
        {
            if (year is < 1900 or > 2200 || rows.IsEmpty || gamesPlayed < 0 ||
                rows.Any(r => r.Annual is not { } play || play.AppId != r.Item.SteamId ||
                    play.SourceOrdinal < 0 || play.TotalSessions < 0 ||
                    play.TotalPlaytimePercentageX100 is < 0 or > 10000))
                throw new ArgumentException("Invalid annual data.");
            int regular = rows.Count(r => r.Kind == GameKind.Game);
            if (fullRegularCount < regular || rows.Where((row, i) => fullRegularCount == null
                ? row.Annual!.SourceOrdinal != i
                : i > 0 && row.Annual!.SourceOrdinal <= rows[i - 1].Annual!.SourceOrdinal).Any())
                throw new ArgumentException("Invalid annual selection.");
            if ((gamesPlayed != (fullRegularCount ?? regular) || manual) && !reviewed)
                throw new ArgumentException("Review the annual total first.");
        }
        else if (fullRegularCount != null || gamesPlayed != null || manual || reviewed || rows.Any(r => r.Annual != null ||
            (r.Item.SteamId == null && r.EmbeddedTitle == null)))
            throw new ArgumentException("Invalid manual source.");
        Id = id;
        Context = context;
        GamesPlayed = gamesPlayed;
        Manual = manual;
        Reviewed = reviewed;
        FullRegularCount = fullRegularCount;
        Rows = rows;
        Sequence = [.. rows.Select(r => new SequencedItem(r.Item, new OccurrenceRef(id, r.Ordinal)))];
        _first = Sequence.ToDictionary(r => r.Item, r => r.FirstOccurrence);
    }

    public SnapshotId Id { get; }
    public AcquisitionContext Context { get; }
    public int? GamesPlayed { get; }
    public bool Manual { get; }
    public bool Reviewed { get; }
    public int? FullRegularCount { get; }

    public SourceSnapshot KeepSelectedGames(IReadOnlySet<GameId>? existing = null)
    {
        if (!Context.IsReplay) throw new InvalidOperationException("Only a Replay can be trimmed at review.");
        var kept = Rows.Where(r => r.Included || existing?.Contains(r.Item) == true)
            .Select((r, i) => r with { Ordinal = i }).ToImmutableArray();
        if (kept.Length == Rows.Length) return this;
        if (kept.IsEmpty) throw new InvalidOperationException("Select at least one game.");
        return new SourceSnapshot(Id, Context, kept, GamesPlayed, Manual, Reviewed,
            FullRegularCount ?? Rows.Count(r => r.Kind == GameKind.Game));
    }
    public ImmutableArray<SourceOccurrence> Rows { get; }
    public ImmutableArray<SequencedItem> Sequence { get; }
    public int OccurrenceCount => Rows.Length;
    public SourceOccurrence Occurrence(OccurrenceRef reference) =>
        reference.Snapshot == Id && reference.Ordinal >= 0 && reference.Ordinal < Rows.Length
            ? Rows[reference.Ordinal] : throw new ArgumentException("Invalid snapshot reference.");
    public bool TryGetFirstOccurrence(GameId item, out OccurrenceRef occurrence) => _first.TryGetValue(item, out occurrence);
    public bool Contains(GameId item) => _first.ContainsKey(item);
}
