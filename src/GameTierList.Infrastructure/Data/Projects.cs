using System.Collections.Immutable;
using System.Text.Json;
using GameTierList.Core;
using Microsoft.Data.Sqlite;

namespace GameTierList.Infrastructure.Data;

public sealed record ProjectInfo(string Name, DateTime LastSaved)
{
    public string SavedText => LastSaved.ToString("g", System.Globalization.CultureInfo.CurrentCulture);
}

// The root is chosen for this run only. Project names are single portable folder
// names. Collection names never become paths.
public sealed class Projects(string dataRoot)
{
    public string Folder { get; } = Path.Combine(Path.GetFullPath(dataRoot), "projects");

    private static string FolderName(string input)
    {
        string name = ProjectSession.Name(input);
        string stem = name.Split('.')[0].TrimEnd().ToUpperInvariant();
        if (name.EndsWith('.') || name.StartsWith('.') || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            stem is "CON" or "NUL" or "PRN" or "AUX" or "CONIN$" or "CONOUT$" ||
            (stem.Length == 4 && (stem[..3] is "COM" or "LPT") && "0123456789¹²³".Contains(stem[3])))
            throw new ArgumentException("Choose another project name.");
        return name;
    }

    private static void CheckLocalEntry(string path)
    {
        if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)) throw new IOException();
    }

    public IReadOnlyList<ProjectInfo> List()
    {
        var root = Directory.CreateDirectory(Folder);
        using var probe = File.OpenHandle(Path.Combine(Folder, $".probe-{Guid.NewGuid():N}"),
            FileMode.CreateNew, FileAccess.Write, FileShare.None, FileOptions.DeleteOnClose);
        var items = new List<ProjectInfo>();
        foreach (var dir in root.EnumerateDirectories())
        {
            if (dir.Name.StartsWith('.') || dir.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
            var db = new FileInfo(Path.Combine(dir.FullName, "project.sqlite"));
            if (db.Exists && !db.Attributes.HasFlag(FileAttributes.ReparsePoint))
                items.Add(new(dir.Name, db.LastWriteTime));
        }
        return items.OrderByDescending(item => item.LastSaved).ToList();
    }

    public ProjectSession Create(string name)
    {
        string target = Path.Combine(Folder, FolderName(name));
        Directory.CreateDirectory(Folder);
        if (Directory.Exists(target) || File.Exists(target)) throw new IOException();
        string temporary = Path.Combine(Folder, $".creating-{Guid.NewGuid():N}");
        Directory.CreateDirectory(temporary);
        try
        {
            ProjectDatabase.Initialize(Path.Combine(temporary, "project.sqlite"));
            Directory.Move(temporary, target);
        }
        catch
        {
            File.Delete(Path.Combine(temporary, "project.sqlite"));
            Directory.Delete(temporary);
            throw;
        }
        return Open(name);
    }

    public ProjectSession Open(string name)
    {
        string folder = Path.Combine(Folder, FolderName(name));
        string db = Path.Combine(folder, "project.sqlite");
        CheckLocalEntry(folder);
        CheckLocalEntry(db);
        string lockPath = Path.Combine(folder, "project.lock");
        if (File.Exists(lockPath)) CheckLocalEntry(lockPath);
        var lease = File.Open(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        try
        {
            var database = new ProjectDatabase(db);
            return new ProjectSession(database, lease, database.Load());
        }
        catch
        {
            lease.Dispose();
            throw;
        }
    }
}

internal sealed partial class ProjectDatabase(string path)
{
    private const int AppId = 0x4754504A;
    private static readonly JsonSerializerOptions Options = new()
    {
        IgnoreReadOnlyProperties = true, RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow
    };

    // An explicit metadata contract keeps UI, links, provider settings and image
    // payloads out of the annual record. Order in this array is manual order.
    private sealed record Entry(Guid GameId, ReplayGame Observation, bool Included, string? Override, string? Source);
    private sealed record Annual(int Year, int? Played, bool Manual, bool Reviewed, Entry[] Rows);

    private static SqliteConnection Connect(string file, bool create = false)
    {
        var db = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = file, Mode = create ? SqliteOpenMode.ReadWriteCreate : SqliteOpenMode.ReadWrite,
            Pooling = false, ForeignKeys = true, DefaultTimeout = 2
        }.ToString());
        try
        {
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = "PRAGMA trusted_schema=OFF; PRAGMA synchronous=FULL;";
            command.ExecuteNonQuery();
            return db;
        }
        catch { db.Dispose(); throw; }
    }

    internal static void Initialize(string file)
    {
        using var db = Connect(file, true);
        using var command = db.CreateCommand();
        command.CommandText = FormattableString.Invariant($"""
            PRAGMA journal_mode=DELETE;
            PRAGMA application_id={AppId};
            PRAGMA user_version=1;
            CREATE TABLE project (id INTEGER PRIMARY KEY CHECK(id=1), revision INTEGER NOT NULL) STRICT;
            INSERT INTO project VALUES(1,0);
            CREATE TABLE collections (id TEXT PRIMARY KEY, position INTEGER NOT NULL, name TEXT NOT NULL, annual BLOB NOT NULL) STRICT;
            CREATE TABLE covers (collection_id TEXT REFERENCES collections(id) ON DELETE CASCADE,
                game_id TEXT NOT NULL, rgb BLOB NOT NULL, digest BLOB NOT NULL, grid_id INTEGER,
                PRIMARY KEY(collection_id,game_id)) STRICT;
            """);
        command.ExecuteNonQuery();
    }

    internal ProjectState Load()
    {
        using var db = Connect(path);
        using var transaction = db.BeginTransaction();
        using var command = db.CreateCommand();
        command.Transaction = transaction;
        long Scalar(string sql)
        {
            command.CommandText = sql;
            return command.ExecuteScalar() is long number ? number : throw new InvalidDataException();
        }
        long version = Scalar("PRAGMA user_version");
        if (Scalar("PRAGMA application_id") != AppId || version is not (1 or 2) ||
            Scalar("SELECT count(*) FROM sqlite_schema WHERE type IN ('trigger','view') OR sql LIKE 'CREATE VIRTUAL%'") != 0 ||
            Scalar("SELECT count(*) FROM pragma_foreign_key_check") != 0)
            throw new InvalidDataException();
        long revision = Scalar("SELECT revision FROM project WHERE id=1");
        var collections = ImmutableArray.CreateBuilder<CollectionItem>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        command.CommandText = "SELECT id,position,name,annual FROM collections ORDER BY position";
        using (var rows = command.ExecuteReader())
        {
            while (rows.Read())
            {
                var id = Guid.ParseExact(rows.GetString(0), "N");
                var name = ProjectSession.Name(rows.GetString(2));
                if (id == Guid.Empty || rows.GetInt64(1) != collections.Count || !names.Add(name))
                    throw new InvalidDataException();
                var annual = JsonSerializer.Deserialize<Annual>((byte[])rows.GetValue(3), Options);
                if (annual?.Rows == null || annual.Rows.Any(r => r?.Observation == null)) throw new InvalidDataException();
                var snapshot = new CollectionSnapshot(annual.Year, annual.Played, annual.Manual, annual.Reviewed,
                    [.. annual.Rows.Select(r => new CollectionEntry(r.GameId, r.Observation, r.Included, r.Override)
                        { SourceTitle = r.Source })]);
                snapshot.ValidateForSave();
                collections.Add(new(id, name, snapshot));
            }
        }
        for (int i = 0; i < collections.Count; i++)
        {
            var item = collections[i];
            var entries = item.Snapshot.Entries.ToBuilder();
            var index = entries.Select((row, pos) => (row.GameId, pos)).ToDictionary(x => x.GameId, x => x.pos);
            command.CommandText = "SELECT game_id,rgb,digest,grid_id FROM covers WHERE collection_id=$id";
            command.Parameters.Clear();
            command.Parameters.AddWithValue("$id", item.Id.ToString("N"));
            using var covers = command.ExecuteReader();
            int count = 0;
            while (covers.Read())
            {
                if (++count > Cover.MaxPerCollection || !index.Remove(Guid.ParseExact(covers.GetString(0), "N"), out int pos))
                    throw new InvalidDataException();
                var cover = new Cover((byte[])covers.GetValue(1), covers.IsDBNull(3) ? null : covers.GetInt64(3));
                if (!cover.Checksum.SequenceEqual((byte[])covers.GetValue(2))) throw new InvalidDataException();
                entries[pos] = entries[pos] with { Cover = cover };
            }
            collections[i] = item with { Snapshot = item.Snapshot with { Entries = entries.ToImmutable() } };
        }
        var state = new ProjectState(revision, collections.ToImmutable());
        if (version == 2) state = state with { Boards = ReadBoards(command, state) };
        transaction.Commit();
        return state;
    }

    internal void Save(ProjectState before, ProjectState after, Action<long>? beforeCommit)
    {
        using var db = Connect(path);
        using var transaction = db.BeginTransaction();
        using var command = db.CreateCommand();
        command.Transaction = transaction;
        int Execute(string sql, params (string Name, object? Value)[] parameters)
        {
            command.Parameters.Clear();
            command.CommandText = sql;
            foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value ?? DBNull.Value);
            return command.ExecuteNonQuery();
        }

        if (Execute("UPDATE project SET revision=$new WHERE id=1 AND revision=$old",
            ("$new", after.Revision), ("$old", before.Revision)) != 1) throw new InvalidDataException();
        var previous = before.Collections.ToDictionary(c => c.Id);
        for (int position = 0; position < after.Collections.Length; position++)
        {
            var item = after.Collections[position];
            previous.Remove(item.Id, out var old);
            if (ReferenceEquals(old, item) && ReferenceEquals(before.Collections[position], item)) continue;
            var id = item.Id.ToString("N");
            if (ReferenceEquals(old?.Snapshot, item.Snapshot))
            {
                Execute("UPDATE collections SET position=$pos,name=$name WHERE id=$id",
                    ("$pos", position), ("$name", item.Name), ("$id", id));
                continue;
            }
            var snapshot = item.Snapshot;
            var annual = new Annual(snapshot.Year, snapshot.GamesPlayed, snapshot.IsManualCountOnly, snapshot.CountReviewed,
                [.. snapshot.Entries.Select(e => new Entry(e.GameId, e.Observation, e.Included!.Value, e.TitleOverride, e.SourceTitle))]);
            Execute("""
                INSERT INTO collections VALUES($id,$pos,$name,$data)
                ON CONFLICT(id) DO UPDATE SET annual=excluded.annual,position=excluded.position,name=excluded.name
                """, ("$id", id), ("$pos", position), ("$name", item.Name), ("$data", JsonSerializer.SerializeToUtf8Bytes(annual, Options)));
            // A title edit or move must not rewrite a collection's image library.
            var images = old?.Snapshot.Entries.Where(r => r.Cover != null).ToDictionary(e => e.GameId, e => e.Cover!) ?? [];
            foreach (var entry in snapshot.Entries)
            {
                if (entry.Cover is not { } cover) continue;
                if (images.Remove(entry.GameId, out var prior) && cover.Equals(prior)) continue;
                Execute("INSERT OR REPLACE INTO covers VALUES($id,$game,$rgb,$digest,$grid)",
                    ("$id", id), ("$game", entry.GameId.ToString("N")), ("$rgb", cover.Pixels.ToArray()),
                    ("$digest", cover.Checksum.ToArray()), ("$grid", cover.SteamGridId));
            }
            foreach (var removed in images.Keys)
                Execute("DELETE FROM covers WHERE collection_id=$id AND game_id=$game", ("$id", id), ("$game", removed.ToString("N")));
        }
        if (before.Boards != after.Boards) WriteBoards(command, before, after, Execute);
        foreach (var removed in previous.Keys)
            Execute("DELETE FROM collections WHERE id=$id", ("$id", removed.ToString("N")));
        beforeCommit?.Invoke(after.Revision);
        transaction.Commit();
    }
}
