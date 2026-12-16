using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using GameTierList.Core;
using GameTierList.Infrastructure;
using GameTierList.Infrastructure.Data;
using Xunit;

namespace GameTierList.Desktop.Tests;

public sealed partial class ReplayWindowTests
{
    private sealed class SteamTransport(byte[] portrait) : HttpMessageHandler
    {
        public List<Uri> Calls { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            Assert.Null(request.Headers.Authorization);
            Assert.Null(request.Headers.Referrer);
            Assert.False(request.Headers.Contains("Cookie"));
            Assert.DoesNotContain(FakeKey, request.ToString(), StringComparison.Ordinal);
            var uri = request.RequestUri!;
            Calls.Add(uri);
            if (uri.Host == "api.steampowered.com")
            {
                const string response = """
                    {"response":{"store_items":[
                        {"appid":17,"success":1,"name":"Lantern","assets":{"library_capsule":"small.png","asset_url_format":"steam/apps/17/${FILENAME}"}},
                        {"appid":902,"success":1,"name":"Harbor"},
                        {"appid":68,"success":15}
                    ]}}
                    """;
                return Task.FromResult(new HttpResponseMessage { Content = new StringContent(response, Encoding.UTF8, "application/json") });
            }
            Assert.Equal("https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/17/small.png", uri.AbsoluteUri);
            var body = new ByteArrayContent(portrait);
            body.Headers.ContentType = new("image/png");
            return Task.FromResult(new HttpResponseMessage { Content = body });
        }
    }

    [Theory]
    [InlineData(904, 530)]
    [InlineData(1044, 666)]
    public Task OnlineSteamUsesOnlyExplicitLookupAndReopensInAFreshProjectWindow(int width, int height) => OnDispatcher(async () =>
    {
        var root = Directory.CreateTempSubdirectory("gt-steam-");
        var token = TestContext.Current.CancellationToken;
        var file = Path.Combine(root.FullName, "page.html");
        string data = Path.Combine(root.FullName, "data");
        using var fake = new SteamTransport(Portrait(false, 300, 450));
        var lookup = new OnlineDetails(_ => throw new InvalidOperationException(), _ => throw new InvalidOperationException(),
            () => fake, new(TimeProvider.System, TimeSpan.Zero), CoverImages.DecodeSteam);
        var window = WorkspaceWindow(data, online: lookup);
        try
        {
            await EnterProject(window);
            Click(window.NewCollection);
            await File.WriteAllTextAsync(file, Page(), token);
            await window.PreviewFileAsync(file, 2026, null);
            Check(window.CountReview);
            Click(window.SaveCollection);
            await window.Session!.FlushAsync();
            Click(window.FindDetails);
            await RenderAsync(window, $"steam-start-{width}", width, height);
            Assert.True(window.UseSteam.IsChecked);
            Assert.False(Shown(window.KeySetup));
            Assert.Empty(fake.Calls);
            window.ApiKey.Password = FakeKey;
            await ClickAndWait(window, window.StartLookup);
            Assert.Equal(2, fake.Calls.Count);
            Assert.Equal("api.steampowered.com", fake.Calls[0].Host);
            Assert.Contains("2 names and 3 covers", window.LookupScope.Text, StringComparison.Ordinal);
            Assert.Contains("Added 2 names and 1 cover", window.LookupStatus.Text, StringComparison.Ordinal);
            Assert.True(window.UseSteam.IsChecked);
            await RenderAsync(window, $"steam-partial-{width}", width, height);
            Click(window.CloseLookup);
            Assert.Equal("Lantern", Row(window, 2).Title);
            var saved = Row(window, 2).Cover;
            Assert.NotNull(saved);
            Assert.Equal(190, saved.Pixels[1]);
            Click(window.UndoEdit);
            Assert.Null(Row(window, 2).Cover);
            Click(window.RedoEdit);
            Assert.True(await window.CloseCurrentAsync());
            window.Close();
            File.Delete(file);
            string database = Path.Combine(data, "projects", "My games", "project.sqlite");
            string stored = Encoding.Latin1.GetString(await File.ReadAllBytesAsync(database, token));
            string[] forbidden = [FakeKey, "steamstatic.com", "store_items", "valve-ssr-data"];
            foreach (var text in forbidden)
                Assert.DoesNotContain(text, stored, StringComparison.Ordinal);
            window = WorkspaceWindow(data, online: lookup);
            await EnterProject(window, false);
            Assert.Equal<uint>([902,45,17,68], VisibleIds(window));
            Assert.Equal("Lantern", Row(window, 2).Title);
            Assert.Equal(saved, Row(window, 2).Cover);
            Assert.False(Row(window, 1).Included);
            Click(window.FindDetails);
            Assert.Contains("3 Steam AppIDs", window.LookupScope.Text, StringComparison.Ordinal);
            Assert.Equal("", window.ApiKey.Password);
            Assert.False(Shown(window.KeySetup));
            Assert.Equal(2, fake.Calls.Count);
            Click(window.CloseLookup);
        }
        finally { await FinishWindow(window); root.Delete(true); }
    });

    [Fact]
    public Task OnlineSteamDecoderKeepsGridSizesStrict() => OnDispatcher(() =>
    {
        Assert.Throws<InvalidDataException>(() => CoverImages.DecodeSteam(Portrait(true, 450, 300)));
        Assert.Throws<InvalidDataException>(() => CoverImages.DecodeSteam(Portrait(false, 200, 300)));
        Assert.Throws<InvalidDataException>(() => CoverImages.DecodeOnline(Portrait(false, 300, 450)));
        Assert.Equal(Cover.ByteCount, CoverImages.DecodeSteam(Portrait(true)).Pixels.Length);
        return Task.CompletedTask;
    });
}
