using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using GameTierList.Core;
using GameTierList.Infrastructure;
using GameTierList.Infrastructure.Data;
using Xunit;

namespace GameTierList.Desktop.Tests;

public sealed partial class ReplayWindowTests
{
    private static async Task EnterProject(MainWindow window, bool create = true)
    {
        if (create) window.ProjectName.Text = "My games";
        Click(create ? window.CreateProject : window.OpenProject);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        limit.CancelAfter(TimeSpan.FromSeconds(8));
        while (!window.Picker.IsEnabled) await Task.Delay(10, limit.Token);
        Assert.True(window.Session != null, window.PickerError.Text);
    }

    private static MainWindow WorkspaceWindow(string root, Func<string?>? legacy = null, Func<string?>? chooseRoot = null,
        Func<string, bool>? delete = null, IOnlineDetails? online = null) =>
        new(new ReplayImporter(() => throw new InvalidOperationException(), TimeSpan.FromSeconds(1)), _ => Assert.Fail(),
            savePath: () => throw new InvalidOperationException(), openPath: legacy ?? (() => throw new InvalidOperationException()),
            confirmDiscard: () => true, dataRoot: root, chooseRoot: chooseRoot, confirmDelete: delete ?? (_ => true), online: online);

    private static async Task FinishWindow(MainWindow window)
    {
        if (window.Session is { } session)
        {
            await session.FlushAsync();
            if (session.Status == ProjectStatus.Failed) session.Discard();
            await session.TryCloseAsync();
        }
        window.Close();
    }

    [Theory]
    [InlineData(904, 530)]
    [InlineData(1044, 666)]
    public Task ProjectCreateReviewAutosaveSwitchAndRestart(int width, int height) => OnDispatcher(async () =>
    {
        var root = Directory.CreateTempSubdirectory("gt-workspace-");
        var window = WorkspaceWindow(Path.Combine(root.FullName, "data"));
        var token = TestContext.Current.CancellationToken;
        string file = Path.Combine(root.FullName, "test.html");
        try
        {
            await RenderAsync(window, $"picker-{width}", width, height);
            Assert.True(Shown(window.Picker));
            await EnterProject(window);
            Assert.True(Shown(window.NoCollections));
            await RenderAsync(window, $"empty-project-{width}", width, height);
            for (int year = 2025; year <= 2026; year++)
            {
                Click(window.NewCollection);
                await RenderAsync(window, $"new-collection-{width}", width, height);
                await File.WriteAllTextAsync(file, Page().Replace("2026", year.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal), token);
                await window.PreviewFileAsync(file, year, null);
                Assert.Equal($"Steam Replay {year}", window.CollectionName.Text);
                Assert.False(window.SaveCollection.IsEnabled);
                Assert.Equal("Draft", window.SaveStatus.Text);
                Check(window.CountReview);
                await RenderAsync(window, $"project-review-{width}", width, height);
                if (year == 2025)
                {
                    Click(window.Back);
                    Assert.Empty(window.Session!.Current.Collections);
                    Click(window.NewCollection);
                    await window.PreviewFileAsync(file, year, null);
                    Check(window.CountReview);
                }
                else
                {
                    window.CollectionName.Text = "Steam Replay 2025";
                    Assert.False(window.SaveCollection.IsEnabled);
                    window.CollectionName.Text = "New year";
                }
                Click(window.SaveCollection);
                Assert.False(Shown(window.SaveCollection));
                Assert.False(Shown(window.EditCopy));
                Assert.False(Shown(window.Discard));
                await window.Session!.FlushAsync();
                Assert.Equal("Saved", window.SaveStatus.Text);
                await RenderAsync(window, $"project-edit-{width}", width, height);
                CellControl<TextBox>(window, window.TitleColumn, 0).SetCurrentValue(TextBox.TextProperty, $"Moon {year}");
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                await window.Session.FlushAsync();
                Assert.Equal($"Moon {year}", window.Session.Committed.Collections[^1].Snapshot.Entries[0].Title);
            }
            Click(window.MenuToggle);
            await RenderAsync(window, $"project-sidebar-{width}", width, height);
            Click(window.Earlier);
            window.RenameInput.Text = "Favorites";
            Click(window.RenameCollection);
            window.Collections.SelectedIndex = 1;
            Assert.Equal("Moon 2025", Row(window, 0).Title);
            Click(window.UndoEdit);
            Assert.Equal("Steam App 902", Row(window, 0).Title);
            Click(window.MenuToggle);
            window.Collections.SelectedIndex = 0;
            Assert.Equal("Moon 2026", Row(window, 0).Title);
            Click(window.MenuToggle);
            window.Collections.SelectedIndex = 1;
            Click(window.RedoEdit);
            Assert.Equal("Moon 2025", Row(window, 0).Title);
            Assert.True(await window.CloseCurrentAsync());
            window.Close();
            File.Delete(file);
            window = WorkspaceWindow(Path.Combine(root.FullName, "data"));
            await RenderAsync(window, $"resume-{width}", width, height);
            await EnterProject(window, false);
            Assert.Equal(["Favorites", "Steam Replay 2025"], window.Session!.Current.Collections.Select(c => c.Name));
            Assert.Equal("Moon 2026", Row(window, 0).Title);
            Assert.False(window.UndoEdit.IsEnabled);
            await RenderAsync(window, $"reopened-{width}", width, height);
            Click(window.MenuToggle);
            window.Collections.SelectedIndex = 1;
            Assert.Equal("Moon 2025", Row(window, 0).Title);
            Assert.True(await window.CloseCurrentAsync());
        }
        finally { await FinishWindow(window); root.Delete(true); }
    });

    [Fact]
    public Task ProjectFolderFallbackLegacyPreviewConfirmationAndDelete() => OnDispatcher(async () =>
    {
        var root = Directory.CreateTempSubdirectory("gt-legacy-");
        string path = Path.Combine(root.FullName, "existing.gamerank");
        bool confirm = false;
        var source = LongList();
        new CollectionStore().SaveNew(path, source, TestContext.Current.CancellationToken);
        var bytes = File.ReadAllBytes(path);
        var window = WorkspaceWindow(path, () => path, () => root.FullName, _ => confirm);
        try
        {
            Assert.False(window.CreateProject.IsEnabled);
            Click(window.ChooseRoot);
            await EnterProject(window);
            Click(window.MenuToggle);
            await ClickAndWait(window, window.ImportOld);
            Assert.Empty(window.Session!.Current.Collections);
            Click(window.Back);
            Assert.Empty(window.Session.Current.Collections);
            Click(window.MenuToggle);
            await ClickAndWait(window, window.ImportOld);
            Click(window.SaveCollection);
            await window.Session.FlushAsync();
            Assert.Equal<CollectionEntry>(source.Entries, window.Session.Committed.Collections.Single().Snapshot.Entries);
            Click(window.MenuToggle);
            Click(window.DeleteCollection);
            Assert.Single(window.Session.Current.Collections);
            confirm = true;
            Click(window.DeleteCollection);
            Assert.True(await window.CloseCurrentAsync());
            Assert.Equal(bytes, File.ReadAllBytes(path));
            await EnterProject(window, false);
            Assert.Empty(window.Session!.Current.Collections);
        }
        finally { await FinishWindow(window); root.Delete(true); }
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task ProjectFailedCloseKeepsEditorAndOffersRecovery(bool retry) => OnDispatcher(async () =>
    {
        var root = Directory.CreateTempSubdirectory("gt-recover-");
        var window = WorkspaceWindow(root.FullName);
        try
        {
            await EnterProject(window);
            var project = window.Session!;
            project.BeforeCommit = _ => throw new IOException();
            project.Add("First", LongList());
            Assert.False(await window.CloseCurrentAsync());
            Assert.Same(project, window.Session);
            Assert.True(Shown(window.Recovery));
            Assert.Equal("Save failed", window.SaveStatus.Text);
            Assert.False(window.Workspace.IsEnabled);
            await RenderAsync(window, "recovery-" + retry, 904, 530);
            project.BeforeCommit = null;
            Click(retry ? window.RetryProject : window.DiscardProject);
            await project.FlushAsync();
            Assert.True(await window.CloseCurrentAsync());
            await EnterProject(window, false);
            Assert.Equal(retry ? 1 : 0, window.Session!.Current.Collections.Length);
        }
        finally { await FinishWindow(window); root.Delete(true); }
    });

    [Fact]
    public Task ProjectDirectEditFailureBlocksChangesAndRevertsToCommittedTitle() => OnDispatcher(async () =>
    {
        var root = Directory.CreateTempSubdirectory("gt-rollback-");
        var window = WorkspaceWindow(root.FullName);
        try
        {
            var initial = new Projects(root.FullName).Create("Saved");
            initial.Add("Original", LongList());
            Assert.True(await initial.TryCloseAsync());
            window.Close();
            window = WorkspaceWindow(root.FullName);
            await EnterProject(window, false);
            var project = window.Session!;
            await RenderAsync(window, "project-ready", 904, 530);
            var title = CellControl<TextBox>(window, window.TitleColumn, 0);
            string before = title.Text;
            title.SetCurrentValue(TextBox.TextProperty, "");
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Assert.Equal("Unsaved", window.SaveStatus.Text);
            Assert.Equal(1, project.Current.Revision);
            project.BeforeCommit = _ => throw new IOException();
            title.SetCurrentValue(TextBox.TextProperty, "After");
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            await project.FlushAsync();
            Assert.Equal("Save failed", window.SaveStatus.Text);
            Assert.False(window.Games.IsEnabled);
            Assert.False(window.NewCollection.IsEnabled);
            Assert.False(await window.CloseCurrentAsync());
            Click(window.DiscardProject);
            Assert.Equal(before, Row(window, 0).Title);
            Assert.False(window.UndoEdit.IsEnabled);
            Assert.Equal("Saved", window.SaveStatus.Text);
            Assert.True(await window.CloseCurrentAsync());
        }
        finally { await FinishWindow(window); root.Delete(true); }
    });
}
