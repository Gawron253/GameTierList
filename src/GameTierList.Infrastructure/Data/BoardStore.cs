using System.Collections.Immutable;
using System.Text.Json;
using GameTierList.Core;
using Microsoft.Data.Sqlite;

namespace GameTierList.Infrastructure.Data;

internal sealed partial class ProjectDatabase
{
    // Only the first board changes the minimum reader version. This runs
    // inside its revision's transaction, including the version change.
    private const string Upgrade = """
        CREATE TABLE boards (id TEXT PRIMARY KEY, source TEXT NOT NULL REFERENCES collections(id),
            position INTEGER NOT NULL, name TEXT NOT NULL, tiers BLOB NOT NULL) STRICT;
        CREATE TABLE board_art (digest BLOB PRIMARY KEY, rgb BLOB NOT NULL) STRICT;
        CREATE TABLE board_cards (board TEXT NOT NULL REFERENCES boards(id) ON DELETE CASCADE,
            position INTEGER NOT NULL, game TEXT NOT NULL, title TEXT NOT NULL,
            digest BLOB REFERENCES board_art(digest), grid_id INTEGER, PRIMARY KEY(board, position), UNIQUE(board,game)) STRICT;
        CREATE INDEX by_art ON board_cards(digest);
        PRAGMA user_version=2;
        """;

    private delegate int ExecuteSql(string sql, params (string Name, object? Value)[] parameters);

    private static void WriteBoards(SqliteCommand command, ProjectState before, ProjectState after, ExecuteSql execute)
    {
        command.CommandText = "PRAGMA user_version";
        if (command.ExecuteScalar() is 1L) execute(Upgrade);
        var previous = before.Boards.ToDictionary(b => b.Id);
        for (int i = 0; i < after.Boards.Length; i++)
        {
            var board = after.Boards[i];
            previous.Remove(board.Id, out var old);
            if (ReferenceEquals(old, board) && ReferenceEquals(before.Boards[i], board)) continue;
            var id = board.Id.ToString("N");
            execute("""
                INSERT INTO boards VALUES($id,$source,$position,$name,$tiers)
                ON CONFLICT(id) DO UPDATE SET position=excluded.position,name=excluded.name,tiers=excluded.tiers
                """, ("$id", id), ("$source", board.CollectionId.ToString("N")), ("$position", i),
                ("$name", board.Name), ("$tiers", JsonSerializer.SerializeToUtf8Bytes(board.Tiers, Options)));
            if (old != null) continue;
            // Pinned metadata and pixels never change during ranking. Identical
            // pixels across boards share one blob, even with different credit.
            int pos = 0;
            foreach (var card in board.Cards)
            {
                var digest = card.Cover?.Checksum.ToArray();
                if (card.Cover is { } cover)
                    execute("INSERT INTO board_art VALUES($hash,$rgb) ON CONFLICT(digest) DO NOTHING",
                        ("$hash", digest), ("$rgb", cover.Pixels.ToArray()));
                execute("INSERT INTO board_cards VALUES($id,$pos,$game,$title,$hash,$grid)",
                    ("$id", id), ("$pos", pos++), ("$game", card.GameId.ToString("N")), ("$title", card.Title),
                    ("$hash", digest), ("$grid", card.Cover?.SteamGridId));
            }
        }
        foreach (var id in previous.Keys)
            execute("DELETE FROM boards WHERE id=$id", ("$id", id.ToString("N")));
        if (previous.Count > 0)
            execute("DELETE FROM board_art WHERE NOT EXISTS (SELECT 1 FROM board_cards WHERE digest=board_art.digest)");
    }

    private static ImmutableArray<RankingBoard> ReadBoards(SqliteCommand command, ProjectState state)
    {
        var result = ImmutableArray.CreateBuilder<RankingBoard>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var ids = new HashSet<Guid>();
        var sources = state.Collections.ToDictionary(c => c.Id, c => c.Snapshot.Entries.Select(e => e.GameId).ToHashSet());
        var images = new Dictionary<(string Hash, long? Grid), Cover>();
        foreach (var entry in state.Collections.SelectMany(c => c.Snapshot.Entries))
            if (entry.Cover is { } art) images.TryAdd((Convert.ToHexString(art.Checksum), art.SteamGridId), art);
        command.Parameters.Clear();
        command.CommandText = "SELECT id,source,position,name,tiers FROM boards ORDER BY position";
        using (var rows = command.ExecuteReader())
        {
            while (rows.Read())
            {
                var id = Guid.ParseExact(rows.GetString(0), "N");
                var source = Guid.ParseExact(rows.GetString(1), "N");
                var name = ProjectSession.Name(rows.GetString(3));
                if (!ids.Add(id) || !names.Add(name) || !sources.ContainsKey(source) || rows.GetInt64(2) != result.Count)
                    throw new InvalidDataException();
                var tiers = JsonSerializer.Deserialize<ImmutableArray<BoardTier>>((byte[])rows.GetValue(4), Options);
                result.Add(new(id, source, name, [], tiers));
            }
        }
        var verified = new HashSet<string>();
        for (int i = 0; i < result.Count; i++)
        {
            var board = result[i];
            var cards = ImmutableArray.CreateBuilder<BoardCard>();
            command.CommandText = "SELECT position,game,title,digest,grid_id FROM board_cards WHERE board=$id ORDER BY position";
            command.Parameters.Clear();
            command.Parameters.AddWithValue("$id", board.Id.ToString("N"));
            using var rows = command.ExecuteReader();
            int count = 0;
            while (rows.Read())
            {
                Guid game = Guid.ParseExact(rows.GetString(1), "N");
                if (!sources[board.CollectionId].Contains(game) || rows.GetInt64(0) != cards.Count) throw new InvalidDataException();
                Cover? cover = null;
                long? grid = rows.IsDBNull(4) ? null : rows.GetInt64(4);
                if (!rows.IsDBNull(3))
                {
                    if (++count > Cover.MaxPerCollection) throw new InvalidDataException();
                    var digest = (byte[])rows.GetValue(3);
                    string hash = Convert.ToHexString(digest);
                    if (!images.TryGetValue((hash, grid), out cover) || !verified.Contains(hash))
                    {
                        using var query = command.Connection!.CreateCommand();
                        query.Transaction = command.Transaction;
                        query.CommandText = "SELECT rgb FROM board_art WHERE digest=$hash";
                        query.Parameters.AddWithValue("$hash", digest);
                        if (query.ExecuteScalar() is not byte[] rgb) throw new InvalidDataException();
                        var pinned = new Cover(rgb, grid);
                        if (!pinned.Checksum.SequenceEqual(digest)) throw new InvalidDataException();
                        verified.Add(hash);
                        images[(hash, grid)] = cover ??= pinned;
                    }
                }
                else if (grid != null) throw new InvalidDataException();
                cards.Add(new(game, rows.GetString(2), cover));
            }
            result[i] = board with { Cards = cards.ToImmutable() };
            result[i].Validate();
        }
        return result.ToImmutable();
    }
}
