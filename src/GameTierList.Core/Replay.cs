using System.Collections.Immutable;

namespace GameTierList.Core;

public abstract record ReplayResult;

public sealed record ReplayFailure(ReplayError Error, int? SourceOrdinal = null) : ReplayResult
{
    public (int Headline, int Entered, int Regular)? ConflictingCounts { get; init; }
}

public enum ReplayError
{
    MalformedJson,
    InvalidRoot,
    InvalidYear,
    MissingSummary,
    InvalidSummary,
    InvalidRow,
    InvalidAppId,
    DuplicateAppId,
    InvalidFlag,
    InvalidPlaytime,
    InvalidSessions,
    InvalidGamesPlayed,
    PageTooLarge,
    AccessRequired,
    UnsupportedPage,
    AmbiguousPage,
    CountConflict,
    YearMismatch,
    InvalidLink,
    RedirectRejected,
    RateLimited,
    NetworkFailure,
    ImportTimedOut
}

public sealed record ReplayGame(
    int SourceOrdinal,
    uint AppId,
    bool? Demo,
    bool? Playtest,
    int? TotalPlaytimePercentageX100,
    int? TotalSessions,
    bool? PlayedController = null,
    bool? PlayedVr = null,
    bool? PlayedDeck = null)
{
    public GameKind Kind => (Demo, Playtest) switch
    {
        (false, false) => GameKind.Game,
        (true, false) => GameKind.Demo,
        (not null, true) => GameKind.Playtest,
        _ => GameKind.Unclassified
    };
}

public enum GameKind { Game, Demo, Playtest, Unclassified }

public enum CountComparison
{
    Unavailable,
    Match,
    Mismatch
}

public sealed record ReplayPreview : ReplayResult
{
    public ReplayPreview(int year, IEnumerable<ReplayGame> rows, int? gamesPlayed)
    {
        Year = year;
        GamesPlayed = gamesPlayed;

        var regular = ImmutableArray.CreateBuilder<ReplayGame>();
        var demos = ImmutableArray.CreateBuilder<ReplayGame>();
        var playtests = ImmutableArray.CreateBuilder<ReplayGame>();
        var unknown = ImmutableArray.CreateBuilder<ReplayGame>();
        foreach (var row in rows)
        {
            var group = row.Kind switch
            {
                GameKind.Game => regular,
                GameKind.Demo => demos,
                GameKind.Playtest => playtests,
                _ => unknown
            };
            group.Add(row);
        }

        Regular = regular.ToImmutable();
        Demos = demos.ToImmutable();
        Playtests = playtests.ToImmutable();
        Unknown = unknown.ToImmutable();
    }

    public int Year { get; }
    public int? GamesPlayed { get; }
    public ImmutableDictionary<uint, string> Titles { get; init; } = ImmutableDictionary<uint, string>.Empty;
    public ImmutableDictionary<uint, string> PortraitNames { get; init; } = ImmutableDictionary<uint, string>.Empty;
    public bool IsManualCountOnly { get; init; }
    public ImmutableArray<ReplayGame> Regular { get; }
    public ImmutableArray<ReplayGame> Demos { get; }
    public ImmutableArray<ReplayGame> Playtests { get; }
    public ImmutableArray<ReplayGame> Unknown { get; }

    public bool IsEmpty => Regular.IsEmpty && Demos.IsEmpty && Playtests.IsEmpty && Unknown.IsEmpty;

    public CountComparison Comparison => GamesPlayed switch
    {
        null => CountComparison.Unavailable,
        _ when GamesPlayed == Regular.Length => CountComparison.Match,
        _ => CountComparison.Mismatch
    };

    public bool CanAcceptAutomatically => !IsEmpty && Unknown.IsEmpty && !IsManualCountOnly && Comparison == CountComparison.Match;
}
