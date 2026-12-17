using System.Text.Json;
using GameTierList.Core;

namespace GameTierList.Infrastructure;

// Only the typed catalogue leaves the parser. Never retain the source path, account or usage fields.
public sealed record LibraryFile(LibraryStore Store, IReadOnlyList<LibraryGame> Games)
{
    public const int MaxGames = 20_000;
    private const int MaxBytes = 16 * 1024 * 1024;

    public static async Task<LibraryFile> ReadAsync(string path, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, true);
        if (stream.Length is <= 0 or > MaxBytes) throw new InvalidDataException();
        var bytes = new byte[stream.Length];
        await stream.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
        return await Task.Run(() => Parse(bytes, token), token).ConfigureAwait(false);
    }

    internal static LibraryFile Parse(ReadOnlyMemory<byte> bytes, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (bytes.Length > MaxBytes) throw new InvalidDataException();
        if (bytes.Span.StartsWith(System.Text.Encoding.UTF8.Preamble)) bytes = bytes[3..];
        using var doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 16, AllowDuplicateProperties = false });
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("response", out var response) ||
            response.ValueKind != JsonValueKind.Object || !response.TryGetProperty("games", out var games) ||
            games.ValueKind != JsonValueKind.Array || games.GetArrayLength() is 0 or > MaxGames ||
            (response.TryGetProperty("game_count", out var count) &&
            (count.ValueKind != JsonValueKind.Number || !count.TryGetInt32(out int total) || total != games.GetArrayLength())))
            throw new InvalidDataException();

        var rows = new List<LibraryGame>(games.GetArrayLength());
        var ids = new HashSet<uint>();
        foreach (var row in games.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            if (row.ValueKind != JsonValueKind.Object || !row.TryGetProperty("appid", out var app) ||
                app.ValueKind != JsonValueKind.Number || !app.TryGetUInt32(out uint id) || id == 0 || !ids.Add(id))
                throw new InvalidDataException();
            var name = row.TryGetProperty("name", out var field) && field.ValueKind == JsonValueKind.String
                ? field.GetString()?.Trim() : null;
            rows.Add(new(new GameId(id), name != null && CollectionSnapshot.IsValidTitle(name) ? name : null));
        }
        token.ThrowIfCancellationRequested();
        return new(LibraryStore.Steam, rows);
    }
}

public sealed record LibraryGame(GameId Item, string? Title);
