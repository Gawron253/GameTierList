using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using GameTierList.Core;
using GameTierList.Desktop.Controls;
using GameTierList.Infrastructure.Data;
using Xunit;

namespace GameTierList.Desktop.Tests;

public sealed partial class ReplayWindowTests
{
    private static async Task SeedBoardProject(DirectoryInfo root)
    {
        var setup = new Projects(root.FullName).Create("My games");
        var data = LongList();
        string[] titles = ["Orbit", "Moon Valley", "Drift", "Echo", "Starfall", "Delta", "Beyond", "Arc", "Rain", "Bolt", "Winter"];
        setup.Add("Steam Replay 2026", data with
        {
            Entries = [.. data.Entries.Select((e, i) => e with
            {
                Included = i != 3,
                TitleOverride = titles[i % titles.Length],
                Cover = i < 32 && i % 4 != 2 ? BoardArt(i) : null
            })]
        });
        Assert.True(await setup.TryCloseAsync());
    }

    // Geometric synthetic portraits. No downloaded artwork.
    private static Cover BoardArt(int i)
    {
        var pixels = new byte[Cover.ByteCount];
        int seed = i * 73 % 201;
        for (int y = 0; y < Cover.Height; y++)
        for (int x = 0; x < Cover.Width; x++)
        {
            int offset = (y * Cover.Width + x) * 3;
            int dx = x - 50 - seed / 2, dy = y - 70 - seed / 3;
            bool sun = dx * dx + dy * dy < 1500 + seed * 5;
            bool ridge = y > 115 + Math.Abs(x - seed) * .68;
            bool front = y > 180 + Math.Abs(x - (210 - seed)) * .45;
            pixels[offset] = (byte)(front ? 18 : ridge ? 42 : sun ? 255 : 30 + seed / 2 + y / 3);
            pixels[offset + 1] = (byte)(front ? 24 : ridge ? 80 : sun ? 236 : 125 - seed / 2 + y / 3);
            pixels[offset + 2] = (byte)(front ? 54 : ridge ? 100 : sun ? 190 : 220 - seed * .7);
        }
        return new(pixels, 10 + i);
    }

    private static void StartBoard(MainWindow window, string name)
    {
        Click(window.NewBoard);
        Assert.True(Shown(window.BoardPrompt));
        window.BoardName.Text = name;
        Click(window.CreateBoard);
        Assert.True(Shown(window.Ranking), window.BoardError.Text);
    }

    private static Button Tile(BoardView view, Guid id) =>
        Assert.Single(ChildrenOf<Button>(view.Surface), button => button.Content is BoardCard card && card.GameId == id);

    private static Button EditLane(BoardView view, int index) =>
        Assert.Single(ChildrenOf<Button>(view.Lanes.Children[index]), button => button.Content is "•••");

    [Theory]
    [InlineData(904, 530)]
    [InlineData(1044, 666)]
    public Task BoardCreateRankSwitchRenameReorderUndoAndRestart(int width, int height) => OnDispatcher(async () =>
    {
        var root = Directory.CreateTempSubdirectory("gt-rank-");
        await SeedBoardProject(root);
        bool confirm = false;
        var window = WorkspaceWindow(root.FullName, delete: _ => confirm);
        try
        {
            await EnterProject(window, false);
            var project = window.Session!;
            await RenderAsync(window, $"before-board-{width}", width, height);
            Click(window.NewBoard);
            await RenderAsync(window, $"create-board-{width}", width, height);
            Click(window.CancelBoard);
            Assert.Empty(project.Current.Boards);
            window.Search.Text = "Orbit";
            StartBoard(window, "Favorites");
            var view = window.Ranking;
            await RenderAsync(window, $"empty-board-{width}", width, height);
            var first = Assert.Single(project.Current.Boards);
            Assert.Equal(129, first.Cards.Length);
            Assert.Equal(129, view.Pool.Children.Count);
            Assert.Equal(5, view.Lanes.Children.Count);
            Assert.True(view.RowsScroll.ViewportHeight > 190);
            Assert.True(view.TrayScroll.ScrollableWidth > 1000);

            // Match AnimeTierlist's focus check. A Tab into a tile should
            // select its own game even when another has the same title.
            var card = first.Cards[11];
            var tile = Tile(view, card.GameId);
            tile.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, null, tile)
                { RoutedEvent = Keyboard.GotKeyboardFocusEvent });
            Assert.Equal(card.GameId, view.Selection);
            Assert.True(view.HandleKey(Key.D1, ModifierKeys.None));
            Assert.Equal([card.GameId], project.Current.Board(first.Id).Tiers[0].Games);
            Click(Tile(view, first.Cards[0].GameId));
            Assert.True(view.HandleKey(Key.NumPad1, ModifierKeys.None));
            Assert.True(view.HandleKey(Key.Left, ModifierKeys.Control));
            Assert.Equal([first.Cards[0].GameId, card.GameId], project.Current.Board(first.Id).Tiers[0].Games);
            Assert.True(view.HandleKey(Key.Down, ModifierKeys.Control));
            Assert.Equal([first.Cards[0].GameId], project.Current.Board(first.Id).Tiers[1].Games);
            Assert.True(view.HandleKey(Key.D0, ModifierKeys.None));
            Assert.Equal(first.Cards[0].GameId, project.Current.Board(first.Id).Unranked[0]);
            Assert.True(view.HandleKey(Key.Z, ModifierKeys.Control));
            Assert.True(view.HandleKey(Key.Y, ModifierKeys.Control));

            for (int i = 0; i < 11; i++)
            {
                Click(Tile(view, first.Cards[i].GameId));
                Assert.True(view.HandleKey(i < 3 ? Key.D1 : i < 7 ? Key.D2 : i < 9 ? Key.D3 : i == 9 ? Key.D4 : Key.D5, ModifierKeys.None));
            }
            await project.FlushAsync();
            view.RowsScroll.ScrollToTop();
            await RenderAsync(window, $"board-{width}", width, height);
            Assert.Equal("12 / 129 ranked", view.Progress.Text);
            Assert.Equal("Saved", window.SaveStatus.Text);
            foreach (FrameworkElement control in new FrameworkElement[] {view.Undo, view.Redo, view.AddTier, view.Tray, view.SelectedGame})
            {
                var rect = control.TransformToAncestor(window.Shell).TransformBounds(new Rect(control.RenderSize));
                Assert.True(rect.Width > 0 && new Rect(window.Shell.RenderSize).Contains(rect), control.Name);
            }
            Click(window.MenuToggle);
            Click(window.SidebarNewBoard);
            window.BoardName.Text = "favorites";
            Click(window.CreateBoard);
            Assert.NotEmpty(window.BoardError.Text);
            window.BoardName.Text = "Sound";
            Click(window.CreateBoard);
            Assert.Equal("0 / 129 ranked", view.Progress.Text);
            Assert.False(view.Undo.IsEnabled);
            Assert.True(view.HandleKey(Key.D4, ModifierKeys.None));
            Click(window.MenuToggle);
            Click(window.Earlier);
            window.RenameInput.Text = "Music";
            Click(window.RenameCollection);
            await RenderAsync(window, $"board-sidebar-{width}", width, height);
            Assert.Equal("Music", view.BoardTitle.Text);
            Assert.False(view.HandleKey(Key.D5, ModifierKeys.None));
            window.Boards.SelectedIndex = 1;
            Assert.Equal("Favorites", view.BoardTitle.Text);
            Click(view.Undo);
            Assert.Equal("11 / 129 ranked", view.Progress.Text);
            Click(view.Redo);
            Assert.Equal("12 / 129 ranked", view.Progress.Text);
            Assert.True(await window.CloseCurrentAsync());
            window.Close();
            window = WorkspaceWindow(root.FullName, delete: _ => confirm);
            await EnterProject(window, false);
            project = window.Session!;
            Assert.Equal(["Music", "Favorites"], project.Current.Boards.Select(b => b.Name));
            Click(window.MenuToggle);
            window.Boards.SelectedIndex = 0;
            Assert.Equal("1 / 129 ranked", window.Ranking.Progress.Text);
            Assert.False(window.Ranking.Undo.IsEnabled);
            Assert.Equal([first.Cards[0].GameId], project.Current.Boards[0].Tiers[3].Games);
            Assert.Equal(117, project.Current.Board(first.Id).Unranked.Length);
            Click(window.MenuToggle);
            Click(window.DeleteCollection);
            Assert.Equal(2, project.Current.Boards.Length);
            confirm = true;
            Click(window.DeleteCollection);
            Assert.Equal(first.Id, Assert.Single(project.Current.Boards).Id);
            Click(window.MenuToggle);
            Click(window.DeleteCollection);
            Assert.NotEmpty(window.RenameWarning.Text);
            Assert.Single(project.Current.Collections);
        }
        finally { await FinishWindow(window); root.Delete(true); }
    });

    [Theory]
    [InlineData(904, 530)]
    [InlineData(1044, 666)]
    public Task BoardWrappedDropScrolledLaneCustomTierAndReturn(int width, int height) => OnDispatcher(async () =>
    {
        var root = Directory.CreateTempSubdirectory("gt-drop-");
        await SeedBoardProject(root);
        var window = WorkspaceWindow(root.FullName);
        try
        {
            await EnterProject(window, false);
            StartBoard(window, "Rank");
            var view = window.Ranking;
            var project = window.Session!;
            RankingBoard Current() => project.Current.Boards.Single();
            await RenderAsync(window, $"drop-start-{width}", width, height);
            var firstPanel = Assert.Single(ChildrenOf<WrapPanel>(view.Lanes.Children[0]));
            var empty = firstPanel.TranslatePoint(default, view.Surface);
            Assert.Equal((Current().Tiers[0].Id, 0), view.ShowDrop(empty)!.Value);
            view.CommitDrop(empty);
            Assert.Single(Current().Tiers[0].Games);
            for (int i = 1; i < 20; i++)
            {
                Click(Tile(view, Current().Cards[i].GameId));
                view.HandleKey(Key.D1, ModifierKeys.None);
            }
            view.TrayScroll.ScrollToRightEnd();
            await RenderAsync(window, $"wrap-{width}", width, height);
            Assert.True(view.TrayScroll.HorizontalOffset > 0);
            var last = Current().Cards[^1].GameId;
            Click(Tile(view, last));
            Point left = Tile(view, Current().Cards[18].GameId).TranslatePoint(new Point(3, 10), view.Surface);
            Assert.Equal((Current().Tiers[0].Id, 18), view.ShowDrop(left)!.Value);
            Assert.IsType<Border>(Assert.Single(ChildrenOf<Canvas>(view.Lanes.Children[0])).Children[0]);
            view.CommitDrop(left);
            Assert.Equal(last, Current().Tiers[0].Games[18]);
            view.CommitDrop(new Point(-1, -1));
            Assert.Equal(last, Current().Tiers[0].Games[18]);
            view.RowsScroll.ScrollToBottom();
            await RenderAsync(window, $"drop-scroll-{width}", width, height);
            Assert.True(view.RowsScroll.VerticalOffset > 0);
            var lower = Assert.Single(ChildrenOf<WrapPanel>(view.Lanes.Children[4])).TranslatePoint(default, view.Surface);
            view.CommitDrop(lower);
            Assert.Equal([last], Current().Tiers[4].Games);
            view.CommitDrop(view.Tray.TranslatePoint(new Point(30, 25), view.Surface));
            Assert.Equal(last, Current().Unranked[^1]);
            Assert.Empty(Current().Tiers[4].Games);

            Click(view.AddTier);
            view.TierName.Text = "A";
            Click(view.ApplyTier);
            Assert.NotEmpty(view.EditError.Text);
            view.TierName.Text = "Replay next";
            view.Hex.Text = "#xyz";
            Click(view.ApplyTier);
            Assert.Contains("hex", view.EditError.Text, StringComparison.Ordinal);
            view.Hex.Text = "#294CB9";
            Click(view.ApplyTier);
            Assert.Equal("#294CB9", Current().Tiers[^1].Color.ToHex());
            Assert.True(view.HandleKey(Key.D6, ModifierKeys.None));
            Click(EditLane(view, 5));
            Assert.Equal("Tier name", AutomationProperties.GetName(view.TierName));
            Assert.False(view.HandleKey(Key.D1, ModifierKeys.None));
            await RenderAsync(window, $"board-tier-{width}", width, height);
            view.TierName.Text = "Encore";
            Click((Button)view.Palette.Children[4]);
            Click(view.TierUp);
            Assert.Equal("Encore", Current().Tiers[4].Name);
            Assert.Equal("#6FDED1", Current().Tiers[4].Color.ToHex());
            Assert.Equal([last], Current().Tiers[4].Games);
            Click(EditLane(view, 4));
            Click(view.RemoveTier);
            Assert.Equal(last, Current().Unranked[^1]);
            Click(view.Undo);
            Assert.Equal([last], Current().Tiers[4].Games);
            Assert.True(await window.CloseCurrentAsync());
            await EnterProject(window, false);
            Assert.Equal([last], window.Session!.Current.Boards[0].Tiers[4].Games);
        }
        finally { await FinishWindow(window); root.Delete(true); }
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task BoardFailedMoveRetryOrDiscard(bool retry) => OnDispatcher(async () =>
    {
        var root = Directory.CreateTempSubdirectory("gt-board-failure-");
        await SeedBoardProject(root);
        var window = WorkspaceWindow(root.FullName);
        try
        {
            await EnterProject(window, false);
            StartBoard(window, "Board");
            var session = window.Session!;
            await session.FlushAsync();
            session.BeforeCommit = _ => throw new IOException();
            Assert.True(window.Ranking.HandleKey(Key.D1, ModifierKeys.None));
            Assert.False(await window.CloseCurrentAsync());
            Assert.True(Shown(window.Recovery));
            Assert.False(window.Ranking.HandleKey(Key.D2, ModifierKeys.None));
            Assert.Empty(session.Committed.Boards[0].Tiers[0].Games);
            session.BeforeCommit = null;
            Click(retry ? window.RetryProject : window.DiscardProject);
            await session.FlushAsync();
            Assert.Equal(retry, window.Ranking.Undo.IsEnabled);
            Assert.Equal("Saved", window.SaveStatus.Text);
            Assert.True(await window.CloseCurrentAsync());
            await EnterProject(window, false);
            Assert.Equal(retry ? 1 : 0, window.Session!.Current.Boards[0].Tiers[0].Games.Length);
        }
        finally { await FinishWindow(window); root.Delete(true); }
    });

    [Fact]
    public Task BoardOneGameClickTargetsLightModeAndCollectionChanges() => OnDispatcher(async () =>
    {
        var root = Directory.CreateTempSubdirectory("gt-board-click-");
        var data = LongList();
        var setup = new Projects(root.FullName).Create("Tiny");
        setup.Add("Solo", data with { Entries = [.. data.Entries.Select((e, i) => e with { Included = i == 0 })] });
        Assert.True(await setup.TryCloseAsync());
        var window = WorkspaceWindow(root.FullName);
        try
        {
            await EnterProject(window, false);
            await RenderAsync(window, "solo-before", 1280, 720);
            window.ApplyPalette(MainWindow.Palette.Light, false, false);
            StartBoard(window, "One game");
            var view = window.Ranking;
            await RenderAsync(window, "solo-board", 1280, 720);
            var target = Assert.Single(ChildrenOf<Button>(view.Lanes.Children[1]),
                b => AutomationProperties.GetName(b) == "Move selection to A");
            Click(target);
            Assert.True(Shown(view.Complete));
            Assert.Empty(view.Pool.Children);
            Click(Assert.Single(ChildrenOf<Button>(view.Tray)));
            Assert.False(Shown(view.Complete));
            Click(view.Undo);
            Assert.True(Shown(view.Complete));
            await window.Session!.FlushAsync();
            Click(window.MenuToggle);
            window.Collections.SelectedIndex = 0;
            await RenderAsync(window, "solo-source", 904, 530);
            Assert.True(Shown(window.Shade));
            Assert.False(window.Workspace.IsEnabled);
            Click(window.Shade);
            Assert.True(window.Workspace.IsEnabled);
            await RenderAsync(window, "solo-edit", 904, 530);
            CellControl<TextBox>(window, window.TitleColumn, 0).SetCurrentValue(TextBox.TextProperty, "Changed");
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            await window.Session.FlushAsync();
            Assert.Equal("Changed", window.Session.Committed.Collections[0].Snapshot.Entries[0].Title);
            Click(window.MenuToggle);
            window.Boards.SelectedIndex = 0;
            Assert.StartsWith("Twins", view.SelectedGame.Text, StringComparison.Ordinal);
            Assert.True(Shown(view.Complete));
            Assert.True(view.Redo.IsEnabled);
            Click(view.Redo);
            Assert.False(Shown(view.Complete));
            Assert.Equal("Changed", window.Session.Current.Collections[0].Snapshot.Entries[0].Title);
        }
        finally { await FinishWindow(window); root.Delete(true); }
    });

    [Fact]
    public void BoardWrapCalculatorUsesGapAtRowBoundary()
    {
        Rect[] items = [new(5, 0, 50, 70), new(60, 0, 50, 70), new(5, 75, 50, 70)];
        Assert.Equal(0, BoardDropCalculator.ComputeIndex([], default));
        Assert.Equal(2, BoardDropCalculator.ComputeIndex(items, new Point(105, 50)));
        Assert.Equal(2, BoardDropCalculator.ComputeIndex(items, new Point(10, 100)));
        Assert.Equal(3, BoardDropCalculator.ComputeIndex(items, new Point(80, 100)));
        Assert.Equal((2, 79, 141), BoardDropCalculator.ComputeCaret(items, 2, 70));
    }
}
