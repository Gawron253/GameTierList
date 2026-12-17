// Tier colors, defaults and placement rules adapted from AnimeTierlist.Core/Boards.cs
// at 4c7bf58, Copyright (c) 2026 Gawron253. See Desktop/AnimeTierlist.LICENSE.txt.
using System.Collections.Immutable;

namespace GameTierList.Core;

/// <summary>Foreground ink chosen for legibility on a tier header background.</summary>
public enum TierInk
{
    Black,
    White,
}

/// <summary>An sRGB tier color. Color supplements a tier's name and position; it never identifies a tier alone.</summary>
public readonly record struct TierColor(byte Red, byte Green, byte Blue)
{
    /// <summary>Formats the color as uppercase six-digit sRGB hex.</summary>
    public string ToHex() => $"#{Red:X2}{Green:X2}{Blue:X2}";

    /// <summary>Computes the WCAG 2.x relative luminance in [0, 1].</summary>
    public double RelativeLuminance()
    {
        static double Channel(byte value)
        {
            var srgb = value / 255.0;
            return srgb <= 0.04045 ? srgb / 12.92 : Math.Pow((srgb + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Channel(Red)) + (0.7152 * Channel(Green)) + (0.0722 * Channel(Blue));
    }

    /// <summary>Computes the WCAG 2.x contrast ratio against another sRGB color.</summary>
    public double ContrastRatio(TierColor other)
    {
        var l1 = RelativeLuminance();
        var l2 = other.RelativeLuminance();
        var lighter = Math.Max(l1, l2);
        var darker = Math.Min(l1, l2);
        return (lighter + 0.05) / (darker + 0.05);
    }

    /// <summary>Selects black or white ink, whichever achieves the higher WCAG contrast ratio.</summary>
    public TierInk PreferredInk()
    {
        var luminance = RelativeLuminance();
        var againstBlack = (luminance + 0.05) / 0.05;
        var againstWhite = 1.05 / (luminance + 0.05);
        return againstBlack >= againstWhite ? TierInk.Black : TierInk.White;
    }
}

public sealed record BoardCard(Guid GameId, string Title, Cover? Cover);
public sealed record BoardTier(Guid Id, string Name, TierColor Color, ImmutableArray<Guid> Games);

// Cards retain seed order. Unranked is always its unplaced subsequence, so
// returning a game or removing a tier cannot duplicate or lose a placement.
public sealed record RankingBoard(Guid Id, Guid CollectionId, string Name,
    ImmutableArray<BoardCard> Cards, ImmutableArray<BoardTier> Tiers)
{
    public static ImmutableArray<BoardTier> DefaultTiers() =>
    [
        new BoardTier(Guid.NewGuid(), "S", new TierColor(0xFF, 0x7F, 0x7F), []),
        new BoardTier(Guid.NewGuid(), "A", new TierColor(0xFF, 0xBF, 0x7F), []),
        new BoardTier(Guid.NewGuid(), "B", new TierColor(0xFF, 0xDF, 0x7F), []),
        new BoardTier(Guid.NewGuid(), "C", new TierColor(0xFF, 0xFF, 0x7F), []),
        new BoardTier(Guid.NewGuid(), "D", new TierColor(0xBF, 0xFF, 0x7F), []),
    ];

    public static RankingBoard Create(Guid collectionId, string name, CollectionSnapshot source)
    {
        source.ValidateForSave();
        var result = new RankingBoard(Guid.NewGuid(), collectionId, name.Trim(),
            [.. source.Entries.Where(e => e.Included == true).Select(e => new BoardCard(e.GameId, e.Title, e.Cover))],
            DefaultTiers());
        result.Validate();
        return result;
    }

    public ImmutableArray<Guid> Unranked
    {
        get
        {
            var placed = Tiers.SelectMany(t => t.Games).ToHashSet();
            return [.. Cards.Select(c => c.GameId).Where(id => !placed.Contains(id))];
        }
    }

    public void Validate()
    {
        if (Id == Guid.Empty || CollectionId == Guid.Empty || !ValidName(Name) ||
            Cards.IsDefaultOrEmpty || Tiers.IsDefaultOrEmpty) throw new InvalidDataException();
        var available = new HashSet<Guid>();
        var tierIds = new HashSet<Guid>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Unranked" };
        foreach (var card in Cards)
            if (card == null || card.GameId == Guid.Empty || !available.Add(card.GameId) ||
                !CollectionSnapshot.IsValidTitle(card.Title)) throw new InvalidDataException();
        foreach (var tier in Tiers)
            if (tier == null || tier.Id == Guid.Empty || !tierIds.Add(tier.Id) || !ValidName(tier.Name) ||
                !names.Add(tier.Name) || tier.Games.IsDefault || tier.Games.Any(id => !available.Remove(id)))
                throw new InvalidDataException();
    }

    private static bool ValidName(string name) =>
        name is { Length: > 0 and <= 80 } && name == name.Trim() && CollectionSnapshot.IsValidTitle(name);

    private string TierName(string name, Guid? id = null)
    {
        name = name.Trim();
        if (!ValidName(name) || name.Equals("Unranked", StringComparison.OrdinalIgnoreCase) ||
            Tiers.Any(t => t.Id != id && t.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("Choose a unique tier name.");
        return name;
    }

    private BoardTier Tier(Guid id) => Tiers.FirstOrDefault(t => t.Id == id) ?? throw new ArgumentException("Unknown tier.");

    public RankingBoard AddTier(string name, TierColor color) =>
        this with { Tiers = Tiers.Add(new(Guid.NewGuid(), TierName(name), color, [])) };

    public RankingBoard EditTier(Guid id, string name, TierColor color)
    {
        var tier = Tier(id);
        var changed = tier with { Name = TierName(name, id), Color = color };
        return changed == tier ? this : this with { Tiers = Tiers.Replace(tier, changed) };
    }

    public RankingBoard MoveTier(Guid id, int direction)
    {
        var tier = Tier(id);
        int target = Tiers.IndexOf(tier) + direction;
        return direction is -1 or 1 && target >= 0 && target < Tiers.Length
            ? this with { Tiers = Tiers.Remove(tier).Insert(target, tier) } : this;
    }

    public RankingBoard RemoveTier(Guid id) => Tiers.Length == 1
        ? throw new InvalidOperationException("Keep at least one tier.") : this with { Tiers = Tiers.Remove(Tier(id)) };

    // Gap is measured BEFORE removal. The caret, keyboard and buttons all
    // use this convention. A null destination returns to seed order.
    public RankingBoard Place(Guid game, Guid? destination, int gap)
    {
        if (!Cards.Any(c => c.GameId == game)) throw new ArgumentException("Unknown game.");
        var target = destination is Guid id ? Tier(id) : null;
        if (gap < 0 || gap > (target?.Games.Length ?? 0)) throw new ArgumentOutOfRangeException(nameof(gap));
        var origin = Tiers.FirstOrDefault(t => t.Games.Contains(game));
        var next = Tiers;
        if (origin != null)
        {
            int from = origin.Games.IndexOf(game);
            if (origin == target && from < gap) gap--;
            if (origin == target && from == gap) return this;
            var removed = origin with { Games = origin.Games.RemoveAt(from) };
            next = next.Replace(origin, removed);
            if (target == origin) target = removed;
        }
        if (target != null) next = next.Replace(target, target with { Games = target.Games.Insert(gap, game) });
        return next == Tiers ? this : this with { Tiers = next };
    }
}
