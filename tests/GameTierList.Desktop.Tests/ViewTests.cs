using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GameTierList.Core;
using GameTierList.Desktop.Controls;
using GameTierList.Infrastructure.Data;
using Xunit;

namespace GameTierList.Desktop.Tests;

public sealed partial class ReplayWindowTests
{
    private static readonly int[] Sizes = [0, 2, 1];
    private static readonly int[] ScrolledIndices = [129, 2, 90, 28, 128, 0];

    private static IEnumerable<T> ChildrenOf<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T result) yield return result;
            foreach (var descendant in ChildrenOf<T>(child)) yield return descendant;
        }
    }

    [Theory]
    [InlineData(904, 530)]
    [InlineData(1044, 666)]
    public Task ViewsShareSelectionTitleChoicesAndRecycledCovers(int width, int height) => OnDispatcher(async () =>
    {
        var root = Directory.CreateTempSubdirectory("gt-views-");
        var library = new Projects(root.FullName);
        var source = LongList();
        var original = source with
        {
            Entries = [.. source.Entries.Select((e, i) => i % 3 == 2 ? e : e with { Cover = Grid((byte)(i + 45), 100 + i) })]
        };
        var session = library.Create("My games");
        session.Add("Winter", original);
        Assert.True(await session.TryCloseAsync());
        var window = WorkspaceWindow(root.FullName);
        try
        {
            await EnterProject(window, false);
            await RenderAsync(window, "views-start", width, height);
            window.Games.SelectedIndex = 1;
            Click(window.ViewSwitch);
            await RenderAsync(window, $"posters-{width}", width, height);
            Assert.Equal(1, window.Posters.SelectedIndex);
            var panel = Assert.Single(ChildrenOf<VirtualizingTilePanel>(window.Posters));
            Assert.InRange(panel.Children.Count, 2, 60);
            foreach (int size in Sizes)
            {
                window.CardSize.SelectedIndex = size;
                await RenderAsync(window, $"size-{size}-{width}", width, height);
                Assert.Equal(new double[] { 102, 134, 174 }[size], panel.TileWidth);
            }
            foreach (int index in ScrolledIndices)
            {
                panel.SetVerticalOffset(panel.GetTileRect(index).Y);
                await RenderAsync(window, "scroll-" + width, width, height);
                var card = Assert.IsType<PosterGridListBoxItem>(window.Posters.ItemContainerGenerator.ContainerFromIndex(index));
                Assert.Same(Row(window, index), card.DataContext);
                var image = Assert.Single(ChildrenOf<Image>(card));
                if (index % 3 == 2) Assert.Null(image.Source);
                else
                {
                    var bitmap = Assert.IsAssignableFrom<BitmapSource>(image.Source);
                    byte[] pixels = new byte[Cover.ByteCount];
                    bitmap.CopyPixels(pixels, Cover.Width * 3, 0);
                    Assert.Equal(index + 45, pixels[0]);
                }
            }
            Assert.True(window.HandlePosterKey(Key.End));
            Assert.Equal(129, window.Games.SelectedIndex);
            Assert.True(window.HandlePosterKey(Key.Home));
            Assert.True(window.HandlePosterKey(Key.Down));
            Assert.Equal(panel.Columns, window.Games.SelectedIndex);
            Assert.True(window.HandlePosterKey(Key.Home));
            Assert.True(window.HandlePosterKey(Key.Enter));
            await RenderAsync(window, $"inspector-{width}", width, height);
            Assert.Same(window.Posters.SelectedItem, window.GameInfo.DataContext);
            window.DetailTitle.SetCurrentValue(TextBox.TextProperty, "Snowfall");
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Assert.Equal("Snowfall", Row(window, 0).Title);
            Assert.True(window.HandleCollectionKey(Key.Space, ModifierKeys.None));
            Assert.False(Row(window, 0).Included);
            Click(window.ViewSwitch);
            await RenderAsync(window, "table-detail-" + width, width, height);
            Assert.True(window.Games.ActualWidth + window.Inspector.ActualWidth <= window.Workspace.ActualWidth);
            Assert.Equal(0, window.Games.SelectedIndex);
            Assert.Equal("Snowfall", CellControl<TextBox>(window, window.TitleColumn, 0).Text);
            Click(window.Details);
            Click(window.ViewSwitch);
            Click(window.ShowHeaders);
            window.Search.Text = "twins";
            ColumnFilter<TextBox>(window.SessionsColumn).Text = "<60";
            Click(SortButton(window.SessionsColumn));
            await RenderAsync(window, "poster-columns-" + width, width, height);
            var matches = Rows(window).Where(r => r.Source.Kind != GameKind.Unclassified).Select(r => r.GameId).ToHashSet();
            Assert.True(matches.Count > 10);
            Assert.False(window.MoveDown.IsEnabled);
            Click(window.SkipMatches);
            Click(window.ResetView);
            Assert.Equal(130, window.Posters.Items.Count);
            foreach (var row in Rows(window))
                Assert.Equal(row.AppId != 1000 && !matches.Contains(row.GameId), row.Included);
            Click(window.UndoEdit);
            Click(window.ShowHeaders);
            Check(window.GamesOnly);
            Assert.All(Rows(window).Where(r => r.Source.Kind != GameKind.Game), r => Assert.False(r.Included));
            Click(window.UndoEdit);
            window.Posters.SelectedIndex = 0;
            Assert.True(window.HandleCollectionKey(Key.Down, ModifierKeys.Control));
            Assert.Equal(1, window.Posters.SelectedIndex);
            Assert.True(await window.CloseCurrentAsync());
            await EnterProject(window, false);
            Assert.Equal("Snowfall", Row(window, 1).Title);
            Assert.False(Row(window, 1).Included);
            Assert.Equal(original.Entries[0].GameId, Row(window, 1).GameId);
            Assert.Equal(original.Entries[0].Cover, Row(window, 1).Cover);
        }
        finally { await FinishWindow(window); root.Delete(true); }
    });

    [Fact]
    public Task ViewsFollowWindowsThemeAndHighContrastWithoutEditingData() => OnDispatcher(async () =>
    {
        var root = Directory.CreateTempSubdirectory("gt-themes-");
        var window = WorkspaceWindow(root.FullName);
        try
        {
            Click(window.PickerTheme);
            await RenderAsync(window, "light-picker", 904, 530);
            Assert.Equal("#FFF3F5F9", window.Shell.Background.ToString(System.Globalization.CultureInfo.InvariantCulture));
            await EnterProject(window);
            Click(window.NewCollection);
            string file = Path.Combine(root.FullName, "page.html");
            await File.WriteAllTextAsync(file, Page(unknown: true), TestContext.Current.CancellationToken);
            await window.PreviewFileAsync(file, 2026, null);
            Click(window.ViewSwitch);
            await RenderAsync(window, "light-cards", 904, 530);
            Assert.Null(Row(window, 0).Included);
            var card = Assert.IsType<PosterGridListBoxItem>(window.Posters.ItemContainerGenerator.ContainerFromIndex(0));
            Click(Assert.Single(ChildrenOf<Button>(card), b => b.Content is "Skip"));
            Assert.False(Row(window, 0).Included);
            Click(window.UndoEdit);
            Assert.Null(Row(window, 0).Included);
            window.ApplyPalette(MainWindow.Palette.System, true, true);
            await RenderAsync(window, "contrast", 904, 530);
            Assert.Equal(SystemColors.WindowColor, ((SolidColorBrush)window.Shell.Background).Color);
            window.ApplyPalette(MainWindow.Palette.System, false, false);
            await RenderAsync(window, "system-dark", 904, 530);
            Assert.Equal("#FF111318", window.Shell.Background.ToString(System.Globalization.CultureInfo.InvariantCulture));
            window.ApplyPalette(MainWindow.Palette.System, true, false);
            await RenderAsync(window, "system-light", 904, 530);
            Assert.Equal("#FFF3F5F9", window.Shell.Background.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Assert.Equal(0, window.Session!.Current.Revision);
        }
        finally { await FinishWindow(window); root.Delete(true); }
    });
}
