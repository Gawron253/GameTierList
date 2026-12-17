using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using GameTierList.Application.Assets;
using GameTierList.Core;
using GameTierList.Desktop.Services;
using GameTierList.Desktop.ViewModels;
using GameTierList.Infrastructure;
using SkiaSharp;

namespace GameTierList.Desktop.Tests;

public sealed class SteamLookupFlowTests
{
    private sealed class SteamResponses(List<string> requests) : HttpMessageHandler
    {
        private const string Api = "https://api.steampowered.com/IStoreBrowseService/GetItems/v1/?input_json=";
        private const string Cdn = "https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/";

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Null(request.Headers.Authorization);
            Assert.Null(request.Headers.Referrer);
            Assert.False(request.Headers.Contains("Cookie"));
            Assert.Null(request.Content);
            string url = request.RequestUri!.AbsoluteUri;
            int index = requests.Count;
            requests.Add(url);
            if (index is 0 or 4)
            {
                Assert.StartsWith(Api, url, StringComparison.Ordinal);
                int[] ids = index == 0 ? [1001, 1002, 1003, 1004, 1005] : [1002, 1003, 1005];
                var expected = new
                {
                    ids = ids.Select(appid => new { appid }),
                    context = new { language = "english", country_code = "US", steam_realm = 1 },
                    data_request = new { include_assets = true }
                };
                Assert.Equal(JsonSerializer.Serialize(expected), Uri.UnescapeDataString(url[Api.Length..]));
                var titleOnly = new { appid = 1002, success = 1, name = "Meadow" };
                var artOnly = new { appid = 1003, success = 1, assets = new
                    { asset_url_format = "steam/apps/1003/${FILENAME}", library_capsule = "small.png" } };
                object[] items = index == 0 ?
                [
                    new { appid = 1004, success = 1, name = "Ignore this name", assets = new
                        { asset_url_format = "steam/apps/1004/${FILENAME}", library_capsule_2x = "manual.png" } },
                    artOnly, titleOnly,
                    new { appid = 1001, success = 1, name = "Ocean", assets = new
                        { asset_url_format = "steam/apps/1001/${FILENAME}", library_capsule_2x = "large.png" } },
                    new { appid = 1005, success = 15 }
                ] : [artOnly, titleOnly, new { appid = 1005, id = 1006, success = 1, name = "Wrong game" }];
                var response = JsonSerializer.Serialize(new { response = new { store_items = items } });
                return Task.FromResult(new HttpResponseMessage { Content = new StringContent(response, Encoding.UTF8, "application/json") });
            }

            var (path, width, color) = index switch
            {
                1 => ("1001/large.png", 600, SKColors.Blue),
                2 => ("1003/small.png", 300, SKColors.Green),
                3 => ("1004/manual.png", 600, SKColors.Red),
                _ => throw new Xunit.Sdk.XunitException("Unexpected network request")
            };
            Assert.Equal(Cdn + path, url);
            using var bitmap = new SKBitmap(width, width * 3 / 2);
            bitmap.Erase(color);
            using var image = SKImage.FromBitmap(bitmap);
            using var bytes = image.Encode(SKEncodedImageFormat.Png, 100);
            var content = new ByteArrayContent(bytes.ToArray());
            content.Headers.ContentType = new("image/png");
            return Task.FromResult(new HttpResponseMessage { Content = content });
        }
    }

    [Fact]
    public Task SteamLookupThroughCollectionPersistsIndependentNamesAndPortraits() => Ui.RunAsync(async () =>
    {
        var root = Directory.CreateTempSubdirectory("gt-store-");
        var calls = new List<string>();
        var service = new OnlineDetails(_ => throw new NotSupportedException(), _ => throw new NotSupportedException(),
            () => new SteamResponses(calls), new ProviderPacing(TimeProvider.System, TimeSpan.Zero), CoverImages.DecodeSteam);
        var app = new AppServices(root.FullName, new ReplayImporter(() => throw new NotSupportedException(), TimeSpan.FromSeconds(1)), service)
            { Dialogs = new FakeDialogs() };
        var shell = new ShellViewModel(app) { NewProjectName = "Local" };
        try
        {
            await shell.CreateProjectCommand.ExecuteAsync(null);
            var project = Assert.IsType<ProjectViewModel>(shell.Project);
            var acq = project.Acquisition;
            acq.YearText = "2026";
            var file = Path.Combine(root.FullName, "replay.html");
            await File.WriteAllTextAsync(file, DesktopHarness.Page(5));
            await acq.ReadAsync(file, CancellationToken.None);
            acq.CreateCommand.Execute(null);
            var vm = Assert.IsType<CollectionViewModel>(project.Content);
            vm.Entries[1].Included = false; // Saved but excluded from ranking. Lookup still includes it.
            vm.SelectedEntry = vm.Entries[3];
            vm.TitleOverrideText = "Personal edit";
            vm.SetTitleOverrideCommand.Execute(null);
            Assert.True(vm.MoveEntryTo(vm.Entries[4], 0));
            vm.SearchText = "1001";
            vm.ToggleLookupCommand.Execute(null);
            Assert.Empty(calls);
            await vm.FetchDetailsCommand.ExecuteAsync(null);
            Assert.Equal(4, calls.Count);
            var first = project.Session.Current.Collection(vm.Id);
            Assert.Equal<uint>([1005, 1001, 1002, 1003, 1004], first.Entries.Select(e => e.Item.SteamId!.Value));
            Assert.Equal<uint>([1001, 1002], first.Entries.Where(e => e.LookupTitle != null).Select(e => e.Item.SteamId!.Value));
            Assert.Equal<uint>([1001, 1003, 1004], first.Entries.Where(e => e.Cover != null).Select(e => e.Item.SteamId!.Value));
            Assert.Equal<uint>([1005, 1002, 1003], first.Entries.Where(e => e.Cover == null ||
                (e.LookupTitle == null && e.TitleOverride == null)).Select(e => e.Item.SteamId!.Value));
            Assert.False(first.Entry(new(1002)).Included);
            vm.ToggleLookupCommand.Execute(null);
            Assert.Equal(4, calls.Count);
            await vm.FetchDetailsCommand.ExecuteAsync(null);
            Assert.Equal(5, calls.Count);
            Assert.True(await shell.CloseProjectAsync());
            await shell.OpenProjectCommand.ExecuteAsync("Local");
            var reopened = Assert.IsType<ProjectViewModel>(shell.Project);
            var state = reopened.Session.Current;
            var saved = state.Collection(vm.Id);
            Assert.Equal(first.Entries.ToArray(), saved.Entries.ToArray());
            Assert.Equal<string>(["Steam App 1005", "Ocean", "Meadow", "Steam App 1003", "Personal edit"],
                saved.Entries.Select(e => state.ResolveTitle(saved, e).Text));
            foreach (var e in saved.Entries.Where(e => e.Cover != null))
            {
                var asset = state.Assets[e.Cover!.Asset];
                var store = reopened.Services.Assets;
                Assert.Equal(AssetAvailability.Available, await store.CheckAsync(asset, CancellationToken.None));
                using var portrait = SKBitmap.Decode(store.PathOf(asset));
                Assert.Equal((200, 300), (portrait.Width, portrait.Height));
                var expected = e.Item.SteamId!.Value switch { 1001 => SKColors.Blue, 1003 => SKColors.Green, _ => SKColors.Red };
                Assert.Equal(expected, portrait.GetPixel(100, 150));
            }
            Assert.Equal(5, calls.Count);
        }
        finally
        {
            if (shell.Project != null) await shell.CloseProjectAsync();
            app.Dispose();
            root.Delete(true);
        }
    });
}
