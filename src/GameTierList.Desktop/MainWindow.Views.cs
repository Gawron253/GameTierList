using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GameTierList.Desktop.Controls;

namespace GameTierList.Desktop;

public partial class MainWindow
{
    private bool posterView, headers;

    private void ToggleView(object sender, RoutedEventArgs e)
    {
        if (!CanEdit) return;
        editor!.EndTitleEdit();
        posterView = !posterView;
        ConfigureView();
        RefreshRows(revealSelection: true);
        if (posterView && (selectedId == null || Posters.SelectedItem != null)) FocusPoster();
    }

    private void ToggleHeaders(object sender, RoutedEventArgs e)
    {
        headers = !headers;
        ConfigureView();
    }

    private void ConfigureView()
    {
        ViewSwitch.Content = posterView ? "Table" : "Posters";
        CardSize.Visibility = ShowHeaders.Visibility = PosterArea.Visibility = posterView ? Visibility.Visible : Visibility.Collapsed;
        Games.Visibility = posterView && !headers ? Visibility.Collapsed : Visibility.Visible;
        Games.VerticalAlignment = posterView ? VerticalAlignment.Top : VerticalAlignment.Stretch;
        Games.Height = posterView ? 59 : double.NaN;
        Games.VerticalScrollBarVisibility = posterView ? ScrollBarVisibility.Hidden : ScrollBarVisibility.Auto;
        PosterArea.Margin = new Thickness(0, headers ? 64 : 0, Inspector.Visibility == Visibility.Visible ? 252 : 0, 0);
        FitInspector();
        Summary.Visibility = posterView ? Visibility.Collapsed : Visibility.Visible;
        Heading.MaxWidth = Session == null ? 365 : posterView ? 440 : 260;
        ShowHeaders.Content = headers ? "Hide columns" : "Columns";
    }

    private void CardSizeChanged(object sender, SelectionChangedEventArgs e)
    {
        double width = CardSize.SelectedIndex switch { 0 => 102, 2 => 174, _ => 134 };
        Resources["TileWidth"] = width;
        Resources["TileHeight"] = (width - 12) * 1.5 + 60;
        if (Posters.SelectedItem is PreviewRow row) Posters.ScrollIntoView(row);
    }

    private void UpdateInspector()
    {
        var row = Games.SelectedItem as PreviewRow;
        GameInfo.DataContext = row;
        Details.IsEnabled = Games.Items.Count != 0;
        if (row == null) Inspector.Visibility = Visibility.Collapsed;
        FitInspector();
        Details.Content = Inspector.Visibility == Visibility.Visible ? "Hide details" : "Details";
        PosterArea.Margin = new Thickness(0, headers ? 64 : 0, Inspector.Visibility == Visibility.Visible ? 252 : 0, 0);
    }

    private void FitInspector()
    {
        bool dock = !posterView && Inspector.Visibility == Visibility.Visible;
        Games.Margin = new Thickness(0, 0, dock ? 252 : 0, 0);
        // Statistics remain visible for the selected game in the inspector.
        ShareColumn.Visibility = SessionsColumn.Visibility = dock && Workspace.ActualWidth < 1060
            ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ToggleInspector(object sender, RoutedEventArgs e)
    {
        if (!CanEdit || Games.Items.Count == 0) return;
        if (Games.SelectedItem == null)
        {
            Games.SelectedIndex = 0;
            if (posterView) Posters.SelectedIndex = 0;
        }
        Inspector.Visibility = Inspector.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        UpdateInspector();
        if (posterView) Posters.ScrollIntoView(Games.SelectedItem);
    }

    private void PosterSelected(object sender, SelectionChangedEventArgs e)
    {
        if (!posterView || changingView || e.OriginalSource != Posters || Posters.SelectedItem is not PreviewRow row) return;
        selectedId = row.GameId;
        Games.SelectedItem = row;
        UpdateInspector();
        UpdateMoveButtons();
    }

    private void FocusPoster()
    {
        if (Posters.SelectedIndex < 0 && Posters.Items.Count > 0) Posters.SelectedIndex = 0;
        if (Posters.SelectedItem == null) return;
        Posters.ScrollIntoView(Posters.SelectedItem);
        Posters.UpdateLayout();
        if (Posters.ItemContainerGenerator.ContainerFromItem(Posters.SelectedItem) is ListBoxItem item) item.Focus();
        else Posters.Focus();
    }

    private void PosterKey(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.None || e.OriginalSource is CheckBox or Button) return;
        e.Handled = HandlePosterKey(e.Key);
    }

    internal bool HandlePosterKey(Key key)
    {
        if (!CanEdit || !posterView || Posters.Items.Count == 0) return false;
        int index = Math.Max(0, Posters.SelectedIndex);
        if (key == Key.Space) return HandleCollectionKey(Key.Space, ModifierKeys.None);
        if (key == Key.Enter)
        {
            if (Inspector.Visibility != Visibility.Visible) ToggleInspector(Posters, new RoutedEventArgs());
            DetailTitle.Focus();
            DetailTitle.SelectAll();
            return true;
        }
        int columns = 1;
        if (Posters.ItemContainerGenerator.ContainerFromIndex(index) is DependencyObject card &&
            VisualTreeHelper.GetParent(card) is VirtualizingTilePanel panel) columns = panel.Columns;
        int next = key switch
        {
            Key.Up => index - columns, Key.Down => index + columns,
            Key.Left => index - 1, Key.Right => index + 1,
            Key.Home => 0, Key.End => Posters.Items.Count - 1,
            _ => -1
        };
        if (next < 0) return false;
        Posters.SelectedIndex = Math.Min(next, Posters.Items.Count - 1);
        FocusPoster();
        return true;
    }
}
