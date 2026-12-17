using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using GameTierList.Application.Storage;
using GameTierList.Core;
using Microsoft.Data.Sqlite;

namespace GameTierList.Infrastructure.Storage;

/// <summary>Applies a <see cref="ProjectChange"/> inside a caller-owned transaction with parameterized SQL.</summary>
internal static class ProjectWriter
{
    private const int RenumberOffset = 1_000_000_000;

    public static void Apply(SqliteConnection connection, SqliteTransaction transaction, ProjectChange change)
    {
        foreach (var snapshot in change.AddSnapshots)
        {
            InsertSnapshot(connection, transaction, snapshot);
        }

        foreach (var asset in change.AddAssets)
        {
            InsertAsset(connection, transaction, asset);
        }

        foreach (var board in change.DeleteBoards)
        {
            Exec(connection, transaction, "DELETE FROM boards WHERE id = $id", ("$id", Text(board.Value)));
        }

        foreach (var collection in change.DeleteCollections)
        {
            Exec(connection, transaction, "DELETE FROM collections WHERE id = $id", ("$id", Text(collection.Value)));
        }

        foreach (var collection in change.PutCollections)
        {
            PutCollection(connection, transaction, collection);
        }

        foreach (var board in change.PutBoards)
        {
            PutBoard(connection, transaction, board);
        }


        if (change.CollectionOrder is { } collectionOrder)
        {
            ApplyOrder(connection, transaction, "collections", collectionOrder.Select(id => id.ToString()).ToList());
        }
        else if (!change.DeleteCollections.IsEmpty)
        {
            CompactOrder(connection, transaction, "collections");
        }

        if (change.BoardOrder is { } boardOrder)
        {
            ApplyOrder(connection, transaction, "boards", boardOrder.Select(id => id.ToString()).ToList());
        }
        else if (!change.DeleteBoards.IsEmpty)
        {
            CompactOrder(connection, transaction, "boards");
        }
    }

    internal static string Text(Guid id) => id.ToString("D");

    private static void InsertSnapshot(SqliteConnection c, SqliteTransaction t, SourceSnapshot snapshot)
    {
        var id = snapshot.Id.ToString();
        // Earlier v4 readers compare the headline to the retained list. The original
        // full-year count decision is preserved by ReplayStorage for selective imports.
        bool trimmedRegulars = snapshot.FullRegularCount is int total && total > snapshot.Rows.Count(r => r.Kind == GameKind.Game);
        Exec(c, t, "INSERT INTO snapshots VALUES ($id,$year,$played,$manual,$reviewed,$combined,$library)",
            ("$id", id), ("$year", snapshot.Context.Year), ("$played", snapshot.GamesPlayed),
            ("$manual", snapshot.Manual), ("$reviewed", snapshot.Reviewed || trimmedRegulars), ("$combined", snapshot.Context.IsCombined),
            ("$library", (int)snapshot.Context.Library));
        foreach (var row in snapshot.Rows)
        {
            Exec(c, t, "INSERT INTO items VALUES ($key,$steam) ON CONFLICT(game_id) DO NOTHING", ("$key", row.Item.Key), ("$steam", row.Item.SteamId));
            Exec(c, t, "INSERT INTO occurrences VALUES ($id,$pos,$app,$facts,$title,$included,$years,$product)",
                ("$id", id), ("$pos", row.Ordinal), ("$app", row.Item.Key),
                ("$facts", ReplayStorage.Write(snapshot, row)), ("$title", row.EmbeddedTitle), ("$included", row.Included),
                ("$years", row.Years.IsDefaultOrEmpty ? null : JsonSerializer.SerializeToUtf8Bytes(row.Years)), ("$product", row.Product));
        }
    }

    private static void InsertAsset(SqliteConnection c, SqliteTransaction t, AssetRecord asset)
    {
        using var existing = c.CreateCommand();
        existing.Transaction = t;
        existing.CommandText = "SELECT format, width, height, byte_length FROM assets WHERE hash = $hash";
        existing.Parameters.AddWithValue("$hash", asset.Hash.Value);
        using (var reader = existing.ExecuteReader())
        {
            if (reader.Read())
            {
                var same = reader.GetString(0) == AssetRecord.Extension(asset.Format) && reader.GetInt32(1) == asset.Width && reader.GetInt32(2) == asset.Height && reader.GetInt64(3) == asset.ByteLength;
                if (!same)
                {
                    throw new ProjectStoreException($"Asset {asset.Hash} already exists with different recorded properties.");
                }

                return;
            }
        }

        Exec(c, t, "INSERT INTO assets (hash, format, width, height, byte_length, relative_path) VALUES ($hash, $format, $w, $h, $len, $path)",
            ("$hash", asset.Hash.Value), ("$format", AssetRecord.Extension(asset.Format)), ("$w", asset.Width), ("$h", asset.Height), ("$len", asset.ByteLength), ("$path", asset.RelativePath));
    }

    private static void PutCollection(SqliteConnection c, SqliteTransaction t, CollectionState collection)
    {
        var id = collection.Id.ToString();
        var nextOrdinal = NextOrdinal(c, t, "collections");
        Exec(c, t, """
            INSERT INTO collections (id, name, year, applied_snapshot_id, ordinal)
            VALUES ($id, $name, $year, $snapshot, $ordinal)
            ON CONFLICT(id) DO UPDATE SET name=excluded.name, applied_snapshot_id=excluded.applied_snapshot_id
            WHERE year IS excluded.year
            """, ("$id", id), ("$name", collection.Name), ("$year", collection.Context.Year),
            ("$snapshot", collection.AppliedSnapshot.ToString()), ("$ordinal", nextOrdinal));

        Exec(c, t, "DELETE FROM collection_entries WHERE collection_id = $id", ("$id", id));
        for (var ordinal = 0; ordinal < collection.Entries.Length; ordinal++)
        {
            var e = collection.Entries[ordinal];
            var cover = e.Cover;
            Exec(c, t, """
                INSERT INTO collection_entries VALUES
                ($id,$app,$ord,$inc,$missing,$title,$snap,$pos,$hash,$cs,$co,$grid,$lookup,$status,$replay,$perfect,$steam,$oh,$os,$oo,$og,$ot,$info)
                """, ("$id", id), ("$app", e.Item.Key), ("$ord", ordinal), ("$inc", e.Included),
                ("$missing", e.SourceMissing), ("$title", e.TitleOverride), ("$snap", e.AcceptedOccurrence.Snapshot.ToString()),
                ("$pos", e.AcceptedOccurrence.Ordinal), ("$hash", cover?.Asset.Value),
                ("$cs", cover?.Occurrence.Snapshot.ToString()), ("$co", cover?.Occurrence.Ordinal),
                ("$grid", cover?.GridId), ("$lookup", e.LookupTitle),
                ("$status", (int)e.Status), ("$replay", e.Replaying), ("$perfect", e.Perfect),
                ("$steam", cover?.Steam ?? false), ("$oh", e.Original?.Asset.Value),
                ("$os", e.Original?.Occurrence.Snapshot.ToString()), ("$oo", e.Original?.Occurrence.Ordinal),
                ("$og", e.Original?.GridId), ("$ot", e.Original?.Steam ?? false),
                ("$info", e.Info == null ? null : JsonSerializer.SerializeToUtf8Bytes(e.Info)));
        }
    }

    private static void PutBoard(SqliteConnection c, SqliteTransaction t, BoardState board)
    {
        var id = board.Id.ToString();
        var nextOrdinal = NextOrdinal(c, t, "boards");
        Exec(c, t, """
            INSERT INTO boards (id, collection_id, name, ordinal) VALUES ($id, $collection, $name, $ordinal)
            ON CONFLICT (id) DO UPDATE SET name = excluded.name WHERE collection_id = excluded.collection_id
            """,
            ("$id", id), ("$collection", board.Collection.ToString()), ("$name", board.Name), ("$ordinal", nextOrdinal));

        Exec(c, t, "DELETE FROM board_entries WHERE board_id = $id", ("$id", id));
        Exec(c, t, "DELETE FROM tiers WHERE board_id = $id", ("$id", id));
        for (var ordinal = 0; ordinal < board.Tiers.Length; ordinal++)
        {
            var tier = board.Tiers[ordinal];
            Exec(c, t, "INSERT INTO tiers (board_id, id, ordinal, name, color) VALUES ($b, $id, $ordinal, $name, $color)",
                ("$b", id), ("$id", tier.Id.ToString()), ("$ordinal", ordinal), ("$name", tier.Name), ("$color", tier.Color.ToHex()));
        }

        for (var seed = 0; seed < board.Entries.Length; seed++)
        {
            var entry = board.Entries[seed];
            var tier = board.TierOf(entry.Key);
            int? position = tier is { } placed ? board.Placements[placed].IndexOf(entry.Key) : null;
            Exec(c, t, """
                INSERT INTO board_entries (board_id, game_id, copy_number, seed, pinned_title, pinned_asset_hash, tier_id, tier_position)
                VALUES ($b, $item, $copy, $seed, $title, $hash, $tier, $position)
                """,
                ("$b", id), ("$item", entry.Item.Key), ("$copy", entry.CopyNumber), ("$seed", seed), ("$title", entry.PinnedTitle), ("$hash", entry.PinnedCover?.Value),
                ("$tier", tier?.ToString()), ("$position", position));
        }

        using var check = c.CreateCommand();
        check.Transaction = t;
        check.CommandText = "SELECT collection_id FROM boards WHERE id = $id";
        check.Parameters.AddWithValue("$id", id);
        if (check.ExecuteScalar() as string != board.Collection.ToString())
        {
            throw new ProjectStoreException("A board's source collection cannot change.");
        }
    }

    private static int NextOrdinal(SqliteConnection c, SqliteTransaction t, string table)
    {
        using var command = c.CreateCommand();
        command.Transaction = t;
        command.CommandText = $"SELECT COALESCE(MAX(ordinal) + 1, 0) FROM {table}";
        return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    /// <summary>Renumbers all rows in <paramref name="table"/> to 0..N-1 matching <paramref name="orderedIds"/> without violating UNIQUE(ordinal).</summary>
    private static void ApplyOrder(SqliteConnection c, SqliteTransaction t, string table, List<string> orderedIds)
    {
        using var countCommand = c.CreateCommand();
        countCommand.Transaction = t;
        countCommand.CommandText = $"SELECT count(*) FROM {table}";
        var existingCount = Convert.ToInt32(countCommand.ExecuteScalar(), CultureInfo.InvariantCulture);
        if (existingCount != orderedIds.Count)
        {
            throw new ProjectStoreException($"Cannot reorder {table}: expected {existingCount} rows but received {orderedIds.Count}.");
        }

        if (orderedIds.Count == 0)
        {
            return;
        }

        Exec(c, t, $"UPDATE {table} SET ordinal = ordinal + {RenumberOffset}");
        for (var i = 0; i < orderedIds.Count; i++)
        {
            Exec(c, t, $"UPDATE {table} SET ordinal = $ordinal WHERE id = $id", ("$ordinal", i), ("$id", orderedIds[i]));
        }
    }

    /// <summary>Compacts ordinals to 0..N-1 in existing relative order after low-level row deletions.</summary>
    private static void CompactOrder(SqliteConnection c, SqliteTransaction t, string table)
    {
        var ids = new List<string>();
        using (var command = c.CreateCommand())
        {
            command.Transaction = t;
            command.CommandText = $"SELECT id FROM {table} ORDER BY ordinal";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                ids.Add(reader.GetString(0));
            }
        }

        ApplyOrder(c, t, table, ids);
    }

    private static void Exec(SqliteConnection c, SqliteTransaction t, string sql, params (string Name, object? Value)[] parameters) =>
        SqliteProjectStore.Execute(c, t, sql, parameters);
}
