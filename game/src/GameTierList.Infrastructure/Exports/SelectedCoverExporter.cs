using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using System.Text.Json;
using GameTierList.Application.Assets;
using GameTierList.Core;
using GameTierList.Infrastructure.Assets;

namespace GameTierList.Infrastructure.Exports;

public sealed record SelectedCoverManifestEntry(int Order, Guid LocalId, uint? SteamAppId, string Title, string AssetHash, string File,
    string Credit, long? SteamGridId);

/// <summary>An included game left out of the export because it has no cover. <see cref="Order"/> is its collection position.</summary>
public sealed record SkippedCover(int Order, uint? SteamAppId, string Title);

public sealed record SelectedCoverManifest(string Format, int Version, string Collection, ImmutableArray<SelectedCoverManifestEntry> Entries,
    ImmutableArray<SkippedCover> Skipped);

/// <summary>
/// Exports the covers of a collection's included games, in effective collection order, into a new folder with a
/// JSON manifest. Search filters never apply. The folder is staged beside the destination and installed by rename,
/// so the outcome is either no destination or a complete new export.
/// </summary>
public static class SelectedCoverExporter
{
    public const string ManifestFile = "manifest.json";

    /// <summary>Longest full path written, so every file stays within the classic Windows path limit.</summary>
    public const int MaxPathLength = 259;

    /// <summary>Titles in file names are capped at this many characters even when the path budget allows more.</summary>
    public const int MaxTitleLength = 80;

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static Task<SelectedCoverManifest> ExportAsync(
        CollectionState collection,
        Func<CollectionEntry, string> resolveTitle,
        IReadOnlyDictionary<AssetHash, AssetRecord> assets,
        AssetStore store,
        string destinationDirectory,
        CancellationToken cancellationToken) =>
        ExportAsync(collection, resolveTitle, assets, store, destinationDirectory, skipMissing: false, cancellationToken);

    /// <summary>
    /// With <paramref name="skipMissing"/>, games that never had a cover are listed in the manifest instead of stopping
    /// the export. The remaining files keep their collection positions. A damaged cover file still stops it.
    /// </summary>
    public static async Task<SelectedCoverManifest> ExportAsync(
        CollectionState collection,
        Func<CollectionEntry, string> resolveTitle,
        IReadOnlyDictionary<AssetHash, AssetRecord> assets,
        AssetStore store,
        string destinationDirectory,
        bool skipMissing,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(collection);
        ArgumentNullException.ThrowIfNull(resolveTitle);
        ArgumentNullException.ThrowIfNull(assets);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationDirectory);
        var destination = Path.GetFullPath(destinationDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        var parent = Path.GetDirectoryName(destination) ?? throw new ExportException("The destination must be inside a folder.");
        if (Directory.Exists(destination) || File.Exists(destination))
        {
            throw new ExportException("The destination already exists. Cover export always creates a new folder.");
        }

        var included = collection.IncludedEntries.ToList();
        if (included.Count == 0)
        {
            throw new ExportException("No games are included in this collection, so there is nothing to export.");
        }

        if (skipMissing && included.All(e => e.Cover is null))
        {
            throw new ExportException("None of the included games has a cover, so there is nothing to export.");
        }

        var staging = Path.Combine(parent, $".{Path.GetFileName(destination)}.staging-{Guid.NewGuid().ToString("N")[..8]}");
        var titles = included.Select(resolveTitle).ToList();
        var records = included.Select(e => e.Cover is { } c && assets.TryGetValue(c.Asset, out var r) ? r : null).ToList();
        var names = FileNames(included.Select((e, i) => (e.Item, titles[i], records[i] is { } r ? Path.GetExtension(store.PathOf(r)) : ".jpg")).ToList(), Math.Max(staging.Length, destination.Length));
        var affected = ImmutableArray.CreateBuilder<string>();
        try
        {
            // Each original is revalidated and written into disposable staging one at a time, so memory stays bounded
            // by a single image; nothing is installed unless every entry passed.
            Directory.CreateDirectory(staging);
            for (var i = 0; i < included.Count; i++)
            {
                if (skipMissing && included[i].Cover is null)
                {
                    continue;
                }

                if (records[i] is not { } record)
                {
                    affected.Add($"{titles[i]} [{included[i].Item}] (no cover)");
                    continue;
                }

                var bytes = await ReadValidatedAsync(store, record, cancellationToken).ConfigureAwait(false);
                if (bytes is null)
                {
                    affected.Add($"{titles[i]} [{included[i].Item}] (cover file missing or damaged)");
                    continue;
                }

                if (affected.Count == 0)
                {
                    await WriteAsync(Path.Combine(staging, names[i]), bytes, cancellationToken).ConfigureAwait(false);
                }
            }

            if (affected.Count > 0)
            {
                throw new ExportException("These included games have no usable cover, so nothing was exported. Fetch covers or use cover recovery, or exclude them.", affected.ToImmutable());
            }

            var manifest = new SelectedCoverManifest("gametierlist.selected-covers", 3, collection.Name,
                included.Select((e, i) => (Entry: e, Index: i)).Where(x => x.Entry.Cover is not null)
                    .Select(x => new SelectedCoverManifestEntry(x.Index + 1, x.Entry.Item.LocalId, x.Entry.Item.SteamId, titles[x.Index],
                        records[x.Index]!.Hash.Value, names[x.Index], x.Entry.Cover!.Credit, x.Entry.Cover.GridId)).ToImmutableArray(),
                included.Select((e, i) => (Entry: e, Index: i)).Where(x => x.Entry.Cover is null)
                    .Select(x => new SkippedCover(x.Index + 1, x.Entry.Item.SteamId, titles[x.Index])).ToImmutableArray());
            await WriteAsync(Path.Combine(staging, ManifestFile), JsonSerializer.SerializeToUtf8Bytes(manifest, Json), cancellationToken).ConfigureAwait(false);
            if (Directory.Exists(destination) || File.Exists(destination))
            {
                throw new ExportException("The destination was created during the export, so it was left untouched.");
            }

            cancellationToken.ThrowIfCancellationRequested();
            Directory.Move(staging, destination);
            return manifest;
        }
        catch (IOException ex)
        {
            throw new ExportException("The covers could not be exported: " + ex.Message, ex);
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new ExportException("The covers could not be exported: " + ex.Message, ex);
        }
        finally
        {
            if (Directory.Exists(staging))
            {
                Directory.Delete(staging, recursive: true);
            }
        }
    }

    /// <summary>
    /// "0001 Title [12345].jpg": a zero-padded order prefix, the sanitized and truncated resolved title, the Steam Replay
    /// ID for collision resistance, and the verified extension. The order prefix means a name can never equal a
    /// reserved Windows device name. Fails rather than truncate the prefix, ID, or extension.
    /// </summary>
    internal static IReadOnlyList<string> FileNames(IReadOnlyList<(GameId Item, string Title, string Extension)> entries, int longestFolderPath)
    {
        var digits = Math.Max(4, entries.Count.ToString(CultureInfo.InvariantCulture).Length);
        var budget = MaxPathLength - longestFolderPath - 1;
        var names = new List<string>();
        for (var i = 0; i < entries.Count; i++)
        {
            var (item, title, extension) = entries[i];
            var prefix = (i + 1).ToString("D" + digits.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture) + " ";
            var id = $" [{item.ToString()}]";
            var room = Math.Min(MaxTitleLength, budget - prefix.Length - id.Length - extension.Length);
            if (room < 1)
            {
                throw new ExportException("The destination folder path is too long for the cover file names. Choose a shorter location.");
            }

            names.Add(prefix + Truncate(Sanitize(title), room) + id + extension);
        }

        return names;
    }

    internal static string Sanitize(string title)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var builder = new StringBuilder(title.Length);
        foreach (var c in title.Normalize(NormalizationForm.FormC))
        {
            builder.Append(char.IsControl(c) || invalid.Contains(c) ? '_' : char.IsWhiteSpace(c) ? ' ' : c);
        }

        var cleaned = string.Join(' ', builder.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries)).Trim().TrimEnd('.', ' ');
        return cleaned.Length == 0 ? "untitled" : cleaned;
    }

    private static string Truncate(string text, int maxLength)
    {
        if (text.Length <= maxLength)
        {
            return text;
        }

        // Cut on text-element boundaries so no surrogate pair or combining sequence is split.
        var result = new StringBuilder();
        var e = StringInfo.GetTextElementEnumerator(text);
        while (e.MoveNext() && result.Length + ((string)e.Current).Length <= maxLength)
        {
            result.Append((string)e.Current);
        }

        var cut = result.ToString().TrimEnd('.', ' ');
        return cut.Length == 0 ? "untitled"[..Math.Min(8, maxLength)] : cut;
    }

    private static async Task<byte[]?> ReadValidatedAsync(AssetStore store, AssetRecord record, CancellationToken cancellationToken)
    {
        try
        {
            if (await store.CheckAsync(record, cancellationToken).ConfigureAwait(false) != AssetAvailability.Available)
            {
                return null;
            }

            var bytes = await File.ReadAllBytesAsync(store.PathOf(record), cancellationToken).ConfigureAwait(false);
            return ImageValidator.Validate(bytes, ImageLimits.Default) is ImageValidation.Accepted accepted && accepted.Asset == record ? bytes : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static async Task WriteAsync(string path, byte[] bytes, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous | FileOptions.WriteThrough);
        await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }
}
