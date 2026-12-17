using System.Globalization;

namespace GameTierList.Core;

/// <summary>Local keys are stable across boards and archives. Exact Steam matches use a reserved namespace.</summary>
public readonly record struct GameId
{
    public Guid LocalId { get; }
    public uint? SteamId { get; }

    public GameId(long appId)
    {
        if (appId is <= 0 or > uint.MaxValue) throw new ArgumentOutOfRangeException(nameof(appId));
        SteamId = (uint)appId;
        LocalId = new Guid((int)appId, 0x5354, 0x5541, 0x4d, 0, 0, 0, 0, 0, 0, 1);
    }

    private GameId(Guid localId)
    {
        if (localId == Guid.Empty || localId.Version != 4) throw new ArgumentException("Invalid local game key.", nameof(localId));
        LocalId = localId;
    }

    public static GameId NewLocal() => new(Guid.NewGuid());
    public static GameId Restore(Guid key, long? steamId)
    {
        if (steamId is null) return new(key);
        var game = new GameId(steamId.Value);
        return key == game.LocalId ? game : throw new InvalidDataException("Game key and Steam ID disagree.");
    }

    public string Key => LocalId.ToString("D");
    public override string ToString() => SteamId?.ToString(CultureInfo.InvariantCulture) ?? Key;
}

public enum LibraryStore { None, Steam, GOG, Epic }

public sealed record AcquisitionContext(int? Year, bool IsCombined = false, LibraryStore Library = LibraryStore.None)
{
    public bool IsReplay => Year != null;
    public bool IsManual => Year == null && !IsCombined && Library == LibraryStore.None;
}

public enum GameStatus { Unset, Backlog, Playing, Completed, Dropped }
