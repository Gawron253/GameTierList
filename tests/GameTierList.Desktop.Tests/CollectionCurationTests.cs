using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using GameTierList.Core;
using GameTierList.Infrastructure;
using GameTierList.Infrastructure.Data;
using Xunit;

namespace GameTierList.Desktop.Tests;

public sealed partial class ReplayWindowTests
{
    private static void Click(Button button)
    {
        Assert.True(button.IsEnabled, button.Name);
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    private static void HideGroup(CheckBox box)
    {
        box.IsChecked = false;
        box.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    private static MainWindow.PreviewRow Row(MainWindow window, int index) =>
        (MainWindow.PreviewRow)window.Games.Items[index];

    private static async Task ScrollTo(MainWindow window, int index)
    {
        var root = (FrameworkElement)window.Content;
        var size = root.RenderSize;
        // A detached grid has no window to handle BringIntoView. Scroll its
        // actual viewport and verify that virtualization realized the target.
        var viewport = Assert.IsType<ScrollViewer>(window.Games.Template.FindName("DG_ScrollViewer", window.Games));
        viewport.ScrollToVerticalOffset(index * viewport.ExtentHeight / window.Games.Items.Count);
        for (int pass = 0; pass < 3; pass++)
        {
            root.Measure(size);
            root.Arrange(new Rect(size));
            root.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        }
        Assert.True(window.Games.ItemContainerGenerator.ContainerFromIndex(index) is DataGridRow,
            $"Row {index} did not enter the viewport at {viewport.VerticalOffset} of {viewport.ExtentHeight}");
    }

    private static CollectionSnapshot LongList()
    {
        var annual = Enumerable.Range(0, 130).Select(i => new ReplayGame(i, (uint)(1000 + i),
            i % 10 == 4 ? null : i % 10 == 1, i % 10 == 2, i, 130 - i, null, false, true));
        var source = CollectionSnapshot.FromPreview(new ReplayPreview(2026, annual, 91));
        return source with
        {
            Entries = [.. source.Entries.Select((entry, i) => entry with
            {
                Included = true,
                TitleOverride = i % 2 == 0 ? "Twins" : "Another game"
            })]
        };
    }

    [Theory]
    [InlineData(904, 530)]
    [InlineData(1044, 666)]
    public Task CurationAcrossVirtualizedRowsAndOfflineReopen(int width, int height) => OnDispatcher(async () =>
    {
        var token = TestContext.Current.CancellationToken;
        var folder = Directory.CreateTempSubdirectory("gtl-");
        string path = Path.Combine(folder.FullName, "original.gamerank");
        string copy = Path.Combine(folder.FullName, "copy.gamerank");
        var source = LongList();
        var expected = source.Entries.ToArray();
        new CollectionStore().SaveNew(path, source, token);
        var window = new MainWindow(new ReplayImporter(() => throw new InvalidOperationException(), TimeSpan.FromSeconds(1)),
            _ => Assert.Fail(), openPath: () => path, savePath: () => copy, confirmDiscard: () => true);
        try
        {
            await ClickAndWait(window, window.OpenCollection);
            window.Search.Text = "1129";
            Assert.Equal<uint>([1129], VisibleIds(window));
            Assert.Equal(130, Row(window, 0).Position);
            Assert.Equal(Visibility.Collapsed, window.ReviewOptions.Visibility);
            Assert.False(window.HandleCollectionKey(Key.Down, ModifierKeys.Control));
            Click(window.EditCopy);
            Assert.Empty(window.Search.Text);
            await RenderAsync(window, $"curate-{width}", width, height);
            Assert.Equal(130, window.Games.Items.Count);
            Assert.Null(window.Games.ItemContainerGenerator.ContainerFromIndex(129));
            for (int i = 9; i < 129; i += 10)
            {
                await ScrollTo(window, i);
                var title = $"夜 🎮 {i}";
                CellControl<TextBox>(window, window.TitleColumn, i).SetCurrentValue(TextBox.TextProperty, title);
                expected[i] = expected[i] with { TitleOverride = title };
            }
            await ScrollTo(window, 1);
            CellControl<ComboBox>(window, window.ChoiceColumn, 1).SelectedItem = "Skip";
            expected[1] = expected[1] with { Included = false };
            HideGroup(window.Demos);
            HideGroup(window.Playtests);
            window.Search.Text = "tWiNs";
            Assert.Equal(52, window.Games.Items.Count);
            Assert.Equal("Skip 39", window.SkipMatches.Content);
            window.Games.SelectedItem = window.Games.Items[0];
            Click(window.SkipMatches);
            Assert.False(Row(window, 51).Included);
            Assert.True(Row(window, 1).Included); // Explicit choice on an unclassified row
            Assert.False(window.SkipMatches.IsEnabled);
            Click(window.UndoEdit);
            Assert.True(Row(window, 51).Included);
            Assert.True(Row(window, 0).Included);
            Assert.True(window.HandleCollectionKey(Key.Y, ModifierKeys.Control));
            Assert.False(Row(window, 0).Included);
            for (int i = 0; i < expected.Length; i++)
                if (i % 10 is 0 or 6 or 8) expected[i] = expected[i] with { Included = false };

            Click(window.MoveDown);
            Assert.Equal<uint>([1004, 1000, 1006], VisibleIds(window).Take(3));
            Assert.Equal(1, window.Games.SelectedIndex);
            Assert.True(window.HandleCollectionKey(Key.Up, ModifierKeys.Control));
            Assert.Equal(0, window.Games.SelectedIndex);
            Assert.True(window.HandleCollectionKey(Key.Down, ModifierKeys.Control));
            (expected[0], expected[4]) = (expected[4], expected[0]);
            await RenderAsync(window, $"filtered-{width}", width, height);
            window.Search.Text = "夜";
            Assert.Equal(12, window.Games.Items.Count);
            Assert.Equal(-1, window.Games.SelectedIndex);
            Assert.False(window.MoveUp.IsEnabled);
            Click(window.ClearSearch);
            Check(window.Demos);
            Check(window.Playtests);
            Assert.Equal(4, window.Games.SelectedIndex);
            Assert.Equal(expected.Select(e => e.Observation.AppId), VisibleIds(window));
            Assert.Equal(expected.Select(e => e.Title), window.Games.Items.Cast<MainWindow.PreviewRow>().Select(r => r.Title));
            Assert.Equal(expected.Select(e => e.Included), window.Games.Items.Cast<MainWindow.PreviewRow>().Select(r => r.Included));

            await ClickAndWait(window, window.SaveCollection);
            Assert.Equal<CollectionEntry>(expected, CollectionStore.Open(copy, token).Entries);
            Assert.Equal<CollectionEntry>(source.Entries, CollectionStore.Open(path, token).Entries);
            Click(window.Back);
            path = copy;
            await ClickAndWait(window, window.OpenCollection);
            var included = expected.Where(e => e.Included == true).ToArray();
            Assert.Equal(included.Select(e => e.GameId), window.Games.Items.Cast<MainWindow.PreviewRow>().Select(r => r.GameId));
            Assert.Equal(Enumerable.Range(1, included.Length), window.Games.Items.Cast<MainWindow.PreviewRow>().Select(r => r.Position));
            Assert.Equal(4, Row(window, 0).Source.SourceOrdinal);
            window.Search.Text = "夜";
            Assert.Equal(12, window.Games.Items.Count);
            Click(window.EditCopy);
            Assert.False(window.UndoEdit.IsEnabled);
            Assert.False(window.RedoEdit.IsEnabled);
        }
        finally
        {
            window.Close();
            folder.Delete(true);
        }
    });

    [Fact]
    public Task CurationRevealsHiddenIssuesWithoutAcknowledgingCountOrChoosingUnknown() => OnDispatcher(async () =>
    {
        string path = Path.GetTempFileName();
        var window = new MainWindow(new ReplayImporter(), _ => Assert.Fail(), confirmDiscard: () => true);
        try
        {
            await File.WriteAllTextAsync(path, Page(unknown: true), TestContext.Current.CancellationToken);
            await window.PreviewFileAsync(path, 2026, null);
            window.Search.Text = "17";
            Assert.False(window.SaveCollection.IsEnabled);
            Click(window.SkipMatches);
            Click(window.ClearSearch);
            Assert.Null(Row(window, 0).Included);
            Click(window.IncludeMatches);
            Assert.Null(Row(window, 0).Included);
            window.Search.Text = "absent";
            Assert.Empty(window.Games.Items);
            Assert.False(window.IncludeMatches.IsEnabled);
            Assert.False(window.SkipMatches.IsEnabled);
            Click(window.FindIssue);
            Assert.Empty(window.Search.Text);
            Assert.Equal(0, window.Games.SelectedIndex);
            await RenderAsync(window, "find-issue", 904, 530);
            CellControl<ComboBox>(window, window.ChoiceColumn, 0).SelectedItem = "Skip";
            Assert.False(window.SaveCollection.IsEnabled);
            Check(window.CountReview);
            Assert.True(window.SaveCollection.IsEnabled);
            Click(window.UndoEdit);
            Assert.Null(Row(window, 0).Included);
            Assert.False(window.SaveCollection.IsEnabled);
            Assert.True(window.CountReview.IsChecked);
            Click(window.RedoEdit);
            Check(window.Demos);
            await RenderAsync(window, "find-title", 904, 530);
            CellControl<TextBox>(window, window.TitleColumn, 1).SetCurrentValue(TextBox.TextProperty, "");
            HideGroup(window.Demos);
            window.Search.Text = "902";
            Assert.False(window.SaveCollection.IsEnabled);
            Click(window.FindIssue);
            Assert.True(window.Demos.IsChecked);
            Assert.Equal(1, window.Games.SelectedIndex);
            Click(window.UndoEdit);
            Assert.Equal("Steam App 45", Row(window, 1).Title);
            Assert.True(window.SaveCollection.IsEnabled);
        }
        finally
        {
            window.Close();
            File.Delete(path);
        }
    });

    [Fact]
    public Task CurationFailureFreezesHistoryUntilRetryOrDiscard() => OnDispatcher(async () =>
    {
        var folder = Directory.CreateTempSubdirectory("gtl-");
        string original = Path.Combine(folder.FullName, "original.gamerank");
        string copy = Path.Combine(folder.FullName, "copy.gamerank");
        var source = LongList();
        var token = TestContext.Current.CancellationToken;
        new CollectionStore().SaveNew(original, source, token);
        bool fail = true;
        var store = new CollectionStore(beforeCommit: (_, _) =>
        {
            if (fail) throw new IOException("Synthetic failure");
        });
        var window = new MainWindow(new ReplayImporter(), _ => Assert.Fail(), store,
            () => copy, () => original, () => true);
        try
        {
            await ClickAndWait(window, window.OpenCollection);
            Click(window.EditCopy);
            window.Search.Text = "Twins";
            window.Games.SelectedIndex = 0;
            Click(window.MoveDown);
            Click(window.SkipMatches);
            Click(window.UndoEdit);
            Assert.True(window.RedoEdit.IsEnabled);
            await ClickAndWait(window, window.SaveCollection);
            Assert.False(window.Search.IsEnabled);
            Assert.False(window.UndoEdit.IsEnabled);
            Assert.False(window.RedoEdit.IsEnabled);
            Assert.False(window.HandleCollectionKey(Key.Z, ModifierKeys.Control));
            Assert.False(window.HandleCollectionKey(Key.Down, ModifierKeys.Control));
            Assert.Equal<uint>([1002, 1000], VisibleIds(window).Take(2));
            Assert.False(File.Exists(copy));
            Click(window.Discard);
            Assert.Equal(source.Entries.Select(e => e.Observation.AppId), VisibleIds(window));
            Assert.Empty(window.Search.Text);
            Click(window.EditCopy);
            Assert.False(window.UndoEdit.IsEnabled);
            Assert.False(window.RedoEdit.IsEnabled);
            window.Search.Text = "100";
            Assert.Equal(11, window.Games.Items.Count); // 1000 to 1009 and 1100
            window.Games.SelectedIndex = 0;
            Click(window.MoveDown);
            Click(window.SkipMatches);
            await ClickAndWait(window, window.SaveCollection);
            Assert.False(File.Exists(copy));
            fail = false;
            await ClickAndWait(window, window.SaveCollection);
            var expected = source.Entries.Select((entry, i) => entry with { Included = (i >= 10 && i != 100) || i == 4 }).ToArray();
            (expected[0], expected[1]) = (expected[1], expected[0]);
            Assert.Equal<CollectionEntry>(expected, CollectionStore.Open(copy, token).Entries);
            Assert.Equal<CollectionEntry>(source.Entries, CollectionStore.Open(original, token).Entries);
            Assert.Empty(window.Search.Text);
            Assert.False(window.HandleCollectionKey(Key.Y, ModifierKeys.Control));
            Click(window.EditCopy);
            Assert.False(window.UndoEdit.IsEnabled);
            Assert.False(window.RedoEdit.IsEnabled);
        }
        finally
        {
            window.Close();
            folder.Delete(true);
        }
    });

    [Fact]
    public Task CurationHistorySurvivesNavigationAndPromptsOnlyForActualChanges() => OnDispatcher(async () =>
    {
        string path = Path.GetTempFileName();
        int prompts = 0;
        bool discard = false;
        var window = new MainWindow(new ReplayImporter(), _ => Assert.Fail(),
            confirmDiscard: () => { prompts++; return discard; });
        try
        {
            const string heading = "<h1>STEAM REPLAY 2026</h1><div><div>2</div><div>Games Played</div></div>";
            await File.WriteAllTextAsync(path, heading + Page(), TestContext.Current.CancellationToken);
            await window.PreviewFileAsync(path, 2026, null);
            await RenderAsync(window, "history", 904, 530);
            var title = CellControl<TextBox>(window, window.TitleColumn, 0);
            title.SetCurrentValue(TextBox.TextProperty, "T");
            title.SetCurrentValue(TextBox.TextProperty, "Twin");
            window.Search.Text = "Twin";
            Assert.Equal<uint>([902], VisibleIds(window));
            Check(window.Demos);
            Click(window.UndoEdit);
            Assert.Empty(window.Games.Items);
            Assert.False(window.UndoEdit.IsEnabled);
            Click(window.RedoEdit);
            Assert.Equal("Twin", Row(window, 0).Title);
            Click(window.ClearSearch);
            Assert.True(window.HandleCollectionKey(Key.Z, ModifierKeys.Control));
            Assert.True(window.RedoEdit.IsEnabled);
            window.Games.SelectedIndex = 0;
            Click(window.MoveDown);
            Assert.False(window.RedoEdit.IsEnabled);
            Click(window.Back);
            Assert.Equal(1, prompts);
            Assert.Equal(Visibility.Visible, window.Results.Visibility);
            Click(window.UndoEdit);
            Click(window.Back);
            Assert.Equal(1, prompts);
            Assert.Equal(Visibility.Visible, window.Start.Visibility);
            await window.PreviewFileAsync(path, 2026, null);
            Assert.False(window.UndoEdit.IsEnabled);
            Assert.False(window.RedoEdit.IsEnabled);
            Assert.Empty(window.Search.Text);
            Click(window.SkipMatches);
            discard = true;
            Click(window.Back);
            Assert.Equal(2, prompts);
            Assert.Empty(window.Games.Items);
        }
        finally
        {
            discard = true;
            window.Close();
            File.Delete(path);
        }
    });
}
