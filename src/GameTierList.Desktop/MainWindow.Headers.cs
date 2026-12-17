using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using GameTierList.Core;

namespace GameTierList.Desktop;

public partial class MainWindow
{
    private readonly Dictionary<DataGridColumn, Button> sortButtons = [];
    private readonly Dictionary<DataGridColumn, TextBox> columnInputs = [];
    private readonly ComboBox inclusionFilter = new();
    private readonly ComboBox kindFilter = new();
    private DataGridColumn? sortedColumn;
    private bool descending;

    private CollectionFilter Filter => new(Search.Text, Demos.IsChecked == true, Playtests.IsChecked == true)
    {
        Inclusion = (InclusionFilter)inclusionFilter.SelectedItem,
        Kind = kindFilter.SelectedItem as GameKind?,
        Title = columnInputs[TitleColumn].Text,
        AppId = columnInputs[AppIdColumn].Text,
        Sessions = columnInputs[SessionsColumn].Text,
        Share = columnInputs[ShareColumn].Text,
        Position = columnInputs[PositionColumn].Text
    };

    private void ConfigureHeaders()
    {
        const string numeric = "Use a number, <, <=, > or >=. Use ? for missing values.";
        inclusionFilter.ItemsSource = Enum.GetValues<InclusionFilter>();
        kindFilter.ItemsSource = new object[] { "All types" }.Concat(Enum.GetValues<GameKind>().Cast<object>());
        ConfigureHeader(PositionColumn, "#", "Manual position. Use a number, <, <=, > or >=.");
        ConfigureHeader(ChoiceColumn, "Included", "Filter by collection choice", inclusionFilter);
        ConfigureHeader(TitleColumn, "Title", "Title contains");
        ConfigureHeader(AppIdColumn, "Steam AppID", "AppID contains");
        ConfigureHeader(KindColumn, "Type", "Filter by Replay type", kindFilter);
        ConfigureHeader(SessionsColumn, "Sessions", numeric);
        ConfigureHeader(ShareColumn, "Playtime share", "Percentage. " + numeric);
    }

    private void ConfigureHeader(DataGridColumn column, string label, string hint, ComboBox? options = null)
    {
        var sort = new Button
        {
            Style = (Style)Resources["Sort"], Content = label, Tag = label,
            ToolTip = $"Sort by {label}. Click again to reverse, then again for manual order."
        };
        sort.Click += (_, _) =>
        {
            if (sortedColumn == column && descending) SetSort(null);
            else SetSort(column, sortedColumn == column);
            RefreshRows();
        };
        sortButtons[column] = sort;

        Control filter;
        if (options != null)
        {
            options.Style = (Style)Resources["ColumnChoice"];
            options.SelectedIndex = 0;
            options.SelectionChanged += FilterChanged;
            filter = options;
        }
        else
        {
            var input = new TextBox { Style = (Style)Resources["ColumnInput"] };
            if (column == SessionsColumn || column == ShareColumn) input.Tag = "Any  ·  ?";
            input.TextChanged += FilterChanged;
            columnInputs[column] = input;
            filter = input;
        }
        filter.ToolTip = hint;
        AutomationProperties.SetName(filter, $"Filter {label}");
        column.Header = new StackPanel { Children = { sort, filter } };
    }

    private void SetSort(DataGridColumn? column, bool reverse = false)
    {
        sortedColumn = column;
        descending = reverse;
        foreach (var (key, button) in sortButtons)
        {
            button.Content = key == column ? $"{button.Tag} {(reverse ? "↓" : "↑")}" : button.Tag;
            button.Foreground = (Brush)Resources[key == column ? "Accent" : "Ink"];
        }
        ManualOrder.Visibility = column == null ? Visibility.Collapsed : Visibility.Visible;
    }

    // Sort only the projection. Equal keys keep their manual order and missing statistics stay last.
    private IEnumerable<PreviewRow> SortRows(IEnumerable<PreviewRow> matches)
    {
        if (sortedColumn == null) return matches;
        if (sortedColumn == TitleColumn || sortedColumn == KindColumn)
        {
            string TextOf(PreviewRow row) => sortedColumn == TitleColumn ? row.Title : row.Kind;
            return descending ? matches.OrderByDescending(TextOf, StringComparer.OrdinalIgnoreCase)
                : matches.OrderBy(TextOf, StringComparer.OrdinalIgnoreCase);
        }

        long? KeyOf(PreviewRow row)
        {
            if (sortedColumn == PositionColumn) return row.Position;
            if (sortedColumn == AppIdColumn) return row.AppId;
            if (sortedColumn == SessionsColumn) return row.Source.TotalSessions;
            if (sortedColumn == ShareColumn) return row.Source.TotalPlaytimePercentageX100;
            return row.Included switch { true => 0, false => 1, null => 2 };
        }

        var groups = matches.OrderBy(row => KeyOf(row) == null);
        return descending ? groups.ThenByDescending(KeyOf) : groups.ThenBy(KeyOf);
    }

    private void ResetFilters(bool showExtras)
    {
        changingView = true;
        SetSort(null);
        Search.Clear();
        inclusionFilter.SelectedIndex = kindFilter.SelectedIndex = 0;
        foreach (var input in columnInputs.Values) input.Clear();
        Demos.IsChecked = showExtras && rows.Any(r => r.Source.Kind == GameKind.Demo);
        Playtests.IsChecked = showExtras && rows.Any(r => r.Source.Kind == GameKind.Playtest);
    }

    private void ResetViewClick(object sender, RoutedEventArgs e)
    {
        ResetFilters(showExtras: true);
        RefreshRows(revealSelection: true);
    }

    private void ManualOrderClick(object sender, RoutedEventArgs e)
    {
        SetSort(null);
        RefreshRows(revealSelection: true);
    }
}
