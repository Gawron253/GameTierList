using System.IO;
using System.Net.Http;
using GameTierList.Desktop.Services;
using GameTierList.Desktop.ViewModels;
using GameTierList.Infrastructure;

namespace GameTierList.Desktop.Tests;

public sealed partial class GameFlowTests
{
    private sealed class BrokenHandler(bool stall) : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            if (stall) await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new HttpRequestException("https://s.team/y26/synthetic");
        }
    }

    [Theory]
    [InlineData(true, "did not answer in time")]
    [InlineData(false, "your connection")]
    public Task FailedImportKeepsTheLinkAndSaysWhatToDo(bool stall, string expected) => Ui.RunAsync(async () =>
    {
        const string Link = "https://s.team/y26/synthetic";
        var root = Directory.CreateTempSubdirectory("gt-import-");
        using var handler = new BrokenHandler(stall);
        var app = new AppServices(root.FullName, new ReplayImporter(() => handler, TimeSpan.FromMilliseconds(200)), new Catalog())
            { Dialogs = new FakeDialogs() };
        var shell = new ShellViewModel(app) { NewProjectName = "Arcade" };
        try
        {
            await shell.CreateProjectCommand.ExecuteAsync(null);
            var review = Assert.IsType<ProjectViewModel>(shell.Project).Acquisition;
            review.Link = Link;
            await review.FetchCommand.ExecuteAsync(null);

            Assert.False(review.HasPreview);
            Assert.Contains(expected, review.Failure, StringComparison.Ordinal);
            Assert.DoesNotContain("s.team", review.Failure, StringComparison.Ordinal);
            Assert.Equal(Link, review.Link);
            Assert.True(review.FetchCommand.CanExecute(null));
            Assert.Equal(1, handler.Calls);
        }
        finally
        {
            if (shell.Project != null) await shell.CloseProjectAsync();
            app.Dispose();
            root.Delete(true);
        }
    });
}
