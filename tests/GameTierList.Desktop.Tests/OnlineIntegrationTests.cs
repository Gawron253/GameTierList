using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GameTierList.Core;
using GameTierList.Infrastructure;
using GameTierList.Infrastructure.Data;
using Xunit;

namespace GameTierList.Desktop.Tests;

public sealed partial class ReplayWindowTests
{
    private static byte[] Portrait(bool jpeg, int width = 600, int height = 900)
    {
        byte[] rgb = new byte[width * height * 3];
        for (int i = 0; i < rgb.Length; i += 3)
        {
            rgb[i] = 45;
            rgb[i + 1] = 190;
            rgb[i + 2] = 90;
        }
        BitmapEncoder encoder = jpeg ? new JpegBitmapEncoder() : new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(width, height, 96, 96, PixelFormats.Rgb24, null, rgb, width * 3)));
        using var buffer = new MemoryStream();
        encoder.Save(buffer);
        return buffer.ToArray();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task OnlineDecoderRejectsLandscapeAndChecksActualPortraitPixels(bool jpeg) => OnDispatcher(async () =>
    {
        var landscape = Artwork(80, jpeg);
        var portrait = Portrait(jpeg);
        Assert.Throws<InvalidDataException>(() => CoverImages.DecodeOnline(landscape));
        Assert.Throws<InvalidDataException>(() => CoverImages.DecodeOnline(portrait[..^5]));
        var image = await Task.Run(() => CoverImages.DecodeOnline(portrait), TestContext.Current.CancellationToken);
        Assert.InRange(image.Pixels[1], 186, 194);
        Assert.Equal(Cover.ByteCount, image.Pixels.Length);
    });

    private sealed class DetailsTransport(byte[] portrait) : HttpMessageHandler
    {
        public List<(string Route, bool Authenticated)> Calls { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            string path = request.RequestUri!.AbsolutePath;
            Calls.Add((path, request.Headers.Authorization?.Parameter == FakeKey));
            var response = new HttpResponseMessage();
            switch (path)
            {
                case "/api/v2/games/steam/17":
                    response.Content = new StringContent("""{"success":true,"data":{"id":12,"name":"Rain"}}""", Encoding.UTF8, "application/json");
                    break;
                case "/api/v2/grids/steam/17":
                    response.Content = new StringContent("""
                        {"success":true,"data":[{"id":890,"score":15,"url":"https://cdn2.steamgriddb.com/grid/portrait.png"}]}
                        """, Encoding.UTF8, "application/json");
                    break;
                case "/grid/portrait.png":
                    response.Content = new ByteArrayContent(portrait);
                    response.Content.Headers.ContentType = new("image/png");
                    break;
                default:
                    response.StatusCode = HttpStatusCode.NotFound;
                    break;
            }
            return Task.FromResult(response);
        }
    }

    [Fact]
    public Task OnlineReplayToProviderToOfflineCollectionUsesSeparateExplicitActions() => OnDispatcher(async () =>
    {
        var token = TestContext.Current.CancellationToken;
        var folder = Directory.CreateTempSubdirectory("gtl-integrated-");
        string path = Path.Combine(folder.FullName, "copy.gamerank");
        using var replay = new PendingResponse();
        replay.Response.SetResult(new HttpResponseMessage { Content = new StringContent(Page(), Encoding.UTF8, "text/html") });
        using var transport = new DetailsTransport(Portrait(false));
        var lookup = new OnlineDetails(http => new WikidataNames(http), http => new SteamGridDb(http, CoverImages.DecodeOnline),
            () => transport, new ProviderPacing(TimeProvider.System, TimeSpan.Zero));
        var window = new MainWindow(new ReplayImporter(() => replay, TimeSpan.FromSeconds(5)), _ => Assert.Fail(),
            savePath: () => path, openPath: () => path, confirmDiscard: () => true, online: lookup);
        try
        {
            window.Link.Text = SampleLink;
            await ClickImport(window);
            Click(window.FindDetails);
            window.UseSteamGrid.IsChecked = true;
            window.ApiKey.Password = FakeKey;
            Assert.Empty(transport.Calls);
            await ClickAndWait(window, window.StartLookup);
            Assert.Equal<(string, bool)>([
                ("/api/v2/games/steam/17", true), ("/api/v2/grids/steam/17", true), ("/grid/portrait.png", false),
                ("/api/v2/games/steam/45", true), ("/api/v2/games/steam/68", true), ("/api/v2/games/steam/902", true)
            ], transport.Calls);
            Assert.False(File.Exists(path));
            Click(window.CloseLookup);
            Assert.False(window.CountReview.IsChecked);
            Check(window.CountReview);
            await ClickAndWait(window, window.SaveCollection);
            Click(window.Back);
            window.ApiKey.Clear();
            await ClickAndWait(window, window.OpenCollection);
            Assert.Equal<uint>([902, 17], VisibleIds(window));
            Assert.Equal("Rain", Row(window, 1).Title);
            Assert.Equal(890, Row(window, 1).Cover!.SteamGridId);
            Assert.Equal(190, Row(window, 1).Cover!.Pixels[1]);
            Assert.Equal([SampleLink], replay.Requests);
            Assert.Equal(6, transport.Calls.Count);
            Assert.Equal(4, CollectionStore.Open(path, token).Entries.Length);
        }
        finally
        {
            window.Close();
            folder.Delete(true);
        }
    });
}
