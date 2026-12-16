using System.Collections.Immutable;
using System.Globalization;

namespace GameTierList.Core;

public sealed record CollectionEntry(Guid GameId, ReplayGame Observation, bool? Included, string? TitleOverride)
{
    public string? SourceTitle { get; init; }
    public Cover? Cover { get; init; }
    public string DefaultTitle => SourceTitle ?? "Steam App " + Observation.AppId.ToString(CultureInfo.InvariantCulture);
    public string Title => TitleOverride ?? DefaultTitle;
}

// Entries are in collection order. The independent source ordinal never changes.
public sealed record CollectionSnapshot(int Year, int? GamesPlayed, bool IsManualCountOnly, bool CountReviewed,
    ImmutableArray<CollectionEntry> Entries)
{
    public const int TitleLimit = 200;

    public bool RequiresCountReview => IsManualCountOnly || GamesPlayed != Entries.Count(e => e.Observation.Kind == GameKind.Game);

    public static CollectionSnapshot FromPreview(ReplayPreview preview)
    {
        var annual = preview.Regular.Concat(preview.Demos).Concat(preview.Playtests).Concat(preview.Unknown)
            .OrderBy(row => row.SourceOrdinal);
        return new(preview.Year, preview.GamesPlayed, preview.IsManualCountOnly, false,
            [.. annual.Select(row => new CollectionEntry(Guid.NewGuid(), row, row.Kind switch
            {
                GameKind.Game => true,
                GameKind.Unclassified => null,
                _ => false
            }, null) { SourceTitle = preview.Titles.GetValueOrDefault(row.AppId) })]);
    }

    public static bool IsValidTitle(string title) => !string.IsNullOrWhiteSpace(title) && title.Length <= TitleLimit &&
        !HasIncompleteCharacter(title) && !title.Any(char.IsControl) && !title.Contains("://", StringComparison.Ordinal) &&
        !title.Contains("s.team/", StringComparison.OrdinalIgnoreCase) &&
        !title.Contains("steampowered.com/", StringComparison.OrdinalIgnoreCase);

    public static bool HasIncompleteCharacter(string title)
    {
        for (int i = 0; i < title.Length; i++)
        {
            if (!char.IsSurrogate(title[i])) continue;
            if (!char.IsSurrogatePair(title, i)) return true;
            i++;
        }
        return false;
    }

    public void ValidateForSave()
    {
        if (Year is < 1 or > 9999 || GamesPlayed < 0 || (IsManualCountOnly && GamesPlayed == null) ||
            Entries.IsDefaultOrEmpty || (RequiresCountReview && !CountReviewed) ||
            !Entries.Any(e => e.Included == true) || Entries.Count(e => e.Cover != null) > Cover.MaxPerCollection)
            throw new InvalidDataException("Incomplete collection.");

        var ids = new HashSet<Guid>();
        var apps = new HashSet<uint>();
        var ordinals = new HashSet<int>();
        foreach (var entry in Entries)
        {
            var row = entry.Observation;
            if (entry.Included == null || entry.GameId == Guid.Empty || !ids.Add(entry.GameId) ||
                row.AppId == 0 || !apps.Add(row.AppId) || row.SourceOrdinal < 0 ||
                row.SourceOrdinal >= Entries.Length || !ordinals.Add(row.SourceOrdinal) ||
                row.TotalPlaytimePercentageX100 is < 0 or > 10000 || row.TotalSessions < 0 ||
                (entry.SourceTitle != null && !IsValidTitle(entry.SourceTitle)) ||
                (entry.TitleOverride != null && !IsValidTitle(entry.TitleOverride)))
                throw new InvalidDataException("Invalid collection entry.");
        }
    }
}
