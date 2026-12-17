namespace GameTierList.Core;

// These facts belong to the collection entry, never to an annual observation or a pinned board copy.
public sealed record GameInfo(StoreOverview? Store, TechnicalNotes? Notes)
{
    internal bool ValidFor(GameId item) =>
        (Store != null || Notes != null) && (Store == null || item.SteamId != null && Store.Valid) &&
        (Notes == null || Notes.Valid);
}

public sealed record StoreOverview(string? Description, string? Developers, DateOnly? SteamRelease, DateOnly Retrieved)
{
    internal bool Valid => Retrieved != default && (Description != null || Developers != null || SteamRelease != null) &&
        (Description == null || IsText(Description, 1200)) && (Developers == null || IsText(Developers, 400));

    public static bool IsText(string value, int limit) => value.Length <= limit &&
        !string.IsNullOrWhiteSpace(value) && !value.Any(char.IsControl) &&
        !value.Contains("://", StringComparison.Ordinal) && !value.Contains("s.team/", StringComparison.OrdinalIgnoreCase) &&
        !value.EnumerateRunes().Any(r => r.Value == 0xfffd);
}

public enum Support { Unknown, Yes, No, Partial }

public sealed record TechnicalNotes(string? Genres, string? Engine, Support Hdr, Support Ultrawide, DateOnly Edited)
{
    internal bool Valid => Edited != default && Enum.IsDefined(Hdr) && Enum.IsDefined(Ultrawide) &&
        (Genres == null || StoreOverview.IsText(Genres, 120)) &&
        (Engine == null || StoreOverview.IsText(Engine, 120));
}
