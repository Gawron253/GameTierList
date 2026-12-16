using GameTierList.Core;
using Microsoft.Data.Sqlite;

namespace GameTierList.Infrastructure.Data;

public sealed class CollectionStore
{
    private readonly Action<SqliteConnection, SqliteTransaction>? beforeCommit;
    private readonly Action? beforePublish;

    public CollectionStore() { }

    internal CollectionStore(Action<SqliteConnection, SqliteTransaction>? beforeCommit = null, Action? beforePublish = null)
    {
        this.beforeCommit = beforeCommit;
        this.beforePublish = beforePublish;
    }

    // The target is never opened for writing. Publish only a closed, committed
    // sibling file, using a non-replacing rename even if another writer raced us.
    public void SaveNew(string path, CollectionSnapshot collection, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        collection.ValidateForSave();
        string target = Path.GetFullPath(path);
        EnsureAvailable(target);
        string staging = Path.Combine(Path.GetDirectoryName(target)!, $"{Guid.NewGuid():N}.gtl-tmp");
        using (File.Open(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }
        bool published = false;
        try
        {
            Write(staging, collection, token);
            beforePublish?.Invoke();
            EnsureAvailable(target);
            token.ThrowIfCancellationRequested();
            File.Move(staging, target, overwrite: false);
            published = true;
        }
        finally
        {
            if (!published)
                File.Delete(staging);
        }
    }

    private static void EnsureAvailable(string path)
    {
        if (File.Exists(path) || HasCompanion(path))
            throw new IOException("Choose a new file.");
    }

    private static bool HasCompanion(string path) =>
        Exists(path + "-journal") || Exists(path + "-wal") || Exists(path + "-shm");

    // Access denied must not be interpreted as a missing companion.
    private static bool Exists(string path)
    {
        try
        {
            _ = File.GetAttributes(path);
            return true;
        }
        catch (FileNotFoundException)
        {
            return false;
        }
    }

    private static SqliteConnection Connect(string path, SqliteOpenMode mode)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = mode,
            Pooling = false,
            ForeignKeys = true,
            DefaultTimeout = 2
        }.ToString());
        try
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = mode == SqliteOpenMode.ReadOnly
                ? "PRAGMA trusted_schema=OFF; PRAGMA query_only=ON;"
                : "PRAGMA journal_mode=DELETE; PRAGMA synchronous=FULL;";
            command.ExecuteNonQuery();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    private void Write(string path, CollectionSnapshot collection, CancellationToken token)
    {
        using var db = Connect(path, SqliteOpenMode.ReadWrite);
        using var transaction = db.BeginTransaction();
        using var command = db.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = Schema.Create;
        command.ExecuteNonQuery();
        command.CommandText = """
            INSERT INTO annual VALUES ($year, $count, $manual, $rows);
            INSERT INTO reviews VALUES ($year, $reviewed);
            """;
        command.Parameters.AddWithValue("$year", collection.Year);
        command.Parameters.AddWithValue("$count", (object?)collection.GamesPlayed ?? DBNull.Value);
        command.Parameters.AddWithValue("$manual", collection.IsManualCountOnly);
        command.Parameters.AddWithValue("$rows", collection.Entries.Length);
        command.Parameters.AddWithValue("$reviewed", collection.CountReviewed);
        command.ExecuteNonQuery();

        command.CommandText = """
            INSERT INTO games VALUES ($id, $app);
            INSERT INTO observations VALUES ($year, $id, $ordinal, $demo, $test, $sessions, $share, $controller, $vr, $deck);
            INSERT INTO choices VALUES ($id, $position, $included, $title);
            """;
        command.Parameters.Clear();
        command.Parameters.AddWithValue("$year", collection.Year);
        var id = command.Parameters.Add("$id", SqliteType.Text);
        var app = command.Parameters.Add("$app", SqliteType.Integer);
        var ordinal = command.Parameters.Add("$ordinal", SqliteType.Integer);
        var demo = command.Parameters.Add("$demo", SqliteType.Integer);
        var playtest = command.Parameters.Add("$test", SqliteType.Integer);
        var sessions = command.Parameters.Add("$sessions", SqliteType.Integer);
        var share = command.Parameters.Add("$share", SqliteType.Integer);
        var controller = command.Parameters.Add("$controller", SqliteType.Integer);
        var vr = command.Parameters.Add("$vr", SqliteType.Integer);
        var deck = command.Parameters.Add("$deck", SqliteType.Integer);
        var position = command.Parameters.Add("$position", SqliteType.Integer);
        var included = command.Parameters.Add("$included", SqliteType.Integer);
        var title = command.Parameters.Add("$title", SqliteType.Text);
        command.Prepare();
        for (int i = 0; i < collection.Entries.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var entry = collection.Entries[i];
            var row = entry.Observation;
            id.Value = entry.GameId.ToString("N");
            app.Value = (long)row.AppId;
            ordinal.Value = row.SourceOrdinal;
            demo.Value = (object?)row.Demo ?? DBNull.Value;
            playtest.Value = (object?)row.Playtest ?? DBNull.Value;
            sessions.Value = (object?)row.TotalSessions ?? DBNull.Value;
            share.Value = (object?)row.TotalPlaytimePercentageX100 ?? DBNull.Value;
            controller.Value = (object?)row.PlayedController ?? DBNull.Value;
            vr.Value = (object?)row.PlayedVr ?? DBNull.Value;
            deck.Value = (object?)row.PlayedDeck ?? DBNull.Value;
            position.Value = i;
            included.Value = entry.Included;
            title.Value = (object?)entry.TitleOverride ?? DBNull.Value;
            command.ExecuteNonQuery();
        }
        if (collection.Entries.Any(e => e.SourceTitle != null || e.Cover != null))
            WriteDetails(command, collection, token);
        beforeCommit?.Invoke(db, transaction);
        token.ThrowIfCancellationRequested();
        transaction.Commit();
    }

    private static void WriteDetails(SqliteCommand command, CollectionSnapshot collection, CancellationToken token)
    {
        command.Parameters.Clear();
        command.CommandText = Schema.AddDetails;
        command.ExecuteNonQuery();
        bool credited = collection.Entries.Any(e => e.Cover?.SteamGridId != null);
        if (credited)
        {
            command.CommandText = Schema.AddCredits;
            command.ExecuteNonQuery();
        }
        command.CommandText = credited
            ? "INSERT INTO details VALUES ($id, $title, $rgb, $checksum, $grid)"
            : "INSERT INTO details VALUES ($id, $title, $rgb, $checksum)";
        var id = command.Parameters.Add("$id", SqliteType.Text);
        var title = command.Parameters.Add("$title", SqliteType.Text);
        var rgb = command.Parameters.Add("$rgb", SqliteType.Blob);
        var checksum = command.Parameters.Add("$checksum", SqliteType.Blob);
        var grid = credited ? command.Parameters.Add("$grid", SqliteType.Integer) : null;
        command.Prepare();
        foreach (var entry in collection.Entries)
        {
            token.ThrowIfCancellationRequested();
            if (entry.SourceTitle == null && entry.Cover == null) continue;
            id.Value = entry.GameId.ToString("N");
            title.Value = (object?)entry.SourceTitle ?? DBNull.Value;
            rgb.Value = entry.Cover is { } cover ? cover.Pixels.ToArray() : DBNull.Value;
            if (grid != null) grid.Value = (object?)entry.Cover?.SteamGridId ?? DBNull.Value;
            checksum.Value = entry.Cover is { } image ? image.Checksum.ToArray() : DBNull.Value;
            command.ExecuteNonQuery();
        }
    }

    private static bool HasRollbackHeader(FileStream file)
    {
        // SQLite's write and read format bytes must both be 1 (rollback journal).
        Span<byte> header = stackalloc byte[20];
        return file.ReadAtLeast(header, header.Length, throwOnEndOfStream: false) == header.Length &&
            header.StartsWith("SQLite format 3\0"u8) && header[18] == 1 && header[19] == 1;
    }

    public static CollectionSnapshot Open(string path, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string source = Path.GetFullPath(path);
        // Even a read-only SQLite connection can create WAL companions. Hold a
        // Windows read share through disposal so a writer cannot switch formats.
        using var guard = File.Open(source, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (!HasRollbackHeader(guard) || HasCompanion(source))
            throw new InvalidDataException("Expected a standalone rollback-mode collection.");

        using var db = Connect(source, SqliteOpenMode.ReadOnly);
        using var transaction = db.BeginTransaction(deferred: true);
        using var command = db.CreateCommand();
        command.Transaction = transaction;

        long Scalar(string sql)
        {
            token.ThrowIfCancellationRequested();
            command.CommandText = sql;
            return command.ExecuteScalar() is long number ? number : throw new InvalidDataException();
        }

        long version = Scalar("PRAGMA user_version");
        bool hasDetails = version is Schema.DetailsVersion or Schema.CreditVersion;
        if (Scalar("PRAGMA application_id") != Schema.ApplicationId || (!hasDetails && version != Schema.Version) ||
            Scalar("SELECT count(*) FROM sqlite_schema WHERE type IN ('view','trigger') OR sql LIKE 'CREATE VIRTUAL%'") != 0 ||
            Scalar("SELECT count(*) FROM pragma_table_list WHERE schema='main' AND type='table' AND strict=1") != (hasDetails ? 6 : 5) ||
            Scalar("SELECT count(*) FROM annual") != 1 || Scalar("SELECT count(*) FROM reviews") != 1)
            throw new InvalidDataException();

        command.CommandText = "SELECT year, games_played, manual_only, count_reviewed, row_count FROM annual JOIN reviews USING(year)";
        int year, count;
        int? gamesPlayed;
        bool manual, reviewed;
        using (var header = command.ExecuteReader())
        {
            if (!header.Read()) throw new InvalidDataException();
            year = Integer(header, 0);
            gamesPlayed = OptionalInteger(header, 1);
            manual = Flag(header, 2);
            reviewed = Flag(header, 3);
            count = Integer(header, 4);
        }
        if (Scalar("SELECT count(*) FROM games") != count || Scalar("SELECT count(*) FROM observations") != count ||
            Scalar("SELECT count(*) FROM choices") != count)
            throw new InvalidDataException();

        command.CommandText = """
            SELECT c.position, g.game_id, g.app_id, o.ordinal, o.demo, o.playtest, o.share_x100, o.sessions,
                   o.played_controller, o.played_vr, o.played_deck, c.included, c.title_override
            FROM choices c JOIN games g USING(game_id) JOIN observations o USING(game_id)
            WHERE o.year = $year ORDER BY c.position
            """;
        command.Parameters.AddWithValue("$year", year);
        var entries = new List<CollectionEntry>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            token.ThrowIfCancellationRequested();
            if (entries.Count >= count || Integer(reader, 0) != entries.Count || reader.GetValue(1) is not string key ||
                !Guid.TryParseExact(key, "N", out var id) || reader.GetValue(2) is not long app || app is <= 0 or > uint.MaxValue ||
                reader.GetValue(12) is not (DBNull or string))
                throw new InvalidDataException();
            var row = new ReplayGame(Integer(reader, 3), (uint)app, OptionalFlag(reader, 4), OptionalFlag(reader, 5),
                OptionalInteger(reader, 6), OptionalInteger(reader, 7), OptionalFlag(reader, 8), OptionalFlag(reader, 9),
                OptionalFlag(reader, 10));
            entries.Add(new(id, row, Flag(reader, 11), reader.IsDBNull(12) ? null : reader.GetString(12)));
        }
        reader.Close();
        if (hasDetails) ReadDetails(command, entries, version == Schema.CreditVersion, token);
        if (entries.Count != count || HasCompanion(source)) throw new InvalidDataException();
        var result = new CollectionSnapshot(year, gamesPlayed, manual, reviewed, [.. entries]);
        result.ValidateForSave();
        token.ThrowIfCancellationRequested();
        return result;
    }

    private static void ReadDetails(SqliteCommand command, List<CollectionEntry> entries, bool credited, CancellationToken token)
    {
        var indices = new Dictionary<Guid, int>();
        for (int i = 0; i < entries.Count; i++)
            if (!indices.TryAdd(entries[i].GameId, i)) throw new InvalidDataException();

        command.Parameters.Clear();
        // Keep damaged or oversized cache blobs out of managed memory. A bad
        // thumbnail may be replaced without losing the underlying game.
        command.CommandText = $"""
            SELECT game_id, source_title,
                CASE WHEN typeof(rgb)='blob' AND length(rgb)=$bytes THEN rgb END,
                CASE WHEN typeof(checksum)='blob' AND length(checksum)=32 THEN checksum END,
                {(credited ? "steam_grid_id" : "NULL")}
            FROM details
            """;
        command.Parameters.AddWithValue("$bytes", Cover.ByteCount);
        using var reader = command.ExecuteReader();
        int images = 0;
        while (reader.Read())
        {
            token.ThrowIfCancellationRequested();
            if (reader.GetValue(0) is not string key || !Guid.TryParseExact(key, "N", out var id) ||
                !indices.Remove(id, out int index) || reader.GetValue(1) is not (DBNull or string))
                throw new InvalidDataException();
            long? gridId = reader.GetValue(4) switch
            {
                DBNull => null,
                long value and > 0 => value,
                _ => throw new InvalidDataException()
            };
            Cover? cover = null;
            if (reader.GetValue(2) is byte[] pixels && reader.GetValue(3) is byte[] digest)
            {
                if (++images > Cover.MaxPerCollection) throw new InvalidDataException();
                var candidate = new Cover(pixels, gridId);
                if (candidate.Checksum.SequenceEqual(digest)) cover = candidate;
            }
            entries[index] = entries[index] with
            {
                SourceTitle = reader.IsDBNull(1) ? null : reader.GetString(1),
                Cover = cover
            };
        }
    }

    private static int Integer(SqliteDataReader reader, int index) =>
        reader.GetValue(index) is long value and >= 0 and <= int.MaxValue ? (int)value : throw new InvalidDataException();

    private static int? OptionalInteger(SqliteDataReader reader, int index) =>
        reader.IsDBNull(index) ? null : Integer(reader, index);

    private static bool Flag(SqliteDataReader reader, int index) =>
        Integer(reader, index) switch { 0 => false, 1 => true, _ => throw new InvalidDataException() };

    private static bool? OptionalFlag(SqliteDataReader reader, int index) =>
        reader.IsDBNull(index) ? null : Flag(reader, index);
}
