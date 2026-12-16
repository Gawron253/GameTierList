using System.Globalization;
using System.Text;
using GameTierList.Core;

namespace GameTierList.Infrastructure;

// Only look up annual AppIDs under a folder the user explicitly picked.
// Never enumerate the library, follow libraryfolders.vdf or inspect userdata.
public static class SteamLibrary
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static IReadOnlyList<GameDetails> Read(string folder, IReadOnlyList<CollectionEntry> entries,
        IReadOnlyDictionary<uint, string> portraits, Func<byte[], Cover> decode, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string root = Path.GetFullPath(folder);
        EnsureLocal(root);
        var results = new List<GameDetails>();
        int available = Cover.MaxPerCollection - entries.Count(e => e.Cover != null);
        foreach (var entry in entries)
        {
            token.ThrowIfCancellationRequested();
            uint app = entry.Observation.AppId;
            string id = app.ToString(CultureInfo.InvariantCulture);
            string? title = null;
            if (entry.SourceTitle == null)
            {
                try
                {
                    var bytes = ReadFile(Path.Combine(root, "steamapps", $"appmanifest_{id}.acf"), 256 * 1024, token);
                    title = ManifestTitle(StrictUtf8.GetString(bytes), id);
                }
                catch (Exception ex) when (Unavailable(ex)) { }
            }

            Cover? cover = null;
            if (entry.Cover == null && available > 0)
            {
                var cache = Path.Combine(root, "appcache", "librarycache");
                foreach (var file in Candidates(cache, id, portraits.GetValueOrDefault(app)))
                {
                    token.ThrowIfCancellationRequested();
                    try
                    {
                        cover = decode(ReadImage(file, token));
                        available--;
                        break;
                    }
                    catch (Exception ex) when (Unavailable(ex)) { }
                }
            }
            if (title != null || cover != null) results.Add(new(app, title, cover));
        }
        token.ThrowIfCancellationRequested();
        return results;
    }

    private static bool Unavailable(Exception ex) =>
        ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException;

    private static IEnumerable<string> Candidates(string cache, string id, string? portrait)
    {
        const string filename = "library_600x900.jpg";
        var app = Path.Combine(cache, id);
        if (portrait != null && portrait != filename && ReplayStoreItems.IsPortraitName(portrait))
            yield return portrait.Length == 44 ? Path.Combine(app, portrait) : Path.Combine(app, portrait[..40], filename);
        yield return Path.Combine(app, filename);
        yield return Path.Combine(cache, id + "_" + filename);
        if (UniqueHashedPortrait(app, filename) is { } path) yield return path;
    }

    // Some clients use <AppID>/<content hash>/library_600x900.jpg.
    // Do not guess among multiple versions or fall back to landscape headers.
    private static string? UniqueHashedPortrait(string app, string filename)
    {
        try
        {
            EnsureLocal(app);
            string? found = null;
            int visited = 0;
            foreach (var directory in Directory.EnumerateDirectories(app))
            {
                if (++visited > 64) return null;
                if (!ReplayStoreItems.IsHash(Path.GetFileName(directory)) ||
                    (File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0) continue;
                var file = Path.Combine(directory, filename);
                if (!File.Exists(file)) continue;
                if (found != null) return null;
                found = file;
            }
            return found;
        }
        catch (Exception ex) when (Unavailable(ex)) { return null; }
    }

    public static byte[] ReadImage(string file, CancellationToken token) => ReadFile(file, 8 * 1024 * 1024, token);

    private static byte[] ReadFile(string file, int maximum, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        EnsureLocal(file);
        using var stream = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length is 0 || stream.Length > maximum) throw new InvalidDataException();
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        token.ThrowIfCancellationRequested();
        return bytes;
    }

    private static void EnsureLocal(string path)
    {
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal) ||
            path.StartsWith("//", StringComparison.Ordinal)) throw new InvalidDataException();
        if (OperatingSystem.IsWindows() && new DriveInfo(Path.GetPathRoot(path)!).DriveType == DriveType.Network)
            throw new InvalidDataException();

        var current = Path.GetPathRoot(path)!;
        foreach (var segment in path[current.Length..].Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
        {
            current = Path.Combine(current, segment);
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException();
        }
    }

    // Read only quoted direct AppState properties. Ignore nested user-specific
    // values, reject duplicates or incomplete structures and require an ID match.
    private static string? ManifestTitle(string text, string expected)
    {
        int position = 0;
        void Space()
        {
            while (position < text.Length && (char.IsWhiteSpace(text[position]) || text[position] == '\uFEFF')) position++;
        }
        bool Take(char c)
        {
            Space();
            if (position == text.Length || text[position] != c) return false;
            position++;
            return true;
        }
        string Quoted()
        {
            if (!Take('"')) throw new InvalidDataException();
            var value = new StringBuilder();
            while (position < text.Length)
            {
                char next = text[position++];
                if (next == '"') return value.ToString();
                if (next == '\\' && position < text.Length && text[position] is '"' or '\\')
                    next = text[position++];
                value.Append(next);
            }
            throw new InvalidDataException();
        }

        if (!Quoted().Equals("AppState", StringComparison.OrdinalIgnoreCase) || !Take('{')) return null;
        string? title = null, id = null;
        int depth = 1;
        while (depth > 0)
        {
            if (Take('}')) { depth--; continue; }
            var key = Quoted();
            if (Take('{'))
            {
                if (++depth > 32) return null;
                continue;
            }
            var value = Quoted();
            if (depth != 1) continue;
            if (key.Equals("appid", StringComparison.OrdinalIgnoreCase))
            {
                if (id != null) return null;
                id = value;
            }
            if (key.Equals("name", StringComparison.OrdinalIgnoreCase))
            {
                if (title != null) return null;
                title = value.Trim();
            }
        }
        Space();
        return position == text.Length && id == expected && title != null && CollectionSnapshot.IsValidTitle(title) ? title : null;
    }
}
