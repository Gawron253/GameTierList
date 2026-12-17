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
        var length = stream.Length;
        if (length is <= 0 or > MaxBytes) throw new InvalidDataException();
        var bytes = new byte[length];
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
        if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException();
        if (root.TryGetProperty("store", out var store))
        {
            if (root.TryGetProperty("response", out _) || store.ValueKind != JsonValueKind.String)
                throw new InvalidDataException();
            return ReadProducts(root, store.GetString() switch
            {
                "GOG" => LibraryStore.GOG,
                "Epic" => LibraryStore.Epic,
                _ => throw new InvalidDataException()
            }, token);
        }
        if (!root.TryGetProperty("response", out var response) ||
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

    // A small interchange file, not a credential-bearing client cache or a store API response.
    private static LibraryFile ReadProducts(JsonElement root, LibraryStore store, CancellationToken token)
    {
        if (!root.TryGetProperty("games", out var games) || games.ValueKind != JsonValueKind.Array ||
            games.GetArrayLength() is 0 or > MaxGames) throw new InvalidDataException();
        var rows = new List<LibraryGame>(games.GetArrayLength());
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in games.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            if (row.ValueKind != JsonValueKind.Object || !row.TryGetProperty("title", out var name) ||
                name.ValueKind != JsonValueKind.String || name.GetString()?.Trim() is not { } title ||
                !CollectionSnapshot.IsValidTitle(title)) throw new InvalidDataException();

            static string Field(JsonElement row, string property) =>
                row.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String &&
                value.GetString() is { Length: > 0 and <= 96 } part ? part : throw new InvalidDataException();
            string product;
            if (store == LibraryStore.GOG)
            {
                if (!row.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.Number ||
                    !id.TryGetUInt64(out ulong number)) throw new InvalidDataException();
                product = FormattableString.Invariant($"GOG {number}");
            }
            else product = $"Epic {Field(row, "namespace")} {Field(row, "catalogItemId")}";
            if (!ProductKey.Valid(store, product) || !ids.Add(product)) throw new InvalidDataException();
            rows.Add(new(GameId.NewLocal(), title, product));
        }
        return new(store, rows);
    }
}

public sealed record LibraryGame(GameId Item, string? Title, string? Product = null);
