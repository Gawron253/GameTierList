using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using GameTierList.Application.Storage;
using GameTierList.Core;
using Microsoft.Data.Sqlite;

namespace GameTierList.Infrastructure.Storage;

/// <summary>Reads a project database into domain objects. Domain constructors re-validate every invariant.</summary>
internal static class ProjectReader
{
    public static ProjectData Read(SqliteConnection connection)
    {
        var games = new Dictionary<string, GameId>();
        foreach (var r in Rows(connection, "SELECT game_id,app_id FROM items"))
            games.Add(r.GetString(0), GameId.Restore(Guid.Parse(r.GetString(0)), r.IsDBNull(1) ? null : r.GetInt64(1)));
        var snapshots = ReadSnapshots(connection, games);
        var assets = ReadAssets(connection);
        var collections = ReadCollections(connection, games);
        var boards = ReadBoards(connection, games);
        return new ProjectData(snapshots, collections, boards, assets);
    }

    private static ImmutableDictionary<SnapshotId, SourceSnapshot> ReadSnapshots(SqliteConnection c, Dictionary<string, GameId> games)
    {
        var snapshots = ImmutableDictionary.CreateBuilder<SnapshotId, SourceSnapshot>();
        var byId = new Dictionary<string, List<SourceOccurrence>>();
        var selections = new Dictionary<string, ReplayStorage>();
        foreach (var r in Rows(c, "SELECT snapshot_id,ordinal,game_id,facts,title,included,annual_records,product FROM occurrences ORDER BY snapshot_id,ordinal"))
        {
            var id = r.GetString(0);
            if (!byId.TryGetValue(id, out var rows)) byId[id] = rows = [];
            var data = r.IsDBNull(3) ? null : (byte[])r.GetValue(3);
            var facts = data == null ? null : JsonSerializer.Deserialize<ReplayGame>(data);
            if (rows.Count == 0 && data != null && ReplayStorage.Read(data) is { } selection)
                selections.Add(id, selection);
            rows.Add(new SourceOccurrence(games[r.GetString(2)], r.GetInt32(1), facts, NullableString(r, 4), r.GetBoolean(5),
                r.IsDBNull(6) ? default : ReadYears((byte[])r.GetValue(6)), NullableString(r, 7)));
        }

        foreach (var r in Rows(c, "SELECT id,year,played,manual,reviewed,combined,library FROM snapshots"))
        {
            var id = new SnapshotId(Guid.Parse(r.GetString(0)));
            var rows = byId.GetValueOrDefault(r.GetString(0)) ?? [];
            var selection = selections.GetValueOrDefault(r.GetString(0));
            selection?.Restore(rows);
            snapshots.Add(id, new SourceSnapshot(id, new AcquisitionContext(r.IsDBNull(1) ? null : r.GetInt32(1), r.GetBoolean(5), (LibraryStore)r.GetInt32(6)),
                [.. rows], r.IsDBNull(2) ? null : r.GetInt32(2), r.GetBoolean(3), selection?.CountReviewed ?? r.GetBoolean(4), selection?.RegularCount));
        }

        return snapshots.ToImmutable();
    }

    // Reject empty records row by row. They decode to far more memory than they occupy in the file.
    private static ImmutableArray<YearRecord> ReadYears(byte[] data)
    {
        var years = JsonSerializer.Deserialize<ImmutableArray<YearRecord>>(data);
        if (!years.IsDefault && years.Any(y => y?.Play is null || y.SourceName is null))
        {
            throw new InvalidDataException("Invalid annual record.");
        }

        return years;
    }

    private static ImmutableDictionary<AssetHash, AssetRecord> ReadAssets(SqliteConnection c)
    {
        var result = ImmutableDictionary.CreateBuilder<AssetHash, AssetRecord>();
        foreach (var r in Rows(c, "SELECT hash, format, width, height, byte_length FROM assets"))
        {
            var format = r.GetString(1) switch
            {
                "jpg" => AssetFormat.Jpeg,
                "png" => AssetFormat.Png,
                "webp" => AssetFormat.WebP,
                var other => throw new ProjectStoreException($"Unknown asset format '{other}'."),
            };
            var hash = new AssetHash(r.GetString(0));
            result.Add(hash, new AssetRecord(hash, format, r.GetInt32(2), r.GetInt32(3), r.GetInt64(4)));
        }

        return result.ToImmutable();
    }

    private static ImmutableArray<CollectionState> ReadCollections(SqliteConnection c, Dictionary<string, GameId> games)
    {
        var entries = new Dictionary<string, ImmutableArray<CollectionEntry>.Builder>();
        foreach (var r in Rows(c, """
            SELECT collection_id, game_id, included, source_missing, title_override,
                   accepted_snapshot_id, accepted_ordinal, cover_asset_hash, cover_snapshot_id, cover_ordinal, grid_id, lookup_title, status, replaying, perfect,
                   steam_cover, original_hash, original_snapshot, original_ordinal, original_grid, original_steam, info
            FROM collection_entries ORDER BY collection_id, ordinal
            """))
        {
            var accepted = new OccurrenceRef(new SnapshotId(Guid.Parse(r.GetString(5))), r.GetInt32(6));
            CoverProvenance? cover = r.IsDBNull(7) ? null : new CoverProvenance(
                new OccurrenceRef(new SnapshotId(Guid.Parse(r.GetString(8))), r.GetInt32(9)),
                new AssetHash(r.GetString(7)), r.IsDBNull(10) ? null : r.GetInt64(10), r.GetBoolean(15));
            CoverProvenance? original = r.IsDBNull(16) ? null : new CoverProvenance(
                new OccurrenceRef(new SnapshotId(Guid.Parse(r.GetString(17))), r.GetInt32(18)),
                new AssetHash(r.GetString(16)), r.IsDBNull(19) ? null : r.GetInt64(19), r.GetBoolean(20));
            var entry = new CollectionEntry(games[r.GetString(1)], r.GetBoolean(2), accepted,
                r.GetBoolean(3), cover, NullableString(r, 4), NullableString(r, 11),
                (GameStatus)r.GetInt32(12), r.GetBoolean(13), r.GetBoolean(14), original,
                r.IsDBNull(21) ? null : JsonSerializer.Deserialize<GameInfo>((byte[])r.GetValue(21))
                    ?? throw new InvalidDataException("Invalid game information."));
            var key = r.GetString(0);
            if (!entries.TryGetValue(key, out var builder))
            {
                entries[key] = builder = ImmutableArray.CreateBuilder<CollectionEntry>();
            }

            builder.Add(entry);
        }

        var result = ImmutableArray.CreateBuilder<CollectionState>();
        var expectedOrdinal = 0;
        foreach (var r in Rows(c, "SELECT c.id, c.name, c.year, c.applied_snapshot_id, c.ordinal, s.combined, s.library FROM collections c JOIN snapshots s ON s.id = c.applied_snapshot_id ORDER BY c.ordinal"))
        {
            var ordinal = r.GetInt32(4);
            if (ordinal != expectedOrdinal++)
            {
                throw new ProjectStoreException($"Collection ordinals must be contiguous from zero; found {ordinal}.");
            }

            var context = new AcquisitionContext(r.IsDBNull(2) ? null : r.GetInt32(2), r.GetBoolean(5), (LibraryStore)r.GetInt32(6));
            result.Add(new CollectionState(new CollectionId(Guid.Parse(r.GetString(0))), r.GetString(1), context, new SnapshotId(Guid.Parse(r.GetString(3))),
                entries.TryGetValue(r.GetString(0), out var builder) ? builder.ToImmutable() : []));
        }

        return result.ToImmutable();
    }

    private static ImmutableArray<BoardState> ReadBoards(SqliteConnection c, Dictionary<string, GameId> games)
    {
        var tiers = new Dictionary<string, ImmutableArray<Tier>.Builder>();
        foreach (var r in Rows(c, "SELECT board_id, id, name, color FROM tiers ORDER BY board_id, ordinal"))
        {
            if (!tiers.TryGetValue(r.GetString(0), out var builder))
            {
                tiers[r.GetString(0)] = builder = ImmutableArray.CreateBuilder<Tier>();
            }

            builder.Add(new Tier(new TierId(Guid.Parse(r.GetString(1))), r.GetString(2), ParseColor(r.GetString(3))));
        }

        var entries = new Dictionary<string, ImmutableArray<BoardEntry>.Builder>();
        var placements = new Dictionary<string, Dictionary<TierId, SortedList<int, BoardEntryKey>>>();
        foreach (var r in Rows(c, "SELECT board_id, game_id, copy_number, pinned_title, pinned_asset_hash, tier_id, tier_position FROM board_entries ORDER BY board_id, seed"))
        {
            var board = r.GetString(0);
            var item = games[r.GetString(1)];
            var copyNumber = r.GetInt32(2);
            var entryKey = new BoardEntryKey(item, copyNumber);
            if (!entries.TryGetValue(board, out var builder))
            {
                entries[board] = builder = ImmutableArray.CreateBuilder<BoardEntry>();
                placements[board] = [];
            }

            builder.Add(new BoardEntry(item, r.GetString(3), r.IsDBNull(4) ? null : new AssetHash(r.GetString(4)), copyNumber));
            if (!r.IsDBNull(5))
            {
                var tier = new TierId(Guid.Parse(r.GetString(5)));
                if (!placements[board].TryGetValue(tier, out var ordered))
                {
                    placements[board][tier] = ordered = [];
                }

                ordered.Add(r.GetInt32(6), entryKey);
            }
        }

        var result = ImmutableArray.CreateBuilder<BoardState>();
        var expectedOrdinal = 0;
        foreach (var r in Rows(c, "SELECT id, collection_id, name, ordinal FROM boards ORDER BY ordinal"))
        {
            var ordinal = r.GetInt32(3);
            if (ordinal != expectedOrdinal++)
            {
                throw new ProjectStoreException($"Board ordinals must be contiguous from zero; found {ordinal}.");
            }

            var id = r.GetString(0);
            var boardPlacements = placements.TryGetValue(id, out var found)
                ? found.ToImmutableDictionary(p => p.Key, p => p.Value.Values.ToImmutableArray())
                : ImmutableDictionary<TierId, ImmutableArray<BoardEntryKey>>.Empty;
            result.Add(new BoardState(new BoardId(Guid.Parse(id)), new CollectionId(Guid.Parse(r.GetString(1))), r.GetString(2),
                tiers.TryGetValue(id, out var tierList) ? tierList.ToImmutable() : [],
                entries.TryGetValue(id, out var entryList) ? entryList.ToImmutable() : [],
                boardPlacements));
        }

        return result.ToImmutable();
    }

    private static TierColor ParseColor(string hex) => new(
        byte.Parse(hex.AsSpan(1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
        byte.Parse(hex.AsSpan(3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
        byte.Parse(hex.AsSpan(5, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture));

    private static string? NullableString(SqliteDataReader r, int ordinal) => r.IsDBNull(ordinal) ? null : r.GetString(ordinal);

    private static IEnumerable<SqliteDataReader> Rows(SqliteConnection c, string sql)
    {
        using var command = c.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            yield return reader;
        }
    }
}
