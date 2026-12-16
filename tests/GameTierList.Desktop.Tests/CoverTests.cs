using System.Buffers.Binary;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GameTierList.Core;
using GameTierList.Infrastructure;
using GameTierList.Infrastructure.Data;
using Xunit;

namespace GameTierList.Desktop.Tests;

public sealed partial class ReplayWindowTests
{
    // Geometric synthetic pixels only. The outer strips of this wide image
    // must disappear from the 2:3 center crop.
    private static byte[] Artwork(byte red, bool jpeg = false)
    {
        const int width = 300, height = 180;
        byte[] rgb = new byte[width * height * 3];
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            int offset = (y * width + x) * 3;
            rgb[offset] = x is > 80 and < 220 ? red : (byte)0;
            rgb[offset + 1] = (byte)(y + 22);
            rgb[offset + 2] = (byte)(x + y < 250 ? 210 : 45);
        }
        var image = BitmapSource.Create(width, height, 96, 96, PixelFormats.Rgb24, null, rgb, width * 3);
        BitmapEncoder encoder = jpeg ? new JpegBitmapEncoder() : new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var buffer = new MemoryStream();
        encoder.Save(buffer);
        return buffer.ToArray();
    }

    [Fact]
    public Task CoversCheckSizeFormatAndCropBeforeCachingFrozenPixels() => OnDispatcher(async () =>
    {
        var png = Artwork(180);
        var jpeg = Artwork(40, jpeg: true);
        var image = await Task.Run(() => CoverImages.Decode(png), TestContext.Current.CancellationToken);
        Assert.Equal(180, image.Pixels[0]);
        Assert.Equal(180, image.Pixels[^3]);
        Assert.Equal(200 * 300 * 3, image.Pixels.Length);
        Assert.InRange(CoverImages.Decode(jpeg).Pixels[0], 30, 50);
        var converter = new CoverConverter();
        object? Convert(Cover cover) => converter.Convert(cover, typeof(ImageSource), null!, System.Globalization.CultureInfo.InvariantCulture);
        var bitmap = Assert.IsAssignableFrom<BitmapSource>(Convert(image));
        Assert.True(bitmap.IsFrozen);
        Assert.Equal(200, bitmap.PixelWidth);
        Assert.Equal(300, bitmap.PixelHeight);
        Assert.Same(bitmap, Convert(image));
        Assert.NotSame(bitmap, Convert(CoverImages.Decode(jpeg)));
        Assert.Throws<InvalidDataException>(() => CoverImages.Decode(new byte[64]));
        Assert.Throws<InvalidDataException>(() => CoverImages.Decode(jpeg[..^4]));
        Assert.Throws<InvalidDataException>(() => CoverImages.Decode(png[..^3]));
        BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(16), 8193);
        Assert.Throws<InvalidDataException>(() => CoverImages.Decode(png));
        BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(16), 6000);
        BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(20), 6000);
        Assert.Throws<InvalidDataException>(() => CoverImages.Decode(png));
    });

    [Fact]
    public Task CoversFollowIdentityThroughVirtualizedScrollingAndSorting() => OnDispatcher(async () =>
    {
        var token = TestContext.Current.CancellationToken;
        var folder = Directory.CreateTempSubdirectory("gtl-scroll-");
        string path = Path.Combine(folder.FullName, "scroll.gamerank");
        var source = LongList();
        var a = CoverImages.Decode(Artwork(45));
        var b = CoverImages.Decode(Artwork(190));
        var entries = source.Entries.Select((e, i) => e with { Cover = (i % 3) switch { 0 => a, 1 => b, _ => null } });
        new CollectionStore().SaveNew(path, source with { Entries = [.. entries] }, token);
        var window = new MainWindow(new ReplayImporter(), _ => Assert.Fail(), openPath: () => path);
        try
        {
            await ClickAndWait(window, window.OpenCollection);
            await RenderAsync(window, "cover-scroll", 904, 530);
            int[] targets = [0, 129, 25, 113, 1, 100, 0];
            foreach (int index in targets)
            {
                if (index == 113)
                {
                    Click(SortButton(window.TitleColumn));
                    // Finish the sort's queued scroll to the first result before scrolling again.
                    await RenderAsync(window, "cover-sort", 904, 530);
                    Assert.Equal(1001u, Row(window, 0).AppId);
                }
                await ScrollTo(window, index);
                var control = CellControl<Image>(window, window.TitleColumn, index);
                var row = Row(window, index);
                int kind = row.Source.SourceOrdinal % 3;
                if (kind == 2) Assert.Null(control.Source);
                else
                {
                    var bitmap = Assert.IsAssignableFrom<BitmapSource>(control.Source);
                    byte[] pixels = new byte[Cover.ByteCount];
                    bitmap.CopyPixels(pixels, Cover.Width * 3, 0);
                    Assert.Equal(kind == 0 ? 45 : 190, pixels[0]);
                }
            }
        }
        finally
        {
            window.Close();
            folder.Delete(true);
        }
    });

    [Theory]
    [InlineData(904, 530)]
    [InlineData(1044, 666)]
    public Task CoversFillMissingRetryUndoAndReopenWithoutOriginals(int width, int height) => OnDispatcher(async () =>
    {
        var token = TestContext.Current.CancellationToken;
        var folder = Directory.CreateTempSubdirectory("gtl-pictures-");
        var library = folder.CreateSubdirectory("library");
        var cache = library.CreateSubdirectory("appcache/librarycache");
        var manifests = library.CreateSubdirectory("steamapps");
        string path = Path.Combine(folder.FullName, "sample.html");
        string copy = Path.Combine(folder.FullName, "offline.gamerank");
        string picked = Path.Combine(library.FullName, "chosen.png");
        string? choose = null;
        var window = new MainWindow(new ReplayImporter(() => throw new InvalidOperationException(), TimeSpan.FromSeconds(1)),
            _ => Assert.Fail(), savePath: () => copy, openPath: () => copy, confirmDiscard: () => true,
            chooseFolder: () => library.FullName, chooseCover: () => choose);
        try
        {
            foreach (var (id, name) in new[] { (902, "Skyline"), (45, "Skyline"), (17, "Summer Lake") })
                await File.WriteAllTextAsync(Path.Combine(manifests.FullName, $"appmanifest_{id}.acf"),
                    $"\"AppState\" {{ \"appid\" \"{id}\" \"name\" \"{name}\" }}", token);
            string Cached(int id) => Path.Combine(cache.CreateSubdirectory(id.ToString(System.Globalization.CultureInfo.InvariantCulture)).FullName, "library_600x900.jpg");
            await File.WriteAllBytesAsync(Cached(902), Artwork(190, jpeg: true), token);
            await File.WriteAllBytesAsync(Cached(45), Artwork(48, jpeg: true), token);
            await File.WriteAllBytesAsync(Cached(17), [1, 2, 3], token);
            await File.WriteAllTextAsync(path, Page(), token);
            await window.PreviewFileAsync(path, 2026, null);
            Check(window.CountReview);
            window.Search.Text = "902";
            var pending = ClickAndWait(window, window.FindDetails);
            Assert.False(window.Back.IsEnabled);
            Assert.False(window.SaveCollection.IsEnabled);
            Click(window.Cancel);
            await pending;
            Assert.False(window.UndoEdit.IsEnabled);
            Assert.Null(Row(window, 0).Cover);
            await ClickAndWait(window, window.FindDetails);
            Assert.Equal("Skyline", Row(window, 0).Title);
            Click(window.ResetView);
            Assert.Equal<uint>([902, 45, 17, 68], VisibleIds(window));
            Assert.Equal(["Skyline", "Skyline", "Summer Lake", "Steam App 68"], window.Games.Items.Cast<MainWindow.PreviewRow>().Select(r => r.Title));
            Assert.Equal<bool?>([true, false, true, false], window.Games.Items.Cast<MainWindow.PreviewRow>().Select(r => r.Included));
            Assert.NotNull(Row(window, 1).Cover);
            Assert.Null(Row(window, 2).Cover);
            Click(window.UndoEdit);
            Assert.Null(Row(window, 1).Cover);
            Assert.Equal("Steam App 902", Row(window, 0).Title);
            Click(window.RedoEdit);
            await RenderAsync(window, $"details-{width}", width, height);
            Button Picker() => CellControl<Button>(window, window.TitleColumn, 2);
            Click(Picker()); // cancelled picker
            Assert.Null(Row(window, 2).Cover);
            choose = picked;
            await File.WriteAllBytesAsync(picked, [1, 2, 3], token);
            await ClickAndWait(window, Picker());
            Assert.Contains("PNG", window.DetailStatus.Text, StringComparison.Ordinal);
            Assert.Null(Row(window, 2).Cover);
            await File.WriteAllBytesAsync(picked, Artwork(100), token);
            await ClickAndWait(window, Picker());
            var selected = Row(window, 2).Cover;
            Assert.NotNull(selected);
            Assert.Equal(100, selected.Pixels[0]);
            Assert.Equal(Visibility.Visible, window.RemoveCover.Visibility);
            Click(window.RemoveCover);
            Assert.Null(Row(window, 2).Cover);
            Click(window.UndoEdit);
            Assert.Same(selected, Row(window, 2).Cover);
            await File.WriteAllBytesAsync(Cached(17), Artwork(255, jpeg: true), token);
            await File.WriteAllBytesAsync(Cached(68), Artwork(30, jpeg: true), token);
            await ClickAndWait(window, window.FindDetails);
            Assert.Same(selected, Row(window, 2).Cover);
            Assert.NotNull(Row(window, 3).Cover);
            Assert.False(File.Exists(copy));
            await RenderAsync(window, $"covers-{width}", width, height);
            var expected = window.Games.Items.Cast<MainWindow.PreviewRow>().Select(r => (r.GameId, r.Cover, r.Title, r.Included)).ToArray();
            await ClickAndWait(window, window.SaveCollection);
            Click(window.Back);
            library.Delete(true);
            File.Delete(path);
            await ClickAndWait(window, window.OpenCollection);
            Assert.Equal(Visibility.Collapsed, window.DetailTools.Visibility);
            Assert.Equal<uint>([902, 17], VisibleIds(window));
            Assert.Equal(selected, Row(window, 1).Cover);
            await RenderAsync(window, $"offline-covers-{width}", width, height);
            Click(window.EditCopy);
            Assert.Equal(expected, window.Games.Items.Cast<MainWindow.PreviewRow>().Select(r => (r.GameId, r.Cover, r.Title, r.Included)));
            Assert.False(window.UndoEdit.IsEnabled);
            Assert.Equal(4, CollectionStore.Open(copy, token).Entries.Length);
        }
        finally
        {
            window.Close();
            folder.Delete(true);
        }
    });
}
