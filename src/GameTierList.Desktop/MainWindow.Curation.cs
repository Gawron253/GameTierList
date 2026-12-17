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
    private static bool Matches(CollectionFilter filter, PreviewRow row) =>
        filter.Matches(row.Source, row.Title, row.Included, row.Position);
    private bool CanEdit => editor != null && activeOperation == null && Games.IsEnabled;

    private void StartList(IEnumerable<CollectionEntry> entries, bool showExtras)
    {
        changingView = true;
        selectedId = null;
        ViewTools.Visibility = Session != null ? Visibility.Visible : Visibility.Collapsed;
        Inspector.Visibility = Visibility.Collapsed;
        ConfigureView();
        issue = null;
        FindIssue.Visibility = Visibility.Collapsed;
        rows = [.. entries.Select((entry, index) => new PreviewRow(entry, index, editor?.GamesOnly == true))];
        int demos = rows.Count(r => r.Source.Kind == GameKind.Demo);
        int playtests = rows.Count(r => r.Source.Kind == GameKind.Playtest);
        Demos.Content = $"_Demos ({demos})";
        Playtests.Content = $"_Playtests ({playtests})";
        Demos.IsEnabled = demos > 0;
        Playtests.IsEnabled = playtests > 0;
        ResetFilters(showExtras);
        RefreshRows();
    }

    private void RefreshRows(bool revealSelection = false)
    {
        changingView = true;
        var filter = Filter;
        var visible = SortRows(rows.Where(row => Matches(filter, row))).ToArray();
        Games.ItemsSource = visible;
        var selected = visible.FirstOrDefault(row => row.GameId == selectedId);
        Games.SelectedItem = selected;
        Posters.ItemsSource = posterView ? visible : null;
        Posters.SelectedItem = selected;
        if (posterView && (selected != null || visible.Length != 0)) Posters.ScrollIntoView(selected ?? visible[0]);
        UpdateInspector();
        changingView = false;
        if (!posterView && selected != null && revealSelection)
        {
            Games.CurrentCell = new DataGridCellInfo(selected, Games.Columns[0]);
            Games.ScrollIntoView(selected);
        }
        else if (!posterView && selected == null && visible.Length != 0)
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
            if (!Matches(filter, row)) continue;
            matches++;
            if (editor?.CanBulkEdit(row.Source.Kind) != true) continue;
            classified++;
            canInclude |= row.Included == false;
            canSkip |= row.Included == true;
        }
        UpdateDetailStatus();
        GamesOnly.IsChecked = editor?.GamesOnly == true;
        BulkScope.Text = editor?.GamesOnly == true ? "Game matches" : "Classified matches";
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
        RemoveCover.Visibility = editor != null && Games.SelectedItem is PreviewRow { Cover: not null }
            ? Visibility.Visible : Visibility.Collapsed;
        if (Session != null) LayoutSidebar();
        int position = Games.SelectedIndex;
        bool movable = sortedColumn == null && editor != null && Games.SelectedItem is PreviewRow row && Matches(Filter, row);
        MoveUp.IsEnabled = movable && position > 0;
        MoveDown.IsEnabled = movable && position < Games.Items.Count - 1;
    }

    private void RowSelected(object sender, SelectionChangedEventArgs e)
    {
        if (changingView || e.OriginalSource != Games) return;
        if (Games.SelectedItem is PreviewRow row) selectedId = row.GameId;
        UpdateInspector();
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
        ResetFilters(showExtras: true);
        RefreshRows(revealSelection: true);
        if (posterView) FocusPoster(); else Games.Focus();
    }

    private void ReviewUpdated(object sender, DataTransferEventArgs e)
    {
        if (!CanEdit || changingView || e.TargetObject is not FrameworkElement { DataContext: PreviewRow row } ||
            row.Position > rows.Length || !ReferenceEquals(rows[row.Position - 1], row)) return;

        if (e.TargetObject is TextBox title)
        {
            editor!.Rename(row.GameId, row.Title);
            UpdateSaveState();
            Autosave();
            // Keep the text box alive while typing, even when the new title no
            // longer matches. The bulk scope already uses the updated title.
            if (!title.IsKeyboardFocusWithin && (sortedColumn == TitleColumn || !Matches(Filter, row)))
            {
                RefreshRows();
                return;
            }
        }
        UpdateTools();
        UpdateSaveState();
    }

    private void TitleFocusLost(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (changingView || editor == null) return;
        editor.EndTitleEdit();
        if (sender is not TextBox { DataContext: PreviewRow row } ||
            (sortedColumn != TitleColumn && Matches(Filter, row))) return;
        // A click on a checkbox must finish before changing the row under the pointer.
        if (Mouse.LeftButton == MouseButtonState.Pressed)
            AddHandler(MouseLeftButtonUpEvent, new MouseButtonEventHandler(FinishTitleClick), true);
        else RefreshTitleView();
    }

    private void FinishTitleClick(object sender, MouseButtonEventArgs e)
    {
        RemoveHandler(MouseLeftButtonUpEvent, new MouseButtonEventHandler(FinishTitleClick));
        RefreshTitleView();
    }

    private void RefreshTitleView()
    {
        if (!CanEdit) return;
        var filter = Filter;
        if (!SortRows(rows.Where(r => Matches(filter, r))).SequenceEqual(Games.Items.Cast<PreviewRow>()))
            RefreshRows();
    }

    private void ApplyEdit(Action<CollectionEditor> change)
    {
        if (!CanEdit) return;
        var current = editor!;
        var previous = current.Entries;
        current.EndTitleEdit();
        change(current);
        if (ReferenceEquals(previous, current.Entries) && GamesOnly.IsChecked == current.GamesOnly) return;
        bool gridFocused = Games.IsKeyboardFocusWithin;
        bool posterFocused = Posters.IsKeyboardFocusWithin;
        rows = [.. current.Entries.Select((entry, index) => new PreviewRow(entry, index, current.GamesOnly))];
        RefreshRows(revealSelection: true);
        Autosave();
        if (gridFocused) Games.Focus();
        if (posterFocused && posterView) FocusPoster();
    }

    private void InclusionClick(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox { DataContext: PreviewRow row }) ToggleRow(row);
    }

    private void ToggleRow(PreviewRow row)
    {
        if (!row.CanToggle) return;
        selectedId = row.GameId;
        ApplyEdit(current => current.Choose(row.GameId, row.Included != true));
    }

    private void SkipPendingClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: PreviewRow row } || row.Included != null) return;
        selectedId = row.GameId;
        ApplyEdit(current => current.Choose(row.GameId, false));
    }

    private void GamesOnlyClick(object sender, RoutedEventArgs e) =>
        ApplyEdit(current => current.SetGamesOnly(GamesOnly.IsChecked == true));

    private void BulkClick(object sender, RoutedEventArgs e) =>
        ApplyEdit(current => current.SetMatches(Filter, sender == IncludeMatches));

    private void MoveClick(object sender, RoutedEventArgs e) => MoveSelected(sender == MoveUp ? -1 : 1);

    private void MoveSelected(int direction)
    {
        if (sortedColumn == null && Games.SelectedItem is PreviewRow row)
            ApplyEdit(current => current.Move(row.GameId, Filter, direction));
    }

    private void HistoryClick(object sender, RoutedEventArgs e)
    {
        if (sender == UndoEdit) ApplyEdit(current => current.Undo());
        else ApplyEdit(current => current.Redo());
    }

    private void CollectionKeyDown(object sender, KeyEventArgs e)
    {
        if (NamingBoard) return;
        if (Session != null && Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.B)
        {
            ToggleSidebar(sender, e);
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Escape && Search.IsKeyboardFocusWithin)
        {
            Search.Clear();
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Space && (e.OriginalSource is not (DataGridCell or DataGridRow or DataGrid) || !Games.IsKeyboardFocusWithin))
            return; // Let native checkboxes, buttons and text fields handle Space.
        if (HandleCollectionKey(e.Key, Keyboard.Modifiers)) e.Handled = true;
    }

    internal bool HandleCollectionKey(Key key, ModifierKeys modifiers)
    {
        if (Results.Visibility != Visibility.Visible || !Filters.IsEnabled)
            return false;
        if (key == Key.Space && modifiers == ModifierKeys.None && CanEdit && Games.SelectedItem is PreviewRow { CanToggle: true } row)
        {
            ToggleRow(row);
            return true;
        }
        if (modifiers != ModifierKeys.Control) return false;
        if (key == Key.F)
        {
            Search.Focus();
            Search.SelectAll();
            return true;
        }
        if (!CanEdit || Search.IsKeyboardFocusWithin || kindFilter.IsKeyboardFocusWithin ||
            inclusionFilter.IsKeyboardFocusWithin || columnInputs.Values.Any(input => input.IsKeyboardFocusWithin)) return false;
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
