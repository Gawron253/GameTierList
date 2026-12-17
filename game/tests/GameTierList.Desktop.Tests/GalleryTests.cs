using System.IO;
using System.Windows.Controls;
using GameTierList.Application.Session;
using GameTierList.Core;
using GameTierList.Desktop.Services;
using GameTierList.Desktop.ViewModels;
using GameTierList.Infrastructure;
using GameTierList.Infrastructure.Archives;
using GameTierList.Infrastructure.Storage;

namespace GameTierList.Desktop.Tests;

public sealed partial class GameFlowTests
{
    [Theory]
    [InlineData(904, 530)]
    [InlineData(1240, 820)]
    public Task GalleryChoicesAndRestore(int width, int height) => Ui.RunAsync(async () =>
    {
        var root = Directory.CreateTempSubdirectory("gt-art-");
        var dialogs = new FakeDialogs { Answer = true };
        var catalog = new Catalog();
        var app = new AppServices(root.FullName, new ReplayImporter(() => new PageHandler(), TimeSpan.FromSeconds(5)), catalog)
            { Dialogs = dialogs };
        var shell = new ShellViewModel(app) { NewProjectName = "Library" };
        var window = new MainWindow { Width = width, Height = height, DataContext = shell };
        try
        {
            await shell.CreateProjectCommand.ExecuteAsync(null);
            var project = Assert.IsType<ProjectViewModel>(shell.Project);
            var acq = project.Acquisition;
            acq.Link = "https://s.team/y26/synthetic";
            await acq.FetchCommand.ExecuteAsync(null);
            acq.CreateCommand.Execute(null);
            var vm = Assert.IsType<CollectionViewModel>(project.Content);
            vm.SelectedEntry = vm.Entries[0];
            var id = vm.SelectedEntry.Item;
            CollectionEntry Current() => project.Session.Current.Collection(vm.Id).Entry(id);
            vm.ChooseCoverCommand.Execute(null);
            Assert.True(vm.CanFindPortraits);
            Assert.Equal(0, catalog.Calls);
            vm.GalleryProvider = 1;
            await vm.FindPortraitsCommand.ExecuteAsync(null);
            Assert.Empty(vm.Choices);
            Assert.Contains("key", vm.GalleryMessage, StringComparison.OrdinalIgnoreCase);
            catalog.Hold = new();
            var late = vm.FindPortraitsCommand.ExecuteAsync(new PasswordBox { Password = "synthetic" });
            vm.CloseGalleryCommand.Execute(null);
            catalog.Hold.SetResult();
            await late;
            Assert.Empty(vm.Choices);
            Assert.Null(Current().Cover);
            catalog.Hold = new();
            vm.ChooseCoverCommand.Execute(null);
            late = vm.FindPortraitsCommand.ExecuteAsync(null);
            vm.SelectedEntry.Status = GameStatus.Playing;
            catalog.Hold.SetResult();
            await late;
            Assert.Empty(vm.Choices);
            Assert.Null(Current().Cover);
            catalog.Hold = null;
            vm.CloseGalleryCommand.Execute(null);
            vm.ChooseCoverCommand.Execute(null);
            vm.GalleryProvider = 1;
            var key = new PasswordBox { Password = "synthetic" };
            await vm.FindPortraitsCommand.ExecuteAsync(key);
            Assert.Empty(key.Password);
            Assert.Equal(3, vm.Choices.Count);
            vm.Choice = vm.Choices[1];
            Assert.Null(Current().Cover);
            await RenderAsync(window, "cover-choices", width, height);
            await vm.ApplyPortraitCommand.ExecuteAsync(null);
            var original = Assert.IsType<CoverProvenance>(Current().Cover);
            Assert.Equal(82, original.GridId);
            vm.NewBoardName = "Pinned";
            await vm.CreateBoardCommand.ExecuteAsync(null);
            var board = Assert.IsType<BoardViewModel>(project.Content);
            var pinned = project.Session.Current.Board(board.Id);
            Assert.Equal(original.Asset, pinned.Entries[0].PinnedCover);
            project.ShowCollection(vm.Id);
            vm.SelectedEntry = vm.Entries[0];
            vm.ChooseCoverCommand.Execute(null);
            int before = catalog.Calls;
            await vm.FindPortraitsCommand.ExecuteAsync(null);
            Assert.Equal(before, catalog.Calls);
            var file = Path.Combine(root.FullName, "local.jpg");
            await File.WriteAllBytesAsync(file, DesktopHarness.Jpeg(45));
            await vm.PreviewFileAsync(file);
            Assert.Single(vm.Choices);
            vm.CloseGalleryCommand.Execute(null);
            Assert.Equal(original, Current().Cover);
            vm.ChooseCoverCommand.Execute(null);
            await vm.PreviewFileAsync(file);
            await vm.ApplyPortraitCommand.ExecuteAsync(null);
            var replacement = Current();
            Assert.Equal(original, replacement.Original);
            Assert.NotEqual(original.Asset, replacement.Cover!.Asset);
            Assert.Equal("Local image", replacement.Cover.Credit);
            Assert.IsType<SessionResult.Accepted>(project.Session.Undo());
            Assert.Equal(original, Current().Cover);
            Assert.IsType<SessionResult.Accepted>(project.Session.Redo());
            Assert.Equal(replacement, Current());
            Assert.Same(pinned, project.Session.Current.Board(board.Id));
            dialogs.SaveFile = Path.Combine(root.FullName, "copy.gamerankx");
            await project.ExportProjectCommand.ExecuteAsync(null);
            var clone = Path.Combine(root.FullName, "clone");
            await ProjectArchiveImporter.ImportAsync(dialogs.SaveFile, clone, ArchiveLimits.Default, CancellationToken.None);
            await using (var store = await SqliteProjectStore.OpenAsync(clone, CancellationToken.None))
            {
                var copy = ProjectState.FromData(await store.LoadAsync(CancellationToken.None));
                Assert.Equal(replacement, copy.Collection(vm.Id).Entry(id));
            }
            Assert.True(await shell.CloseProjectAsync());
            await shell.OpenProjectCommand.ExecuteAsync("Library");
            project = Assert.IsType<ProjectViewModel>(shell.Project);
            vm = Assert.IsType<CollectionViewModel>(project.Content);
            Assert.Equal(replacement, Current());
            vm.SelectedEntry = vm.Entries[0];
            vm.ChooseCoverCommand.Execute(null);
            await vm.RestorePortraitCommand.ExecuteAsync(null);
            Assert.Equal(original, Current().Cover);
            Assert.Equal(before, catalog.Calls);
            vm.ChooseCoverCommand.Execute(null);
            vm.SetAsideCommand.Execute(null);
            Assert.Null(Current().Cover);
            Assert.Equal(original, Current().Original);
            vm.ChooseCoverCommand.Execute(null);
            await vm.FindPortraitsCommand.ExecuteAsync(null);
            await vm.ApplyPortraitCommand.ExecuteAsync(null);
            Assert.True(Current().Cover!.Steam);
            Assert.Equal(original, Current().Original);
            Assert.Equal(original.Asset, project.Session.Current.Board(board.Id).Entries[0].PinnedCover);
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
}
