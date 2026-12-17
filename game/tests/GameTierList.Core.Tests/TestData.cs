using System.Collections.Immutable;
using GameTierList.Core;

namespace GameTierList.Core.Tests;

/// <summary>Small hand-written source data. Letters are readable aliases for Steam AppIDs.</summary>
internal static class TestData
{
    public static readonly SteamAppId A = new(1);
    public static readonly SteamAppId B = new(2);
    public static readonly SteamAppId C = new(3);
    public static readonly SteamAppId D = new(4);
    public static readonly SteamAppId X = new(24);

    private static readonly DateTimeOffset Retrieved = new(2026, 11, 17, 22, 0, 0, TimeSpan.Zero);

    public static string Name(SteamAppId id) => id.Value switch
    {
        1 => "A",
        2 => "B",
        3 => "C",
        4 => "D",
        24 => "X",
        _ => id.ToString(),
    };

    public static SourceSnapshot AnnualSnapshot(params SteamAppId[] ids) =>
        new(SnapshotId.New(), new(2025), [.. ids.Select((id,i) => new SourceOccurrence(
            new ReplayGame(i,id.Value,false,false,null,null), $"Title {Name(id)}", true))], ids.Length, false, false);

    public static IEnumerable<string> Names(IEnumerable<SteamAppId> ids) => ids.Select(Name);

    public static IEnumerable<string> Names(IEnumerable<BoardEntryKey> keys) =>
        keys.Select(k => k.IsDuplicate ? $"{Name(k.Item)}#{k.CopyNumber}" : Name(k.Item));

    public static IEnumerable<string> Names(CollectionState c) => Names(c.Entries.Select(e => e.Item));

    public static AssetHash Hash(char c) => new(new string(c, 64));

    public static CoverProvenance Cover(OccurrenceRef occurrence, char hash) =>
        new(occurrence, Hash(hash));
}
