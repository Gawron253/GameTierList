using System.IO;
using System.Windows.Input;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using GameTierList.Application.Session;
using GameTierList.Core;
using GameTierList.Desktop.Services;
using GameTierList.Desktop.ViewModels;
using GameTierList.Infrastructure;

namespace GameTierList.Desktop.Tests;

public sealed partial class GameFlowTests
{
    private sealed class InfoHandler(List<string> requests) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            const string api = "https://api.steampowered.com/IStoreBrowseService/GetItems/v1/?input_json=";
            var url = request.RequestUri!.AbsoluteUri;
            Assert.StartsWith(api, url, StringComparison.Ordinal);
            Assert.Null(request.Headers.Authorization);
            var input = Uri.UnescapeDataString(url[api.Length..]);
            requests.Add(input);
            Assert.Equal(JsonSerializer.Serialize(new
            {
                ids = new[] { new { appid = 1001 } },
                context = new { language = "english", country_code = "US", steam_realm = 1 },
                data_request = new { include_basic_info = true, include_release = true }
            }), input);
            string body = """
                {"response":{"store_items":[{"appid":1001,"success":1,"id":1001,
                 "basic_info":{"short_description":"Guide a small crew across a moonlit archipelago.","developers":[{"name":"Harbour Works"}]},
                 "release":{"steam_release_date":1704067200}}]}}
                """;
            if (requests.Count == 1) body = body.Replace("\"id\":1001", "\"id\":1002", StringComparison.Ordinal);
            if (requests.Count == 3) body = body.Replace("1704067200", "0", StringComparison.Ordinal);
            if (requests.Count == 4) body = body.Replace("Harbour Works", "Updated Studio", StringComparison.Ordinal);
            return Task.FromResult(new HttpResponseMessage { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    [Theory]
    [InlineData(904, 530)]
    [InlineData(1240, 820)]
    public Task GameInformation(int width, int height) => Ui.RunAsync(async () =>
    {
        var root = Directory.CreateTempSubdirectory("gt-info-");
        var dialogs = new FakeDialogs { Answer = true, PromptResult = "Weekend games" };
        var calls = new List<string>();
        var service = new OnlineDetails(_ => throw new NotSupportedException(), _ => throw new NotSupportedException(),
            () => new InfoHandler(calls), new ProviderPacing(TimeProvider.System, TimeSpan.Zero));
        var app = new AppServices(root.FullName, details: service) { Dialogs = dialogs };
        var shell = new ShellViewModel(app) { NewProjectName = "Library" };
        var window = new MainWindow { Width = width, Height = height, DataContext = shell };
        try
        {
            await shell.CreateProjectCommand.ExecuteAsync(null);
            var project = Assert.IsType<ProjectViewModel>(shell.Project);
            var acq = project.Acquisition;
            acq.CreateManualCommand.Execute(null);
            var vm = Assert.IsType<CollectionViewModel>(project.Content);
            void Add(string name, string appId = "")
            {
                vm.NewGameTitle = name;
                vm.NewAppId = appId;
                vm.AddGameCommand.Execute(null);
            }
            Add("Island");
            vm.ShowInfoCommand.Execute(null);
            vm.VisitGameCommand.Execute("db");
            await vm.ReadStoreCommand.ExecuteAsync(null);
            Assert.Empty(dialogs.OpenedUrls);
            Assert.Empty(calls);
            vm.CloseInfoCommand.Execute(null);
            Add("Moonlit Isles", "1001");
            vm.ShowInfoCommand.Execute(null);
            string[] sites = ["store", "db", "wiki", "file"];
            foreach (var destination in sites)
                vm.VisitGameCommand.Execute(destination);
            Assert.Equal(["https://store.steampowered.com/app/1001/", "https://steamdb.info/app/1001/",
                "https://pcgamingwiki.com/api/appid.php?appid=1001" ], dialogs.OpenedUrls.Select(u => u.AbsoluteUri));
            Assert.Empty(calls);
            await vm.ReadStoreCommand.ExecuteAsync(null);
            Assert.Null(vm.Overview);
            await vm.ReadStoreCommand.ExecuteAsync(null);
            Assert.Equal("Harbour Works", vm.Overview!.Developers);
            Assert.Equal(new DateOnly(2024, 1, 1), vm.Overview.SteamRelease);
            vm.CloseInfoCommand.Execute(null);
            CollectionEntry Game() => project.Session.Current.Collection(vm.Id).Entry(new GameId(1001));
            Assert.Null(Game().Info);
            vm.ShowInfoCommand.Execute(null);
            await vm.ReadStoreCommand.ExecuteAsync(null);
            Assert.Null(vm.Overview!.SteamRelease);
            vm.ApplyInfoCommand.Execute(null);
            vm.ShowInfoCommand.Execute(null);
            Assert.True(MainWindow.TryHandleCollectionAccessKey(shell, ModifierKeys.Alt, Key.X, Key.None));
            Assert.True(Game().Included);
            Assert.True(vm.CanReadStore);
            await vm.ReadStoreCommand.ExecuteAsync(null);
            Assert.Equal(new DateOnly(2024, 1, 1), vm.Overview!.SteamRelease);
            Assert.Equal("Harbour Works", vm.Overview.Developers);
            Assert.False(vm.CanReadStore);
            vm.Genres = "Adventure, Strategy";
            vm.Engine = "Lighthouse";
            vm.Hdr = Support.Yes;
            vm.Ultrawide = Support.Partial;
            await RenderAsync(window, "game-info", width, height);
            vm.ApplyInfoCommand.Execute(null);
            var expected = Game();
            Assert.Equal(Support.Partial, expected.Info!.Notes!.Ultrawide);
            Assert.Equal("Harbour Works", expected.Info.Store!.Developers);
            Assert.IsType<SessionResult.Accepted>(project.Session.Undo());
            Assert.Null(Game().Info!.Store!.SteamRelease);
            Assert.Null(Game().Info!.Notes);
            Assert.IsType<SessionResult.Accepted>(project.Session.Redo());
            vm.ShowInfoCommand.Execute(null);
            await vm.ReadStoreCommand.ExecuteAsync(null);
            Assert.Equal(4, calls.Count);
            vm.CloseInfoCommand.Execute(null);
            Assert.True(await shell.CloseProjectAsync());
            await shell.OpenProjectCommand.ExecuteAsync("Library");
            Assert.Equal(expected, shell.Project!.Session.Current.Collection(vm.Id).Entry(expected.Item));
            Assert.Equal(4, calls.Count);
        }
        finally
        {
            if (shell.Project != null) await shell.CloseProjectAsync();
            window.DataContext = null;
            window.Close();
            app.Dispose();
            root.Delete(true);
        }
    });


    [Fact]
    public Task GameInformationSurvivesCoverCompletion() => Ui.RunAsync(async () =>
    {
        var root = Directory.CreateTempSubdirectory("gt-lookup-info-");
        var catalog = new Catalog { Hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously) };
        var app = new AppServices(root.FullName, details: catalog)
        {
            Dialogs = new FakeDialogs { Answer = true, PromptResult = "Weekend" }
        };
        var shell = new ShellViewModel(app) { NewProjectName = "Library" };
        try
        {
            await shell.CreateProjectCommand.ExecuteAsync(null);
            var project = Assert.IsType<ProjectViewModel>(shell.Project);
            project.Acquisition.CreateManualCommand.Execute(null);
            var vm = Assert.IsType<CollectionViewModel>(project.Content);
            vm.NewGameTitle = "North Star";
            vm.NewAppId = "1001";
            vm.AddGameCommand.Execute(null);
            var lookup = vm.FetchDetailsCommand.ExecuteAsync(null);
            Assert.False(lookup.IsCompleted);
            vm.ShowInfoCommand.Execute(null);
            vm.Genres = "Exploration";
            catalog.Hold.SetResult();
            await lookup;
            Assert.True(vm.InfoOpen);
            vm.ApplyInfoCommand.Execute(null);
            var saved = Assert.Single(project.Session.Current.Collection(vm.Id).Entries);
            Assert.NotNull(saved.Cover);
            Assert.Equal("Exploration", saved.Info!.Notes!.Genres);
            Assert.True(saved.Included);
        }
        finally
        {
            catalog.Hold.TrySetResult();
            if (shell.Project != null) await shell.CloseProjectAsync();
            app.Dispose();
            root.Delete(true);
        }
    });
}
