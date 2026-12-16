using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using GameTierList.Core;

namespace GameTierList.Desktop;

public partial class MainWindow
{
    private bool changingView;
    private Guid? selectedId;
    private PreviewRow? issue;
    private CollectionFilter Filter => new(Search.Text, Demos.IsChecked == true, Playtests.IsChecked == true);
    private bool CanEdit => editor != null && activeOperation == null && Games.IsEnabled;

    private void StartList(IEnumerable<CollectionEntry> entries, bool showExtras)
    {
        changingView = true;
        selectedId = null;
        issue = null;
        FindIssue.Visibility = Visibility.Collapsed;
        Search.Clear();
        rows = [.. entries.Select((entry, index) => new PreviewRow(entry, index))];
        bool hasDemos = rows.Any(r => r.Source.Kind == GameKind.Demo);
        bool hasPlaytests = rows.Any(r => r.Source.Kind == GameKind.Playtest);
        Demos.IsEnabled = hasDemos;
        Playtests.IsEnabled = hasPlaytests;
        Demos.IsChecked = showExtras && hasDemos;
        Playtests.IsChecked = showExtras && hasPlaytests;
        RefreshRows();
    }

    private void RefreshRows(bool revealSelection = false)
    {
        changingView = true;
        var filter = Filter;
        var visible = rows.Where(row => filter.Matches(row.Source, row.Title)).ToArray();
        Games.ItemsSource = visible;
        var selected = visible.FirstOrDefault(row => row.GameId == selectedId);
        Games.SelectedItem = selected;
        changingView = false;
        if (selected != null && revealSelection)
        {
            Games.CurrentCell = new DataGridCellInfo(selected, Games.Columns[0]);
            Games.ScrollIntoView(selected);
        }
        else if (selected == null && visible.Length != 0)
            Games.ScrollIntoView(visible[0]);
        UpdateTools();
        UpdateSaveState();
    }

    private void UpdateTools()
    {
        var filter = Filter;
        int matches = 0, classified = 0;
        bool canInclude = false, canSkip = false;
        foreach (var row in rows)
        {
            if (!filter.Matches(row.Source, row.Title)) continue;
            matches++;
            if (row.Source.Kind == GameKind.Unclassified) continue;
            classified++;
            canInclude |= row.Included == false;
            canSkip |= row.Included == true;
        }
        MatchCount.Text = $"{matches} of {rows.Length}";
        ClearSearch.IsEnabled = Search.Text.Length != 0;
        IncludeMatches.Content = $"Include {classified}";
        SkipMatches.Content = $"Skip {classified}";
        IncludeMatches.IsEnabled = editor != null && canInclude;
        SkipMatches.IsEnabled = editor != null && canSkip;
        UndoEdit.IsEnabled = editor?.CanUndo == true;
        RedoEdit.IsEnabled = editor?.CanRedo == true;
        UpdateMoveButtons();
    }

    private void UpdateMoveButtons()
    {
        int position = Games.SelectedIndex;
        bool movable = editor != null && Games.SelectedItem is PreviewRow row && Filter.Matches(row.Source, row.Title);
        MoveUp.IsEnabled = movable && position > 0;
        MoveDown.IsEnabled = movable && position < Games.Items.Count - 1;
    }

    private void RowSelected(object sender, SelectionChangedEventArgs e)
    {
        if (changingView || e.OriginalSource != Games) return;
        if (Games.SelectedItem is PreviewRow row) selectedId = row.GameId;
        UpdateMoveButtons();
    }

    private void FilterChanged(object sender, RoutedEventArgs e)
    {
        if (changingView || Results.Visibility != Visibility.Visible) return;
        editor?.EndTitleEdit();
        RefreshRows();
    }

    private void ClearSearchClick(object sender, RoutedEventArgs e)
    {
        Search.Clear();
        Search.Focus();
    }

    private void FindIssueClick(object sender, RoutedEventArgs e)
    {
        if (!CanEdit || issue == null) return;
        changingView = true;
        selectedId = issue.GameId;
        Search.Clear();
        if (issue.Source.Kind == GameKind.Demo) Demos.IsChecked = true;
        if (issue.Source.Kind == GameKind.Playtest) Playtests.IsChecked = true;
        RefreshRows(revealSelection: true);
        Games.Focus();
    }

    private void ReviewUpdated(object sender, DataTransferEventArgs e)
    {
        if (!CanEdit || changingView || e.TargetObject is not FrameworkElement { DataContext: PreviewRow row } ||
            row.Position > rows.Length || !ReferenceEquals(rows[row.Position - 1], row)) return;

        if (e.TargetObject is TextBox title)
        {
            editor!.Rename(row.GameId, row.Title);
            // Keep the text box alive while typing, even when the new title no
            // longer matches. The bulk scope already uses the updated title.
            if (!title.IsKeyboardFocusWithin && !Filter.Matches(row.Source, row.Title))
            {
                RefreshRows();
                return;
            }
        }
        else if (e.TargetObject is ComboBox)
            editor!.Choose(row.GameId, row.Included);
        UpdateTools();
        UpdateSaveState();
    }

    private void TitleFocusLost(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (changingView || editor == null) return;
        editor.EndTitleEdit();
        if (sender is TextBox { DataContext: PreviewRow row } && !Filter.Matches(row.Source, row.Title))
            RefreshRows();
    }

    private void ApplyEdit(Action<CollectionEditor> change)
    {
        if (!CanEdit) return;
        var current = editor!;
        var previous = current.Entries;
        current.EndTitleEdit();
        change(current);
        if (ReferenceEquals(previous, current.Entries)) return;
        bool gridFocused = Games.IsKeyboardFocusWithin;
        rows = [.. current.Entries.Select((entry, index) => new PreviewRow(entry, index))];
        RefreshRows(revealSelection: true);
        if (gridFocused) Games.Focus();
    }

    private void BulkClick(object sender, RoutedEventArgs e) =>
        ApplyEdit(current => current.SetMatches(Filter, sender == IncludeMatches));

    private void MoveClick(object sender, RoutedEventArgs e) => MoveSelected(sender == MoveUp ? -1 : 1);

    private void MoveSelected(int direction)
    {
        if (Games.SelectedItem is PreviewRow row)
            ApplyEdit(current => current.Move(row.GameId, Filter, direction));
    }

    private void HistoryClick(object sender, RoutedEventArgs e)
    {
        if (sender == UndoEdit) ApplyEdit(current => current.Undo());
        else ApplyEdit(current => current.Redo());
    }

    private void CollectionKeyDown(object sender, KeyEventArgs e)
    {
        if (HandleCollectionKey(e.Key, Keyboard.Modifiers)) e.Handled = true;
    }

    internal bool HandleCollectionKey(Key key, ModifierKeys modifiers)
    {
        if (Results.Visibility != Visibility.Visible || !Filters.IsEnabled || modifiers != ModifierKeys.Control)
            return false;
        if (key == Key.F)
        {
            Search.Focus();
            Search.SelectAll();
            return true;
        }
        if (!CanEdit || Search.IsKeyboardFocusWithin) return false;
        switch (key)
        {
            case Key.Z: ApplyEdit(current => current.Undo()); break;
            case Key.Y: ApplyEdit(current => current.Redo()); break;
            case Key.Up: MoveSelected(-1); break;
            case Key.Down: MoveSelected(1); break;
            default: return false;
        }
        return true;
    }
}
