using System.Collections.Immutable;
using System.Text.Json;
using GameTierList.Core;
using GameTierList.Infrastructure.Assets;
using GameTierList.Infrastructure.Exports;
using SkiaSharp;

namespace GameTierList.Infrastructure.Tests.Exports;

/// <summary>PNG and selected-cover exports from saved state, with real images, scope rules, and atomic output.</summary>
public sealed class ExportTests : IDisposable
{
    private static readonly AcquisitionContext Context = new(2025);
    private readonly string _root = Path.Combine(Path.GetTempPath(), "gametierlist-tests", Guid.NewGuid().ToString("N"));
    private readonly AssetStore _store;
    private readonly Dictionary<AssetHash, AssetRecord> _assets = [];
    private readonly Dictionary<GameId, SKColor> _colors = [];

    public ExportTests()
    {
        _store = new AssetStore(Path.Combine(_root, "project"));
        Directory.CreateDirectory(Path.Combine(_root, "out"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string Out(string name) => Path.Combine(_root, "out", name);

    [Fact]
    public async Task Png_places_each_cover_letterboxed_in_its_tier_cell_and_includes_the_pool()
    {
        var board = await BoardAsync(5, ranked: [(0, [1, 2]), (2, [3])]);

        await BoardPngExporter.ExportAsync(board, _assets, _store, Out("board.png"), includeUnranked: true, replaceExisting: false, Ct);

        var layout = BoardPngExporter.Layout(board, includeUnranked: true);
        using var bitmap = SKBitmap.Decode(Out("board.png"));
        Assert.Equal((layout.Width, layout.Height), (bitmap.Width, bitmap.Height));
        Assert.Equal(["S", "A", "B", "C", "D", "Unranked"], layout.Rows.Select(r => r.Label));
        Assert.Equal([1, 2], layout.Rows[0].Cells.Select(c => (int)c.Item.SteamId!.Value));
        Assert.Equal([3], layout.Rows[2].Cells.Select(c => (int)c.Item.SteamId!.Value));
        Assert.Equal([4, 5], layout.Rows[5].Cells.Select(c => (int)c.Item.SteamId!.Value));
        foreach (var cell in layout.Cells)
        {
            var center = bitmap.GetPixel((int)(cell.CoverBox.X + (cell.CoverBox.Width / 2)), (int)(cell.CoverBox.Y + (cell.CoverBox.Height / 2)));
            Assert.True(Near(_colors[cell.Item], center), $"Cover of {cell.Item} not drawn in its cell.");
            Assert.All(cell.TitleLines, l => Assert.True(l.X >= cell.CoverBox.X - 10 && l.X + l.Width <= cell.CoverBox.Right + 10));
        }
    }

    [Fact]
    public async Task Png_without_the_pool_ignores_missing_covers_outside_its_scope()
    {
        var board = await BoardAsync(3, ranked: [(0, [1])], missingCover: [3]);

        await Assert.ThrowsAsync<ExportException>(() => BoardPngExporter.ExportAsync(board, _assets, _store, Out("all.png"), includeUnranked: true, replaceExisting: false, Ct));
        await BoardPngExporter.ExportAsync(board, _assets, _store, Out("tiers.png"), includeUnranked: false, replaceExisting: false, Ct);

        Assert.False(File.Exists(Out("all.png")));
        Assert.True(File.Exists(Out("tiers.png")));
        Assert.DoesNotContain(BoardPngExporter.Layout(board, includeUnranked: false).Rows, r => r.Label == "Unranked");
    }

    [Fact]
    public async Task Png_with_a_missing_or_damaged_in_scope_cover_names_the_shows_and_keeps_an_existing_file()
    {
        var board = await BoardAsync(3, ranked: [(0, [1, 2, 3])], missingCover: [2]);
        File.WriteAllBytes(_store.PathOf(_assets[board.Entries.Single(e => e.Item.SteamId!.Value == 3).PinnedCover!.Value]), [1, 2, 3]);
        File.WriteAllText(Out("keep.png"), "previous export");

        var error = await Assert.ThrowsAsync<ExportException>(() => BoardPngExporter.ExportAsync(board, _assets, _store, Out("keep.png"), includeUnranked: false, replaceExisting: true, Ct));

        Assert.Equal(["Title 2 [2] (no cover)", "Title 3 [3] (cover file missing or damaged)"], error.Affected);
        Assert.Equal("previous export", File.ReadAllText(Out("keep.png")));
        Assert.Single(Directory.EnumerateFileSystemEntries(Path.Combine(_root, "out")));
    }

    [Fact]
    public async Task Png_title_tiles_replace_only_covers_that_never_existed()
    {
        var board = await BoardAsync(3, ranked: [(0, [1, 2, 3])], missingCover: [2]);
        await BoardPngExporter.ExportAsync(board, _assets, _store, Out("tiles.png"), includeUnranked: false, replaceExisting: false, titleTiles: true, Ct);

        using (var bitmap = SKBitmap.Decode(Out("tiles.png")))
        {
            var cells = BoardPngExporter.Layout(board, includeUnranked: false).Rows[0].Cells;
            SKColor Corner(LayoutCell cell) => bitmap.GetPixel((int)cell.CoverBox.X + 3, (int)(cell.CoverBox.Y + (cell.CoverBox.Height / 2)));
            Assert.Equal(BoardPngExporter.TileColor, Corner(cells[1]));
            Assert.True(Near(_colors[cells[0].Item], Corner(cells[0])));
            var box = cells[1].CoverBox;
            var white = 0;
            for (var y = (int)box.Y; y < box.Bottom; y++)
            for (var x = (int)box.X; x < box.Right; x++)
            {
                if (bitmap.GetPixel(x, y) == SKColors.White) white++;
            }

            Assert.InRange(white, 20, 5000);
        }

        File.WriteAllBytes(_store.PathOf(_assets[board.Entries.Single(e => e.Item.SteamId!.Value == 3).PinnedCover!.Value]), [1, 2, 3]);
        var error = await Assert.ThrowsAsync<ExportException>(() => BoardPngExporter.ExportAsync(board, _assets, _store, Out("damaged.png"), includeUnranked: false, replaceExisting: false, titleTiles: true, Ct));
        Assert.Equal(["Title 3 [3] (cover file missing or damaged)"], error.Affected);
        Assert.False(File.Exists(Out("damaged.png")));
    }

    [Fact]
    public async Task Png_title_tiles_keep_very_long_titles_inside_the_cover_box()
    {
        var title = string.Join(' ', Enumerable.Repeat("Interminable 完結編", 30));
        var entries = ImmutableArray.Create(new BoardEntry(new GameId(1), title, null));
        var board = new BoardState(BoardId.New(), CollectionId.New(), "Long", BoardOperations.DefaultTiers(), entries, ImmutableDictionary<TierId, ImmutableArray<BoardEntryKey>>.Empty);
        await BoardPngExporter.ExportAsync(board, _assets, _store, Out("long.png"), includeUnranked: true, replaceExisting: false, titleTiles: true, Ct);
        using var bitmap = SKBitmap.Decode(Out("long.png"));
        var box = Assert.Single(BoardPngExporter.Layout(board, includeUnranked: true).Cells).CoverBox;
        for (var x = (int)box.X + 1; x < box.Right - 1; x++)
        {
            Assert.Equal(BoardPngExporter.TileColor, bitmap.GetPixel(x, (int)box.Y + 3));
            Assert.Equal(BoardPngExporter.TileColor, bitmap.GetPixel(x, (int)box.Bottom - 3));
        }
    }

    [Fact]
    public async Task Selected_covers_can_leave_out_games_without_a_cover_and_say_so()
    {
        var collection = await CollectionAsync(4, include: [1, 2, 3, 4], missingCover: [2]);
        var manifest = await SelectedCoverExporter.ExportAsync(collection, e => $"Title {e.Item.SteamId!.Value}", _assets, _store, Out("partial"), skipMissing: true, Ct);
        Assert.Equal([1, 3, 4], manifest.Entries.Select(e => e.Order));
        Assert.Equal(["0001 Title 1 [1].jpg", "0003 Title 3 [3].jpg", "0004 Title 4 [4].jpg", "manifest.json"],
            Directory.EnumerateFiles(Out("partial")).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        using (var json = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Out("partial"), SelectedCoverExporter.ManifestFile))))
        {
            var skipped = Assert.Single(json.RootElement.GetProperty("skipped").EnumerateArray());
            Assert.Equal((2, 2, "Title 2"), (skipped.GetProperty("order").GetInt32(), skipped.GetProperty("steamAppId").GetInt32(), skipped.GetProperty("title").GetString()));
        }

        File.WriteAllBytes(_store.PathOf(_assets[collection.Entries[3].Cover!.Asset]), [1, 2, 3]);
        await Assert.ThrowsAsync<ExportException>(() => SelectedCoverExporter.ExportAsync(collection, e => "t", _assets, _store, Out("damaged"), skipMissing: true, Ct));
        var none = await CollectionAsync(2, include: [1, 2], missingCover: [1, 2]);
        await Assert.ThrowsAsync<ExportException>(() => SelectedCoverExporter.ExportAsync(none, e => "t", _assets, _store, Out("none"), skipMissing: true, Ct));
        Assert.False(Directory.Exists(Out("damaged")) || Directory.Exists(Out("none")));
    }

    [Fact]
    public async Task Png_refuses_an_existing_file_unless_replacement_was_chosen()
    {
        var board = await BoardAsync(1, ranked: [(0, [1])]);
        File.WriteAllText(Out("exists.png"), "old");

        await Assert.ThrowsAsync<ExportException>(() => BoardPngExporter.ExportAsync(board, _assets, _store, Out("exists.png"), false, replaceExisting: false, Ct));
        Assert.Equal("old", File.ReadAllText(Out("exists.png")));

        await BoardPngExporter.ExportAsync(board, _assets, _store, Out("exists.png"), false, replaceExisting: true, Ct);
        using var bitmap = SKBitmap.Decode(Out("exists.png"));
        Assert.NotNull(bitmap);
    }

    [Fact]
    public async Task Png_beyond_the_pixel_limit_fails_before_rendering()
    {
        var entries = Enumerable.Range(1, 1500).Select(i => new BoardEntry(new GameId(i), $"Title {i}", null)).ToImmutableArray();
        var board = new BoardState(BoardId.New(), CollectionId.New(), "Huge", BoardOperations.DefaultTiers(), entries, ImmutableDictionary<TierId, ImmutableArray<BoardEntryKey>>.Empty);

        var error = await Assert.ThrowsAsync<ExportException>(() => BoardPngExporter.ExportAsync(board, _assets, _store, Out("huge.png"), true, false, Ct));

        Assert.Contains("pixel limit", error.Message, StringComparison.Ordinal);
        Assert.Empty(error.Affected);
        Assert.False(File.Exists(Out("huge.png")));
    }

    [Fact]
    public void Layout_is_deterministic_and_wraps_long_latin_and_cjk_titles_without_losing_text()
    {
        const string cjk = "進撃の巨人 The Final Season 完結編 後編 ずっと続く長いタイトル";
        const string latin = "Mobile Suit Gundam: Iron-Blooded Orphans Urdr-Hunt -Path of the Little Challenger-";
        var entries = ImmutableArray.Create(new BoardEntry(new GameId(1), cjk, null), new BoardEntry(new GameId(2), latin, null));
        var board = new BoardState(BoardId.New(), CollectionId.New(), "Text", BoardOperations.DefaultTiers(), entries, ImmutableDictionary<TierId, ImmutableArray<BoardEntryKey>>.Empty);

        var first = BoardPngExporter.Layout(board, includeUnranked: true);
        var second = BoardPngExporter.Layout(board, includeUnranked: true);

        Assert.Equal(JsonSerializer.Serialize(first), JsonSerializer.Serialize(second));
        foreach (var cell in first.Cells)
        {
            Assert.True(cell.TitleLines.Length > 1);
            Assert.All(cell.TitleLines, l => Assert.True(l.Width <= 132.5f, $"'{l.Text}' is {l.Width} wide."));
            Assert.Equal(cell.Title.Replace(" ", string.Empty, StringComparison.Ordinal), string.Concat(cell.TitleLines.Select(l => l.Text)).Replace(" ", string.Empty, StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task Selected_covers_follow_effective_order_with_safe_names_and_a_manifest()
    {
        var collection = await CollectionAsync(4, include: [1, 2, 4]);
        collection = CollectionOperations.Move(collection, new GameId(4), 0);

        var manifest = await SelectedCoverExporter.ExportAsync(collection, e => $"Title {e.Item.SteamId!.Value}", _assets, _store, Out("covers"), Ct);

        Assert.Equal([4, 1, 2], manifest.Entries.Select(e => (int)e.SteamAppId!.Value));
        Assert.Equal(["0001 Title 4 [4].jpg", "0002 Title 1 [1].jpg", "0003 Title 2 [2].jpg"], manifest.Entries.Select(e => e.File));
        Assert.Equal(["0001 Title 4 [4].jpg", "0002 Title 1 [1].jpg", "0003 Title 2 [2].jpg", "manifest.json"], Directory.EnumerateFiles(Out("covers")).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        foreach (var entry in manifest.Entries)
        {
            var asset = _assets[new AssetHash(entry.AssetHash)];
            Assert.Equal(File.ReadAllBytes(_store.PathOf(asset)), File.ReadAllBytes(Path.Combine(Out("covers"), entry.File)));
        }

        using var json = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Out("covers"), SelectedCoverExporter.ManifestFile)));
        Assert.Equal("gametierlist.selected-covers", json.RootElement.GetProperty("format").GetString());
        Assert.Equal(3, json.RootElement.GetProperty("entries").GetArrayLength());
    }

    [Fact]
    public async Task Selected_cover_export_writes_nothing_for_an_empty_scope_a_missing_cover_or_an_existing_folder()
    {
        var none = await CollectionAsync(2, include: []);
        var missing = await CollectionAsync(2, include: [1, 2], missingCover: [2]);
        Directory.CreateDirectory(Out("existing"));
        File.WriteAllText(Path.Combine(Out("existing"), "keep.txt"), "keep");

        await Assert.ThrowsAsync<ExportException>(() => SelectedCoverExporter.ExportAsync(none, e => "t", _assets, _store, Out("empty"), Ct));
        var error = await Assert.ThrowsAsync<ExportException>(() => SelectedCoverExporter.ExportAsync(missing, e => $"Title {e.Item.SteamId!.Value}", _assets, _store, Out("missing"), Ct));
        await Assert.ThrowsAsync<ExportException>(() => SelectedCoverExporter.ExportAsync(missing, e => "t", _assets, _store, Out("existing"), Ct));

        Assert.Equal(["Title 2 [2] (no cover)"], error.Affected);
        Assert.Equal(["existing"], Directory.EnumerateFileSystemEntries(Path.Combine(_root, "out")).Select(Path.GetFileName));
        Assert.Equal(["keep.txt"], Directory.EnumerateFiles(Out("existing")).Select(Path.GetFileName));
    }

    [Fact]
    public void File_names_sanitize_truncate_and_never_lose_the_order_id_or_extension()
    {
        var names = SelectedCoverExporter.FileNames(
        [
            (new GameId(1), "CON", ".jpg"),
            (new GameId(2), "What? <Season> 2: \"Part\" A/B\\C|D*. ", ".png"),
            (new GameId(3), new string('x', 300), ".webp"),
            (new GameId(4), "🎉🎉🎉", ".jpg"),
            (new GameId(5), "...", ".jpg"),
        ], longestFolderPath: 40);

        Assert.Equal("0001 CON [1].jpg", names[0]);
        Assert.Equal("0002 What_ _Season_ 2_ _Part_ A_B_C_D_ [2].png", names[1]);
        Assert.Equal("0003 " + new string('x', SelectedCoverExporter.MaxTitleLength) + " [3].webp", names[2]);
        Assert.Equal("0004 🎉🎉🎉 [4].jpg", names[3]);
        Assert.Equal("0005 untitled [5].jpg", names[4]);

        var tight = SelectedCoverExporter.FileNames([(new GameId(12345), "A fairly long title for a tight path", ".jpg")], longestFolderPath: 230);
        Assert.Equal(SelectedCoverExporter.MaxPathLength, Math.Max(230 + 1 + tight[0].Length, SelectedCoverExporter.MaxPathLength));
        Assert.EndsWith(" [12345].jpg", tight[0], StringComparison.Ordinal);
        Assert.Throws<ExportException>(() => SelectedCoverExporter.FileNames([(new GameId(1), "x", ".jpg")], longestFolderPath: 250));
    }

    [Fact]
    public async Task Png_draws_big_red_copy_number_on_duplicated_entries_only()
    {
        var board = await BoardAsync(2, ranked: []);
        board = BoardOperations.DuplicateEntry(board, new GameId(1));
        board = BoardOperations.MoveToTier(board, new BoardEntryKey(new GameId(1), 1), board.Tiers[0].Id, 0);
        board = BoardOperations.MoveToTier(board, new BoardEntryKey(new GameId(1), 2), board.Tiers[0].Id, 1);

        await BoardPngExporter.ExportAsync(board, _assets, _store, Out("duplicates.png"), includeUnranked: true, replaceExisting: false, Ct);

        var layout = BoardPngExporter.Layout(board, includeUnranked: true);
        Assert.Equal([1, 2], layout.Rows[0].Cells.Select(c => c.CopyNumber));
        using var bitmap = SKBitmap.Decode(Out("duplicates.png"));
        Assert.NotNull(bitmap);

        // Count vivid red pixels inside cover box of original (#1) vs duplicate (#2).
        static int CountRedPixels(SKBitmap bmp, LayoutRect box)
        {
            var count = 0;
            for (var y = (int)box.Y; y < (int)box.Bottom; y++)
            {
                for (var x = (int)box.X; x < (int)box.Right; x++)
                {
                    var p = bmp.GetPixel(x, y);
                    if (p.Red >= 200 && p.Green <= 70 && p.Blue <= 70)
                    {
                        count++;
                    }
                }
            }

            return count;
        }

        var originalRed = CountRedPixels(bitmap, layout.Rows[0].Cells[0].CoverBox);
        var duplicateRed = CountRedPixels(bitmap, layout.Rows[0].Cells[1].CoverBox);
        Assert.Equal(0, originalRed);
        Assert.True(duplicateRed > 200, $"Expected prominent red copy number on duplicate cover, found only {duplicateRed} red pixels.");
    }

    [Fact]
    public async Task ManifestCreditsFollowTheChosenCoverAndPreserveFullUnicodeTitles()
    {
        var collection = await CollectionAsync(3, [1, 2, 3]);
        collection = collection.WithEntries([.. collection.Entries.Select((e, n) => n switch
        {
            0 => e with { Cover = e.Cover! with { Steam = true } },
            1 => e with { Cover = e.Cover! with { GridId = 78 } },
            _ => e
        })]);
        var name = new string('A', 79) + "🌊" + "e\u0301海";
        await SelectedCoverExporter.ExportAsync(collection, _ => name, _assets, _store, Out("credits"), Ct);
        using var doc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Out("credits"), "manifest.json")));
        Assert.Equal(3, doc.RootElement.GetProperty("version").GetInt32());
        var entries = doc.RootElement.GetProperty("entries");
        Assert.Equal("Steam Store", entries[0].GetProperty("credit").GetString());
        Assert.Equal("SteamGridDB · #78", entries[1].GetProperty("credit").GetString());
        Assert.Equal(78, entries[1].GetProperty("steamGridId").GetInt64());
        Assert.Equal("Local image", entries[2].GetProperty("credit").GetString());
        foreach (var row in entries.EnumerateArray())
        {
            Assert.Equal(name, row.GetProperty("title").GetString());
            var file = row.GetProperty("file").GetString()!;
            Assert.DoesNotContain("�", file, StringComparison.Ordinal);
            var expected = _assets[new AssetHash(row.GetProperty("assetHash").GetString()!)];
            Assert.Equal(File.ReadAllBytes(_store.PathOf(expected)), File.ReadAllBytes(Path.Combine(Out("credits"), file)));
        }
    }

    [Fact]
    public async Task CancelledExportsLeaveExistingFilesAlone()
    {
        var collection = await CollectionAsync(2, [1, 2]);
        var board = await BoardAsync(2, []);
        File.WriteAllText(Out("old.png"), "original");
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            SelectedCoverExporter.ExportAsync(collection, _ => "Title", _assets, _store, Out("cancel"), stop.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            BoardPngExporter.ExportAsync(board, _assets, _store, Out("old.png"), true, true, stop.Token));
        Assert.Equal("original", File.ReadAllText(Assert.Single(Directory.GetFileSystemEntries(Out("")))));
    }

    private static bool Near(SKColor expected, SKColor actual) =>
        Math.Abs(expected.Red - actual.Red) < 24 && Math.Abs(expected.Green - actual.Green) < 24 && Math.Abs(expected.Blue - actual.Blue) < 24;

    private async Task<AssetRecord> InstallCoverAsync(int id)
    {
        var color = new SKColor((byte)(40 * id % 256), (byte)(255 - (30 * id % 256)), (byte)(90 + (20 * id % 120)));
        _colors[new GameId(id)] = color;
        using var bitmap = new SKBitmap(175, 250);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(color);
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, 95);
        var bytes = data.ToArray();
        var accepted = Assert.IsType<ImageValidation.Accepted>(ImageValidator.Validate(bytes, ImageLimits.Default));
        var record = await _store.InstallAsync(bytes, accepted.Asset, Ct);
        _assets[record.Hash] = record;
        return record;
    }

    private async Task<BoardState> BoardAsync(int count, (int Tier, int[] Items)[] ranked, int[]? missingCover = null)
    {
        var entries = ImmutableArray.CreateBuilder<BoardEntry>();
        for (var id = 1; id <= count; id++)
        {
            var cover = missingCover?.Contains(id) == true ? (AssetHash?)null : (await InstallCoverAsync(id)).Hash;
            entries.Add(new BoardEntry(new GameId(id), $"Title {id}", cover));
        }

        var tiers = BoardOperations.DefaultTiers();
        var placements = ranked.ToImmutableDictionary(r => tiers[r.Tier].Id, r => r.Items.Select(i => new BoardEntryKey(new GameId(i))).ToImmutableArray());
        return new BoardState(BoardId.New(), CollectionId.New(), "My ranking", tiers, entries.ToImmutable(), placements);
    }

    private async Task<CollectionState> CollectionAsync(int count, int[] include, int[]? missingCover = null)
    {
        var snapshot = new SourceSnapshot(SnapshotId.New(), Context, [.. Enumerable.Range(1,count).Select(i =>
            new SourceOccurrence(new ReplayGame(i-1,(uint)i,false,false,null,null), $"Title {i}",true))], count,false,false);
        var collection = CollectionOperations.SetAllIncluded(CollectionOperations.Create(CollectionId.New(), "Summer 2025", snapshot), included: false);
        collection = CollectionOperations.SetIncluded(collection, include.Select(i => new GameId(i)).ToList(), true);
        foreach (var entry in collection.Entries.ToList())
        {
            if (missingCover?.Contains((int)entry.Item.SteamId!.Value) == true)
            {
                continue;
            }

            var asset = await InstallCoverAsync((int)entry.Item.SteamId!.Value);
            Assert.True(CollectionOperations.TryAttachDownloadedCover(collection, entry.Item, new CoverProvenance(entry.AcceptedOccurrence, asset.Hash), out collection));
        }

        return collection;
    }
}
