using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using GameTierList.Core;

namespace GameTierList.Desktop;

public partial class MainWindow
{
    private Guid? boardId;
    private bool NamingBoard => BoardPrompt.Visibility == Visibility.Visible;
    private Guid? BoardSourceId => activeId ?? (boardId is Guid id ? Session!.Current.Board(id).CollectionId : null);

    private void NewBoardClick(object sender, RoutedEventArgs e)
    {
        if (Busy || invalidEdit || Session == null || BoardSourceId is not Guid id) return;
        editor?.EndTitleEdit();
        var source = Session.Current.Get(id);
        BoardSource.Text = $"{source.Snapshot.Entries.Count(row => row.Included == true)} games   ·   {source.Name}";
        BoardSource.ToolTip = source.Name;
        int number = 1;
        while (Session.Current.Boards.Any(b => b.Name.Equals($"Board {number}", StringComparison.OrdinalIgnoreCase))) number++;
        BoardName.Text = $"Board {number}";
        BoardError.Text = "";
        BoardPrompt.Visibility = Visibility.Visible;
        HideOverlay();
        ProjectChanged();
        BoardName.Focus();
        BoardName.SelectAll();
    }

    private void BoardPromptKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) CancelBoardClick(sender, e);
        else if (e.Key == Key.Enter && BoardName.IsKeyboardFocusWithin) CreateBoardClick(sender, e);
        else return;
        e.Handled = true;
    }

    private void CancelBoardClick(object sender, RoutedEventArgs e)
    {
        BoardPrompt.Visibility = Visibility.Collapsed;
        ProjectChanged();
    }

    private void CreateBoardClick(object sender, RoutedEventArgs e)
    {
        if (!NamingBoard || Session == null || BoardSourceId is not Guid source) return;
        try
        {
            var id = Session.CreateBoard(source, BoardName.Text);
            BoardPrompt.Visibility = Visibility.Collapsed;
            ActivateBoard(id);
        }
        catch (ArgumentException) { BoardError.Text = "Enter a unique board name without links."; }
    }

    private void SwitchBoard(object sender, SelectionChangedEventArgs e)
    {
        if (syncing || Boards.SelectedItem is not RankingBoard board) return;
        if (LeaveEditor()) ActivateBoard(board.Id);
        else RefreshSidebar();
    }

    private void ActivateBoard(Guid id)
    {
        Activate(null);
        NoCollections.Visibility = Visibility.Collapsed;
        boardId = id;
        Ranking.OpenBoard(Session!, id);
        RefreshSidebar();
    }
}
