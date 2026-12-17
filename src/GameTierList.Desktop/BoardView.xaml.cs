using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GameTierList.Core;
using GameTierList.Infrastructure.Data;

namespace GameTierList.Desktop;

public partial class BoardView : UserControl
{
    private sealed record Lane(BoardTier Tier, int Number)
    {
        public Brush Fill => new SolidColorBrush(Color.FromRgb(Tier.Color.Red, Tier.Color.Green, Tier.Color.Blue));
        public Brush Ink => Tier.Color.PreferredInk() == TierInk.Black ? Brushes.Black : Brushes.White;
        public string Hint => $"Move selection to {Tier.Name}";
        public string EditLabel => $"Edit tier {Tier.Name}";
        public int Size => Tier.Name.Length < 4 ? 25 : 14;
    }

    private ProjectSession? session;
    private Guid id;
    private Guid? selected;
    private Guid? editing;
    private readonly Dictionary<Guid, Button> tiles = [];
    private readonly Dictionary<Guid, (FrameworkElement Row, WrapPanel Panel, Canvas Indicator)> rows = [];
    private RankingBoard Board => session!.Current.Board(id);
    private bool Ready => session is { Status: not ProjectStatus.Failed } && IsEnabled;
    private bool CanMove => Ready && Surface.IsEnabled;
    internal Guid? Selection => selected;

    public BoardView()
    {
        InitializeComponent();
        foreach (var color in new[] { "#FF7F7F", "#FFBF7F", "#FFDF7F", "#BFFF7F", "#6FDED1", "#83BAFF", "#B59BFF", "#EFA4DB" })
        {
            var swatch = new Button
            {
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)),
                ToolTip = color, Margin = new Thickness(2), Padding = new Thickness(0)
            };
            AutomationProperties.SetName(swatch, color);
            swatch.Click += (_, _) => Hex.Text = color;
            Palette.Children.Add(swatch);
        }
    }

    internal void ClearBoard()
    {
        StopPointer();
        session = null;
        selected = null;
        Visibility = Editor.Visibility = Visibility.Collapsed;
        Surface.IsEnabled = true;
        rows.Clear();
        tiles.Clear();
        Lanes.Children.Clear();
        Pool.Children.Clear();
    }

    internal void OpenBoard(ProjectSession project, Guid key)
    {
        session = project;
        id = key;
        Visibility = Visibility.Visible;
        var board = Board;
        var apps = project.Current.Get(board.CollectionId).Snapshot.Entries.ToDictionary(e => e.GameId, e => e.Observation.AppId);
        foreach (var card in board.Cards)
        {
            string label = $"{card.Title}   ·   App {apps[card.GameId]}";
            string credit = card.Cover?.SteamGridId is long grid ? $"\nSteamGridDB · Grid #{grid}" : "";
            var tile = new Button
            {
                Content = card, Style = (Style)Resources["Tile"], ContentTemplate = (DataTemplate)Resources["Face"],
                ToolTip = label + credit
            };
            AutomationProperties.SetName(tile, label);
            tile.GotKeyboardFocus += (_, _) => Select(card.GameId);
            tile.Click += (_, _) => Select(card.GameId);
            tile.PreviewMouseLeftButtonDown += StartPointer;
            tiles.Add(card.GameId, tile);
        }
        RefreshHeading();
        RefreshLayout();
        RowsScroll.ScrollToTop();
        TrayScroll.ScrollToLeftEnd();
        var pool = board.Unranked;
        Guid initial = pool.IsEmpty ? board.Tiers.First(t => !t.Games.IsEmpty).Games[0] : pool[0];
        Select(initial);
        tiles[initial].Focus();
    }

    internal void RefreshHeading()
    {
        BoardTitle.Text = Board.Name;
        BoardTitle.ToolTip = Board.Name;
        var item = session!.Current.Get(Board.CollectionId);
        Source.Text = $"From {item.Name}";
        Source.ToolTip = Source.Text;
    }

    private void Select(Guid game)
    {
        if (!CanMove || !tiles.TryGetValue(game, out var tile)) return;
        if (selected is Guid old) tiles[old].Tag = null;
        selected = game;
        tile.Tag = "selected";
        SelectedGame.Text = AutomationProperties.GetName(tile);
        SelectedGame.ToolTip = SelectedGame.Text;
    }

    // Reuse every tile. A move changes only its parent and insertion point.
    private void ArrangeCards(Panel target, IEnumerable<Guid> games)
    {
        int position = 0;
        foreach (var game in games)
        {
            var tile = tiles[game];
            if (position >= target.Children.Count || target.Children[position] != tile)
            {
                (tile.Parent as Panel)?.Children.Remove(tile);
                target.Children.Insert(position, tile);
            }
            position++;
        }
    }

    private void RefreshLayout()
    {
        var board = Board;
        foreach (var key in rows.Keys.Except(board.Tiers.Select(t => t.Id)).ToList())
        {
            Lanes.Children.Remove(rows[key].Row);
            rows.Remove(key);
        }
        for (int i = 0; i < board.Tiers.Length; i++)
        {
            var tier = board.Tiers[i];
            if (!rows.TryGetValue(tier.Id, out var lane))
            {
                var template = (DataTemplate)Resources["Lane"];
                var root = (FrameworkElement)template.LoadContent();
                rows[tier.Id] = lane = (root, (WrapPanel)root.FindName("Cards"), (Canvas)root.FindName("Indicator"));
            }
            if (lane.Row.DataContext is not Lane prior || prior.Tier != tier || prior.Number != i + 1)
                lane.Row.DataContext = new Lane(tier, i + 1);
            if (Lanes.Children.Count <= i || Lanes.Children[i] != lane.Row)
            {
                Lanes.Children.Remove(lane.Row);
                Lanes.Children.Insert(i, lane.Row);
            }
            ArrangeCards(lane.Panel, tier.Games);
        }
        var pool = board.Unranked;
        ArrangeCards(Pool, pool);
        Progress.Text = $"{board.Cards.Length - pool.Length} / {board.Cards.Length} ranked";
        Remaining.Text = $"{pool.Length} left";
        Complete.Visibility = pool.IsEmpty ? Visibility.Visible : Visibility.Collapsed;
        Undo.IsEnabled = session!.CanUndoBoard(id);
        Redo.IsEnabled = session.CanRedoBoard(id);
    }

    private void RevealSelection()
    {
        if (selected is not Guid game) return;
        var button = tiles[game];
        Surface.UpdateLayout();
        button.Focus();
        button.BringIntoView();
    }

    private void Place(Guid? tier, int gap)
    {
        if (!CanMove || selected is not Guid game) return;
        var board = Board;
        var changed = board.Place(game, tier, gap);
        if (changed != board)
        {
            session!.EditBoard(changed);
            RefreshLayout();
        }
        RevealSelection();
    }

    private void SendToTier(object sender, RoutedEventArgs e)
    {
        var lane = (Lane)((Button)sender).DataContext;
        Place(lane.Tier.Id, lane.Tier.Games.Length);
    }

    private void ReturnGame(object sender, RoutedEventArgs e) => Place(null, 0);
    private void UndoClick(object sender, RoutedEventArgs e) => History(false);
    private void RedoClick(object sender, RoutedEventArgs e) => History(true);

    private void History(bool redo)
    {
        if (!CanMove) return;
        if (redo) session!.RedoBoard(id);
        else session!.UndoBoard(id);
        RefreshLayout();
        RevealSelection();
    }

    private void BoardKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && pressed != null) { StopPointer(); e.Handled = true; return; }
        if (Editor.Visibility == Visibility.Visible)
        {
            if (e.Key == Key.Escape) CancelTierClick(sender, e);
            else if (e.Key == Key.Enter && e.OriginalSource is TextBox) ApplyClick(sender, e);
            else return;
            e.Handled = true;
            return;
        }
        if (HandleKey(e.Key, Keyboard.Modifiers)) e.Handled = true;
    }

    internal bool HandleKey(Key key, ModifierKeys modifiers)
    {
        if (!CanMove || pressed != null || selected is not Guid game) return false;
        var tiers = Board.Tiers;
        if (modifiers == ModifierKeys.None)
        {
            int number = key switch
            {
                >= Key.D0 and <= Key.D9 => key - Key.D0,
                >= Key.NumPad0 and <= Key.NumPad9 => key - Key.NumPad0,
                _ => -1
            };
            if (number < 0 || number > tiers.Length) return false;
            if (number == 0) Place(null, 0);
            else Place(tiers[number - 1].Id, tiers[number - 1].Games.Length);
            return true;
        }
        if (modifiers != ModifierKeys.Control) return false;
        var origin = tiers.FirstOrDefault(t => t.Games.Contains(game));
        switch (key)
        {
            case Key.Z: History(false); break;
            case Key.Y: History(true); break;
            case Key.Left or Key.Right when origin != null:
                int index = origin.Games.IndexOf(game);
                int gap = key == Key.Left ? index - 1 : index + 2;
                if (gap >= 0 && gap <= origin.Games.Length) Place(origin.Id, gap);
                break;
            case Key.Up or Key.Down:
                int target = origin == null ? (key == Key.Up ? tiers.Length - 1 : 0)
                    : tiers.IndexOf(origin) + (key == Key.Up ? -1 : 1);
                if (target == tiers.Length) Place(null, 0);
                else if (target >= 0) Place(tiers[target].Id, tiers[target].Games.Length);
                break;
            default: return false;
        }
        return true;
    }

    private void TrayWheel(object sender, MouseWheelEventArgs e)
    {
        TrayScroll.ScrollToHorizontalOffset(TrayScroll.HorizontalOffset - e.Delta);
        e.Handled = true;
    }

    private void TierEdit(object sender, RoutedEventArgs e)
    {
        if (!CanMove) return;
        var tier = sender == AddTier ? null : ((Lane)((Button)sender).DataContext).Tier;
        editing = tier?.Id;
        TierName.Text = tier?.Name ?? "";
        Hex.Text = tier?.Color.ToHex() ?? "#83BAFF";
        EditTitle.Text = tier == null ? "Add tier" : "Edit tier";
        EditError.Text = "";
        TierActions.Visibility = tier == null ? Visibility.Collapsed : Visibility.Visible;
        TierUp.IsEnabled = tier != Board.Tiers[0];
        TierDown.IsEnabled = tier != Board.Tiers[^1];
        RemoveTier.IsEnabled = Board.Tiers.Length > 1;
        Editor.Visibility = Visibility.Visible;
        Surface.IsEnabled = false;
        TierName.Focus();
        TierName.SelectAll();
    }

    private void CancelTierClick(object sender, RoutedEventArgs e) => CloseTierEditor();

    private void CloseTierEditor()
    {
        Editor.Visibility = Visibility.Collapsed;
        Surface.IsEnabled = true;
        AddTier.Focus();
    }

    private void ShiftTier(object sender, RoutedEventArgs e) => SaveTier(sender == TierUp ? -1 : 1);
    private void ApplyClick(object sender, RoutedEventArgs e) => SaveTier(0);

    private void SaveTier(int direction)
    {
        if (!Ready || Editor.Visibility != Visibility.Visible) return;
        var value = Hex.Text.Trim();
        if (value.Length != 7 || value[0] != '#' || !uint.TryParse(value.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var rgb))
        {
            EditError.Text = "Choose a color or enter six hex digits after #.";
            return;
        }
        var color = new TierColor((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        try
        {
            var changed = editing is Guid key ? Board.EditTier(key, TierName.Text, color).MoveTier(key, direction)
                : Board.AddTier(TierName.Text, color);
            session!.EditBoard(changed);
            CloseTierEditor();
            RefreshLayout();
            rows[editing ?? changed.Tiers[^1].Id].Row.BringIntoView();
        }
        catch (ArgumentException) { EditError.Text = "Enter a unique name without links. Unranked is reserved."; }
    }

    private void RemoveClick(object sender, RoutedEventArgs e)
    {
        if (!Ready || editing is not Guid key || Board.Tiers.Length < 2) return;
        session!.EditBoard(Board.RemoveTier(key));
        CancelTierClick(sender, e);
        RefreshLayout();
    }
}
