using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GameTierList.Core;
using GameTierList.Infrastructure;
using GameTierList.Infrastructure.Data;
using Xunit;

namespace GameTierList.Desktop.Tests;

public sealed partial class ReplayWindowTests
{
    private static Button SortButton(DataGridColumn column) =>
        Assert.IsType<Button>(Assert.IsType<StackPanel>(column.Header).Children[0]);

    private static T ColumnFilter<T>(DataGridColumn column) where T : Control =>
        Assert.IsType<T>(Assert.IsType<StackPanel>(column.Header).Children[1]);

    [Theory]
    [InlineData(904, 530)]
    [InlineData(1044, 666)]
    public Task CurationPendingCheckboxAndGamesOnlyPreserveExplicitDecisions(int width, int height) => OnDispatcher(async () =>
    {
        var folder = Directory.CreateTempSubdirectory("gtl-");
        string page = Path.Combine(folder.FullName, "sample.html");
        string copy = Path.Combine(folder.FullName, "selection.gamerank");
        var token = TestContext.Current.CancellationToken;
        var window = new MainWindow(new ReplayImporter(), _ => Assert.Fail(), savePath: () => copy, confirmDiscard: () => true);
        try
        {
            await File.WriteAllTextAsync(page, Page(unknown: true), token);
            await window.PreviewFileAsync(page, 2026, null);
            Click(window.ResetView);
            window.Games.SelectedIndex = 1;
            Assert.True(window.HandleCollectionKey(Key.Space, ModifierKeys.None));
            Assert.True(Row(window, 1).Included);
            HideGroup(window.Demos);
            window.Search.Text = "17";
            Check(window.GamesOnly);
            Assert.Contains("1 selected", window.Feedback.Text, StringComparison.Ordinal);
            Assert.Contains("1 pending", window.Feedback.Text, StringComparison.Ordinal);
            Assert.False(window.CountReview.IsChecked);
            Assert.False(window.SaveCollection.IsEnabled);
            Click(window.FindIssue);
            Assert.Null(Row(window, 0).Included);
            Assert.False(Row(window, 1).Included);
            Assert.False(window.HandleCollectionKey(Key.Space, ModifierKeys.None));
            await RenderAsync(window, $"pending-{width}", width, height);
            Assert.False(CellControl<CheckBox>(window, window.ChoiceColumn, 0).IsEnabled);
            Click(CellControl<Button>(window, window.ChoiceColumn, 0));
            Assert.False(Row(window, 0).Included);
            Click(window.UndoEdit);
            Assert.Null(Row(window, 0).Included);
            Click(window.UndoEdit);
            Assert.False(window.GamesOnly.IsChecked);
            Assert.True(Row(window, 1).Included);
            await RenderAsync(window, $"pending-restored-{width}", width, height);
            Check(CellControl<CheckBox>(window, window.ChoiceColumn, 0));
            Assert.True(Row(window, 0).Included);
            Assert.False(window.RedoEdit.IsEnabled);
            Check(window.GamesOnly);
            Assert.False(Row(window, 0).Included);
            Assert.False(Row(window, 1).Included);
            Assert.False(window.SaveCollection.IsEnabled);
            Check(window.CountReview);
            HideGroup(window.GamesOnly);
            Assert.True(Row(window, 0).Included);
            Assert.True(Row(window, 1).Included);
            Click(window.UndoEdit);
            Assert.True(window.GamesOnly.IsChecked);
            Assert.True(window.CountReview.IsChecked);
            await ClickAndWait(window, window.SaveCollection);
            Assert.Equal<uint>([17], VisibleIds(window));
            var saved = CollectionStore.Open(copy, token);
            Assert.Equal<bool?>([false, false, true, false], saved.Entries.Select(e => e.Included));
            Assert.Equal(GameKind.Unclassified, saved.Entries[0].Observation.Kind);
            Click(window.EditCopy);
            Assert.False(window.GamesOnly.IsChecked);
            Assert.False(window.UndoEdit.IsEnabled);
            Assert.Equal(saved.Entries.Select(e => e.Included), window.Games.Items.Cast<MainWindow.PreviewRow>().Select(r => r.Included));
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
    public Task CurationHeaderSortAndFiltersDoNotRewriteManualOrder(int width, int height) => OnDispatcher(async () =>
    {
        var folder = Directory.CreateTempSubdirectory("gtl-");
        string path = Path.Combine(folder.FullName, "original.gamerank");
        string copy = Path.Combine(folder.FullName, "copy.gamerank");
        var token = TestContext.Current.CancellationToken;
        var source = CollectionSnapshot.FromPreview(new ReplayPreview(2026, [
            new(0, 100, false, false, 1050, 12),
            new(1, 2, true, false, null, null),
            new(2, 70, false, true, 250, 2),
            new(3, 10, false, false, 0, 0)
        ], 2));
        string[] titles = ["River", "Stone", "River", "Sky"];
        source = source with { Entries = [.. source.Entries.Select((e, i) => e with { TitleOverride = titles[i] })] };
        new CollectionStore().SaveNew(path, source, token);
        var window = new MainWindow(new ReplayImporter(), _ => Assert.Fail(), savePath: () => copy, openPath: () => path, confirmDiscard: () => true);
        try
        {
            await ClickAndWait(window, window.OpenCollection);
            Click(SortButton(window.AppIdColumn));
            Assert.Equal<uint>([10, 100], VisibleIds(window));
            Click(window.EditCopy);
            await RenderAsync(window, $"header-{width}", width, height);
            foreach (var column in window.Games.Columns)
            {
                var header = Assert.IsType<StackPanel>(column.Header);
                foreach (FrameworkElement control in header.Children)
                {
                    Assert.True(control.ActualHeight > 0 && control.ActualWidth > 0);
                    var center = control.TranslatePoint(new Point(control.ActualWidth / 2, control.ActualHeight / 2), window.Games);
                    // Detached windows have no input host. Hit-test the rendered visual instead.
                    var hit = VisualTreeHelper.HitTest(window.Games, center)?.VisualHit;
                    Assert.NotNull(hit);
                    Assert.True(hit == control || control.IsAncestorOf(hit), $"Header input blocked on {column.DisplayIndex}");
                }
            }
            Click(SortButton(window.ChoiceColumn));
            Assert.Equal<uint>([100, 10, 2, 70], VisibleIds(window));
            ColumnFilter<ComboBox>(window.ChoiceColumn).SelectedItem = InclusionFilter.Skipped;
            Assert.Equal<uint>([2, 70], VisibleIds(window));
            ColumnFilter<ComboBox>(window.KindColumn).SelectedItem = GameKind.Playtest;
            Assert.Equal<uint>([70], VisibleIds(window));
            Click(window.ResetView);
            Click(SortButton(window.KindColumn));
            Assert.Equal<uint>([2, 100, 10, 70], VisibleIds(window));
            Click(SortButton(window.AppIdColumn));
            Assert.Equal<uint>([2, 10, 70, 100], VisibleIds(window));
            ColumnFilter<TextBox>(window.AppIdColumn).Text = "10";
            Assert.Equal<uint>([10, 100], VisibleIds(window));
            ColumnFilter<TextBox>(window.PositionColumn).Text = ">1";
            Assert.Equal<uint>([10], VisibleIds(window));
            Click(window.ResetView);
            foreach (var column in new[] { window.ShareColumn, window.SessionsColumn })
            {
                var sort = SortButton(column);
                Click(sort);
                Assert.EndsWith("↑", sort.Content.ToString(), StringComparison.Ordinal);
                Assert.Equal<uint>([10, 70, 100, 2], VisibleIds(window));
                Click(sort);
                Assert.EndsWith("↓", sort.Content.ToString(), StringComparison.Ordinal);
                Assert.Equal<uint>([100, 70, 10, 2], VisibleIds(window));
                var input = ColumnFilter<TextBox>(column);
                input.Text = "?";
                Assert.Equal<uint>([2], VisibleIds(window));
                input.Clear();
                Click(sort);
                Assert.Equal<uint>([100, 2, 70, 10], VisibleIds(window));
            }
            Assert.False(window.UndoEdit.IsEnabled);
            Click(SortButton(window.TitleColumn));
            window.Search.Text = "iv";
            ColumnFilter<TextBox>(window.TitleColumn).Text = "Ri";
            ColumnFilter<TextBox>(window.SessionsColumn).Text = ">=2";
            ColumnFilter<TextBox>(window.ShareColumn).Text = "<=10.5%";
            Assert.Equal<uint>([100, 70], VisibleIds(window));
            window.Games.SelectedIndex = 0;
            Assert.False(window.MoveDown.IsEnabled);
            window.HandleCollectionKey(Key.Down, ModifierKeys.Control);
            Assert.False(window.UndoEdit.IsEnabled);
            Click(window.IncludeMatches);
            await RenderAsync(window, $"sort-{width}", width, height);
            CellControl<TextBox>(window, window.TitleColumn, 1).SetCurrentValue(TextBox.TextProperty, "Brook");
            Assert.Equal<uint>([100], VisibleIds(window));
            Click(window.UndoEdit);
            Assert.Equal<uint>([100, 70], VisibleIds(window));
            Click(window.RedoEdit);
            Click(window.ManualOrder);
            Assert.Equal<uint>([100], VisibleIds(window));
            Click(window.ResetView);
            Assert.Equal<uint>([100, 2, 70, 10], VisibleIds(window));
            Click(SortButton(window.PositionColumn));
            Click(SortButton(window.PositionColumn));
            Assert.Equal<uint>([10, 70, 2, 100], VisibleIds(window));
            await ClickAndWait(window, window.SaveCollection);
            var expected = source.Entries.SetItem(2, source.Entries[2] with { Included = true, TitleOverride = "Brook" });
            Assert.Equal<CollectionEntry>(expected, CollectionStore.Open(copy, token).Entries);
            Assert.Equal<uint>([100, 70, 10], VisibleIds(window));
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
    public Task CurationSortedLongListTargetsOnlyEditableMatches(int width, int height) => OnDispatcher(async () =>
    {
        var folder = Directory.CreateTempSubdirectory("gtl-");
        string path = Path.Combine(folder.FullName, "original.gamerank");
        string copy = Path.Combine(folder.FullName, "copy.gamerank");
        var token = TestContext.Current.CancellationToken;
        var source = LongList();
        new CollectionStore().SaveNew(path, source, token);
        var window = new MainWindow(new ReplayImporter(), _ => Assert.Fail(), savePath: () => copy, openPath: () => path, confirmDiscard: () => true);
        try
        {
            await ClickAndWait(window, window.OpenCollection);
            Click(window.EditCopy);
            window.Search.Text = "twins";
            Click(SortButton(window.SessionsColumn));
            ColumnFilter<TextBox>(window.SessionsColumn).Text = "<=110";
            ColumnFilter<ComboBox>(window.ChoiceColumn).SelectedItem = InclusionFilter.Included;
            await RenderAsync(window, $"sorted-{width}", width, height);
            Assert.Equal(55, window.Games.Items.Count);
            Assert.Equal<uint>([1128, 1126, 1124], VisibleIds(window).Take(3));
            Assert.Equal("Skip 44", window.SkipMatches.Content);
            Check(window.GamesOnly);
            Assert.Equal("Skip 33", window.SkipMatches.Content);
            Assert.Equal(33, window.Games.Items.Count);
            Assert.Null(window.Games.ItemContainerGenerator.ContainerFromIndex(32));
            await ScrollTo(window, 32);
            Assert.Equal(1020u, Row(window, 32).AppId);
            HideGroup(CellControl<CheckBox>(window, window.ChoiceColumn, 32));
            Assert.Equal(32, window.Games.Items.Count);
            Click(window.SkipMatches);
            Assert.Empty(window.Games.Items);
            Click(window.UndoEdit);
            Assert.Equal(32, window.Games.Items.Count);
            Click(window.RedoEdit);
            Click(window.ResetView);
            Assert.True(window.GamesOnly.IsChecked);
            Assert.Equal(130, window.Games.Items.Count);
            HideGroup(window.GamesOnly);
            Assert.True(Row(window, 21).Included);
            Assert.True(Row(window, 22).Included);
            Assert.True(Row(window, 24).Included);
            Assert.False(Row(window, 20).Included);
            Click(window.UndoEdit);
            Click(SortButton(window.TitleColumn));
            await ClickAndWait(window, window.SaveCollection);
            var expected = source.Entries.Select((e, i) => e with
            {
                Included = e.Observation.Kind == GameKind.Game && (i < 20 || i % 2 == 1)
            }).ToArray();
            Assert.Equal<CollectionEntry>(expected, CollectionStore.Open(copy, token).Entries);
            Assert.Equal<CollectionEntry>(source.Entries, CollectionStore.Open(path, token).Entries);
        }
        finally
        {
            window.Close();
            folder.Delete(true);
        }
    });
}
