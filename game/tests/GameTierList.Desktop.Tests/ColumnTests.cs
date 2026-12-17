using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GameTierList.Application.Session;
using GameTierList.Core;
using GameTierList.Desktop.Controls;
using GameTierList.Desktop.Services;
using GameTierList.Desktop.ViewModels;
using GameTierList.Infrastructure;

namespace GameTierList.Desktop.Tests;

public sealed partial class GameFlowTests
{
    private static T? FindVisual<T>(DependencyObject root) where T : DependencyObject
    {
        if (root is T result) return result;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            if (FindVisual<T>(VisualTreeHelper.GetChild(root, i)) is { } child) return child;
        return null;
    }

    [Theory]
    [InlineData(904, 530)]
    [InlineData(1240, 820)]
    public Task ColumnsShareOneTemporaryView(int width, int height) => Ui.RunAsync(async () =>
    {
        var root = Directory.CreateTempSubdirectory("gt-columns-");
        var catalog = new Catalog();
        var app = new AppServices(root.FullName, new ReplayImporter(() => new PageHandler(), TimeSpan.FromSeconds(5)), catalog)
            { Dialogs = new FakeDialogs() };
        var shell = new ShellViewModel(app) { NewProjectName = "Arcade" };
        var window = new MainWindow { Width = width, Height = height, DataContext = shell };
        try
        {
            await shell.CreateProjectCommand.ExecuteAsync(null);
            var project = Assert.IsType<ProjectViewModel>(shell.Project);
            var acq = project.Acquisition;
            acq.YearText = "2026";
            var file = Path.Combine(root.FullName, "page.html");
            var games = Enumerable.Range(0, 80).Select(n => new
            {
                appid = n switch { 0 => 10, 1 => 2, _ => 1000 + n },
                demo = n == 4, playtest = n == 7, played_controller = n % 2 == 0,
                total_sessions = n == 5 ? (int?)null : n,
                total_playtime_percentagex100 = n switch { 5 => (int?)null, 2 => 200, 10 => 1000, _ => n }
            });
            await File.WriteAllTextAsync(file, DesktopHarness.AnnualPage(new { game_summary = games }, 78));
            await acq.ReadAsync(file, CancellationToken.None);
            // Deliberately keep both non-games, then exclude them within the collection.
            acq.PreviewEntries[4].Include = acq.PreviewEntries[7].Include = true;
            acq.CreateCommand.Execute(null);
            var vm = Assert.IsType<CollectionViewModel>(project.Content);
            vm.GamesOnlyCommand.Execute(null);
            vm.ViewMode = CollectionViewMode.List;
            vm.InspectorOpen = false;
            vm.TitleFilter = "?";
            Assert.Equal(80, vm.VisibleCount);
            vm.TitleFilter = "";
            await vm.FetchDetailsCommand.ExecuteAsync(null);
            vm.DismissDetailsStatusCommand.Execute(null);
            await Ui.UntilAsync(() => vm.Entries[0].HasCover, "portraits");
            vm.NewBoardName = "Favorites";
            await vm.CreateBoardCommand.ExecuteAsync(null);
            var board = Assert.IsType<BoardViewModel>(project.Content);
            board.Drop(board.Unranked.Entries[0], board.Tiers[0], 0);
            var pinned = project.Session.Current.Board(board.Id);
            project.ShowCollection(vm.Id);
            Assert.True(vm.MoveEntryTo(vm.Entries[8], 0));
            var manual = vm.Entries.Select(e => e.Item.SteamId!.Value).ToArray();
            Assert.Equal(1008u, manual[0]);
            var selected = vm.Entries.Single(e => e.Item.SteamId!.Value == 1010);
            vm.SelectedEntry = selected;
            await RenderAsync(window, "manual", width, height);
            var list = Assert.IsType<ListView>(FindVisual<ListView>(window.Content as FrameworkElement ?? window));
            var columns = Assert.IsType<GridView>(list.View).Columns;
            var headers = columns.Select(c => c.Header).OfType<GridViewColumnHeader>().ToDictionary(h => (GameColumn)h.Tag);
            Assert.Equal(6, headers.Count);
            void Sort(GameColumn column) => headers[column].RaiseEvent(new RoutedEventArgs(GridViewColumnHeader.ClickEvent));
            uint[] Order() => vm.View.Cast<EntryViewModel>().Select(e => e.Item.SteamId!.Value).ToArray();
            Sort(GameColumn.AppID);
            Assert.Equal<uint>([2, 10], Order().Take(2));
            Sort(GameColumn.Title);
            Assert.Equal<uint>([1008, 10], vm.View.Cast<EntryViewModel>().Where(e => e.Title == "North Star").Take(2).Select(e => e.Item.SteamId!.Value));
            Sort(GameColumn.Included);
            Assert.Equal<uint>([1004, 1007], Order().Take(2));
            Sort(GameColumn.Type);
            Assert.Equal(1004u, Order()[0]);
            Sort(GameColumn.Playtime);
            Assert.Equal<uint>([1002, 1010, 1005], Order().TakeLast(3));
            Sort(GameColumn.Playtime);
            Assert.Equal<uint>([1010, 1002], Order().Take(2));
            Assert.Equal(1005u, Order()[^1]);
            Sort(GameColumn.Playtime);
            Assert.Equal(manual, Order());
            Sort(GameColumn.Sessions);
            Assert.True(Array.IndexOf(Order(), 1002u) < Array.IndexOf(Order(), 1010u));
            Assert.False(vm.CanReorder);
            Assert.False(vm.MoveEntryTo(selected, 0));
            Assert.False(vm.MoveUpCommand.CanExecute(null));
            Assert.Same(selected, list.SelectedItem);
            await RenderAsync(window, "sorting", width, height);
            vm.SessionsFilter = "?";
            Assert.Equal<uint>([1005], Order());
            vm.SessionsFilter = "";
            vm.PlaytimeFilter = "2..10%";
            Assert.Equal<uint>([1002, 1010], Order());
            vm.PlaytimeFilter = "?";
            Assert.Equal<uint>([1005], Order());
            vm.PlaytimeFilter = "0";
            Assert.Equal<uint>([10], Order());
            vm.ClearFiltersCommand.Execute(null);
            Assert.Same(selected, vm.SelectedEntry);
            vm.TitleFilter = "tidal";
            vm.AppIdFilter = "1002..1010";
            vm.SearchText = "1010";
            Assert.Equal<uint>([1010], Order());
            vm.ClearFiltersCommand.Execute(null);
            vm.KindFilter = "Demo";
            Assert.Equal<uint>([1004], Order());
            vm.ClearFiltersCommand.Execute(null);
            vm.ShowDetailFilters = true;
            vm.SessionsFilter = "2..76";
            vm.InclusionFilter = "yes";
            vm.ControllerFilter = vm.ControllerOptions[1].Value;
            Sort(GameColumn.Sessions);
            var matches = Order();
            var expected = Enumerable.Range(2, 75).Where(i => i % 2 == 0 && i != 4).Select(i => (uint)(1000 + i)).Reverse();
            Assert.Equal(expected, matches);
            Assert.Contains(1010u, matches);
            Assert.DoesNotContain(1004u, matches);
            await RenderAsync(window, "filtering", width, height);
            Assert.True(list.ActualHeight >= 140);
            Assert.All(headers.Values, h => Assert.True(h.ActualWidth >= 64));
            var extra = list.Items[0];
            list.SelectedItems.Add(extra);
            vm.ViewMode = CollectionViewMode.Grid;
            var grid = Assert.IsType<PosterGridListBox>(FindVisual<PosterGridListBox>(window.Content as FrameworkElement ?? window));
            Assert.Contains(extra, grid.SelectedItems.Cast<object>());
            Assert.Same(selected, grid.SelectedItem);
            vm.ViewMode = CollectionViewMode.List;
            Assert.Equal(2, list.SelectedItems.Count);
            list.SelectedItems.Remove(extra);
            list.ScrollIntoView(list.Items[^1]);
            list.UpdateLayout();
            Assert.NotNull(list.ItemContainerGenerator.ContainerFromIndex(list.Items.Count - 1));
            vm.ViewMode = CollectionViewMode.Grid;
            Assert.Same(selected, vm.SelectedEntry);
            vm.TitleOverrideText = "Local title";
            vm.SetTitleOverrideCommand.Execute(null);
            vm.ViewMode = CollectionViewMode.List;
            Assert.Equal("Local title", selected.Title);
            Assert.True(selected.HasCover);
            var visible = (EntryViewModel)list.Items[0];
            visible.Included = false;
            Assert.DoesNotContain(visible.Item.SteamId!.Value, Order());
            Assert.IsType<SessionResult.Accepted>(project.Session.Undo());
            await Ui.UntilAsync(() => vm.VisibleCount == matches.Length, "undo sorted checkbox");
            vm.ExcludeVisibleCommand.Execute(null);
            Assert.Empty(Order());
            Assert.IsType<SessionResult.Accepted>(project.Session.Undo());
            await Ui.UntilAsync(() => vm.VisibleCount == matches.Length, "undo scoped exclusion");
            Assert.Equal(matches, Order());
            Assert.IsType<SessionResult.Accepted>(project.Session.Redo());
            await Ui.UntilAsync(() => vm.VisibleCount == 0, "redo scoped exclusion");
            vm.ClearSortCommand.Execute(null);
            Assert.False(vm.CanReorder);
            vm.ClearFiltersCommand.Execute(null);
            Assert.True(vm.CanReorder);
            Assert.Equal(manual, Order());
            Assert.Same(selected, vm.SelectedEntry);
            Assert.Same(pinned, project.Session.Current.Board(board.Id));
            Assert.True(await shell.CloseProjectAsync());
            await shell.OpenProjectCommand.ExecuteAsync("Arcade");
            var reopened = Assert.IsType<ProjectViewModel>(shell.Project);
            var restored = reopened.Session.Current;
            var entries = restored.Collection(vm.Id).Entries;
            Assert.Equal(manual, entries.Select(e => e.Item.SteamId!.Value));
            foreach (var e in entries)
                Assert.Equal(e.Item.SteamId!.Value is not (1004 or 1007) && !matches.Contains(e.Item.SteamId!.Value), e.Included);
            Assert.Equal("Local title", restored.Collection(vm.Id).Entry(selected.Item).TitleOverride);
            Assert.NotNull(restored.Collection(vm.Id).Entry(selected.Item).Cover);
            var savedBoard = restored.Board(board.Id);
            Assert.Equal(pinned.Entries.ToArray(), savedBoard.Entries.ToArray());
            foreach (var tier in pinned.Tiers)
                Assert.Equal(pinned.Placements[tier.Id].ToArray(), savedBoard.Placements[tier.Id].ToArray());
            Assert.False(Assert.IsType<CollectionViewModel>(reopened.Content).HasViewChanges);
            Assert.Equal(1, catalog.Calls);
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
