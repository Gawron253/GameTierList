using GameTierList.Core;
using GameTierList.Infrastructure.Data;
using Microsoft.Data.Sqlite;
using Xunit;

namespace GameTierList.Infrastructure.Tests;

// Game equivalents of AnimeTierlist's BoardTests at 4c7bf58.
public sealed class BoardTests : IAsyncLifetime
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("gt-boards-");
    private readonly List<ProjectSession> sessions = [];
    private Projects Library => new(root.FullName);
    private string Database => Path.Combine(root.FullName, "projects", "Boards", "project.sqlite");

    private ProjectSession Start(bool reopen = false)
    {
        var session = reopen ? Library.Open("Boards") : Library.Create("Boards");
        sessions.Add(session);
        return session;
    }

    private static CollectionSnapshot Sample()
    {
        var rows = Enumerable.Range(0, 5).Select(i =>
            new CollectionEntry(Guid.NewGuid(), new ReplayGame(i, (uint)(100 + i), false, false, 100, i), i != 1,
                i == 3 ? null : "Twins") { Cover = i == 4 ? new Cover(new byte[Cover.ByteCount], 321) : null }).Reverse();
        return new(2026, 5, false, false, [.. rows]);
    }

    [Fact]
    public void OnePlacementPerGameAndInsertionUsesTheOriginalGap()
    {
        var data = Sample();
        var board = RankingBoard.Create(Guid.NewGuid(), "Favorites", data);
        var ids = data.Entries.Where(e => e.Included == true).Select(e => e.GameId).ToArray();
        Assert.Equal(ids, board.Unranked);
        Assert.Equal(["S", "A", "B", "C", "D"], board.Tiers.Select(t => t.Name));
        var s = board.Tiers[0].Id;
        var a = board.Tiers[1].Id;
        foreach (var id in ids) board = board.Place(id, s, board.Tiers[0].Games.Length);
        Assert.Empty(board.Unranked);
        Assert.Same(board, board.Place(ids[1], s, 2));
        board = board.Place(ids[0], s, 3);
        Assert.Equal([ids[1], ids[2], ids[0], ids[3]], board.Tiers[0].Games);
        board = board.Place(ids[3], s, 0).Place(ids[0], a, 0).Place(ids[1], null, 0);
        Assert.Equal([ids[3], ids[2]], board.Tiers[0].Games);
        Assert.Equal([ids[0]], board.Tiers[1].Games);
        Assert.Equal([ids[1]], board.Unranked);
        board = board.RemoveTier(s);
        Assert.Equal([ids[1], ids[2], ids[3]], board.Unranked);
    }

    [Fact]
    public void InvalidGamesTiersAndConflictingPlacementsAreRejected()
    {
        var data = Sample();
        var board = RankingBoard.Create(Guid.NewGuid(), "My board", data);
        var s = board.Tiers[0];
        Guid key = board.Cards[0].GameId;
        Assert.Throws<ArgumentException>(() => board.Place(data.Entries[3].GameId, s.Id, 0));
        Assert.Throws<ArgumentException>(() => board.Place(key, Guid.NewGuid(), 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => board.Place(key, s.Id, 1));
        Assert.Throws<ArgumentException>(() => board.AddTier(" ", s.Color));
        Assert.Throws<ArgumentException>(() => board.EditTier(s.Id, "unranked", s.Color));
        Assert.Throws<ArgumentException>(() => board.AddTier(" a ", s.Color));
        Assert.Throws<InvalidDataException>(() => (board with { Tiers = [s with { Games = [key, key] }] }).Validate());
        Assert.Throws<InvalidDataException>(() => (board with { Tiers = [s, s] }).Validate());
        Assert.Throws<InvalidDataException>(() => (board with { Tiers = [s with { Games = [Guid.NewGuid()] }] }).Validate());
        Assert.Throws<InvalidDataException>(() => (board with { Cards = [board.Cards[0], board.Cards[0]] }).Validate());
        Assert.Throws<InvalidDataException>(() => (board with { Tiers = [] }).Validate());
    }

    [Fact]
    public async Task IndependentBoardsPinOrderTitlesAndCoversThroughEditsAndOfflineRestart()
    {
        var session = Start();
        var data = Sample();
        var source = session.Add("Winter", data);
        var other = session.Add("Summer", data);
        var one = session.CreateBoard(source, "Story");
        var two = session.CreateBoard(source, "Music");
        var three = session.CreateBoard(other, "Other");
        Assert.Throws<ArgumentException>(() => session.CreateBoard(other, " story "));
        Assert.Throws<InvalidOperationException>(() => session.Delete(source));
        var first = session.Current.Board(one);
        var next = session.Current.Board(two);
        var game = data.Entries[0].GameId;
        var color = new TierColor(3, 92, 181);
        first = first.Place(game, first.Tiers[0].Id, 0);
        session.EditBoard(first);
        first = first.AddTier("New", color);
        var added = first.Tiers[^1].Id;
        first = first.EditTier(added, "Excellent", color).MoveTier(added, -1).Place(first.Cards[1].GameId, added, 0);
        session.EditBoard(first);
        session.EditBoard(next.Place(game, next.Tiers[3].Id, 0));
        session.RenameBoard(one, "World");
        session.MoveBoard(two, -1);
        session.DeleteBoard(three);
        session.Delete(other);
        session.Edit(source, data with
        {
            Entries = [.. data.Entries.Reverse().Select(e => e with { Included = e.GameId != game, TitleOverride = "Edited", Cover = null })]
        });
        session.UndoBoard(one);
        Assert.True(session.CanRedoBoard(one));
        Assert.Equal(5, session.Current.Board(one).Tiers.Length);
        Assert.Equal([game], session.Current.Board(two).Tiers[3].Games);
        session.RedoBoard(one);
        Assert.True(await session.TryCloseAsync());

        session = Start(true);
        Assert.Equal([two, one], session.Current.Boards.Select(b => b.Id));
        Assert.False(session.CanUndoBoard(one));
        var restored = session.Current.Board(one);
        Assert.Equal("World", restored.Name);
        Assert.Equal("Music", session.Current.Board(two).Name);
        Assert.Equal("Twins", restored.Cards[0].Title);
        Assert.Equal("Steam App 103", restored.Cards[1].Title);
        Assert.Equal<BoardCard>(first.Cards, restored.Cards);
        Assert.Equal(321, restored.Cards[0].Cover!.SteamGridId);
        Assert.Same(restored.Cards[0].Cover, session.Current.Board(two).Cards[0].Cover);
        Assert.Equal([game], session.Current.Board(two).Tiers[3].Games);
        Assert.Equal([game], restored.Tiers[0].Games);
        Assert.Equal((added, "Excellent", color), (restored.Tiers[4].Id, restored.Tiers[4].Name, restored.Tiers[4].Color));
        Assert.Equal(first.Unranked, restored.Unranked);
        Assert.False(session.Current.Get(source).Snapshot.Entries[^1].Included);
        session.EditBoard(restored.RemoveTier(added));
        session.UndoBoard(one);
        Assert.Equal([first.Cards[1].GameId], session.Current.Board(one).Tiers[4].Games);
        session.EditBoard(restored.RemoveTier(first.Tiers[0].Id));
        Assert.False(session.CanRedoBoard(one));
        session.DeleteBoard(one);
        session.DeleteBoard(two);
        session.Delete(source);
        Assert.True(await session.TryCloseAsync());
        Assert.Empty(Start(true).Current.Boards);
        Assert.Equal(0L, Scalar("SELECT count(*) FROM board_art"));
    }

    private object? Scalar(string sql)
    {
        using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Database, Pooling = false }.ToString());
        db.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = sql;
        return cmd.ExecuteScalar();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FirstBoardUpgradeRollsBackAndCanBeRetriedOrDiscarded(bool retry)
    {
        var session = Start();
        var source = session.Add("Season", Sample());
        Assert.True(await session.TryCloseAsync());
        Assert.Equal(1L, Scalar("PRAGMA user_version"));
        session = Start(true);
        session.BeforeCommit = _ => throw new IOException();
        var board = session.CreateBoard(source, "Draft");
        await session.FlushAsync();
        Assert.False(await session.TryCloseAsync());
        Assert.Equal(1L, Scalar("PRAGMA user_version"));
        Assert.Equal(0L, Scalar("SELECT count(*) FROM sqlite_schema WHERE name='boards'"));
        Assert.Throws<InvalidOperationException>(() => session.DeleteBoard(board));
        session.BeforeCommit = null;
        if (retry) await session.RetryAsync();
        else session.Discard();
        Assert.True(await session.TryCloseAsync());
        Assert.Equal(retry ? 2L : 1L, Scalar("PRAGMA user_version"));
        Assert.Equal(retry ? 1 : 0, Start(true).Current.Boards.Length);
    }

    [Theory]
    [InlineData("UPDATE boards SET tiers=cast('[]' AS blob)")]
    [InlineData("UPDATE board_art SET rgb=zeroblob(4)")]
    [InlineData("UPDATE board_cards SET game='00000000000000000000000000000000' WHERE position=0")]
    [InlineData("UPDATE board_cards SET position=100 WHERE position=0")]
    public async Task InvalidStoredBoardFailsClosedAndFreesLock(string damage)
    {
        var session = Start();
        session.CreateBoard(session.Add("Winter", Sample()), "Rank");
        Assert.True(await session.TryCloseAsync());
        Scalar(damage);
        Assert.Throws<InvalidDataException>(() => Library.Open("Boards"));
        Assert.Throws<InvalidDataException>(() => Library.Open("Boards"));
    }

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;
    public async ValueTask DisposeAsync()
    {
        foreach (var session in sessions)
            if (!await session.TryCloseAsync()) { session.Discard(); await session.TryCloseAsync(); }
        root.Delete(true);
    }
}
