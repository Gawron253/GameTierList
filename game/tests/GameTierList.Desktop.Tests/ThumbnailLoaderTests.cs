using System.IO;
using System.Security.Cryptography;
using GameTierList.Core;
using GameTierList.Desktop.Services;
using GameTierList.Infrastructure.Assets;
using SkiaSharp;

namespace GameTierList.Desktop.Tests;

public sealed class ThumbnailLoaderTests
{
    [Fact]
    public async Task ClosingWaitsForACoverThatIsBeingRead()
    {
        // Large enough that the first thumbnail is still being made when the loader closes.
        using var bitmap = new SKBitmap(4000, 6000);
        bitmap.Erase(SKColors.SteelBlue);
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        var bytes = data.ToArray();
        var asset = new AssetRecord(new AssetHash(Convert.ToHexStringLower(SHA256.HashData(bytes))), AssetFormat.Png, 4000, 6000, bytes.Length);

        var root = Directory.CreateTempSubdirectory("gt-thumbnail-");
        var store = new AssetStore(root.FullName);
        await store.InstallAsync(bytes, asset, TestContext.Current.CancellationToken);
        var loader = new ThumbnailLoader(new ThumbnailCache(root.FullName, store));
        using var lifetime = new CancellationTokenSource();
        var load = loader.LoadAsync(asset, lifetime.Token);
        await Task.Delay(10, TestContext.Current.CancellationToken);

        await lifetime.CancelAsync();
        await loader.DisposeAsync();

        root.Delete(true);
        Assert.False(root.Exists);
        // A load past its last cancellation point may still finish. A new one must not start.
        await Record.ExceptionAsync(() => load);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => loader.LoadAsync(asset, ThumbnailLoader.LargePixelHeight, lifetime.Token));
    }
}
