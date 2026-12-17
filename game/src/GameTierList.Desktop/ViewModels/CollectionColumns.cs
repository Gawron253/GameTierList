using System.Collections;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GameTierList.Core;

namespace GameTierList.Desktop.ViewModels;

public enum GameColumn { Title, AppID, Included, Type, Sessions, Playtime, Status }

public sealed partial class CollectionViewModel
{
    private string _inclusionFilter = FilterOption.AnyValue;
    public string InclusionFilter { get => _inclusionFilter; set => SetDetailFilter(ref _inclusionFilter, value); }
    public IReadOnlyList<FilterOption> InclusionOptions { get; } =
        [new("*", "Any inclusion"), new("yes", "Included"), new("no", "Excluded")];

    [ObservableProperty] private string _titleFilter = "";
    [ObservableProperty] private string _appIdFilter = "";
    [ObservableProperty] private string _sessionsFilter = "";
    [ObservableProperty] private string _playtimeFilter = "";
    private NumericFilter _ids, _sessions, _playtime;
    private GameId? _hiddenSelection;

    public GameColumn? SortColumn { get; private set; }
    public bool Descending { get; private set; }
    public bool IsSorted => SortColumn.HasValue;
    public bool HasViewChanges => IsSorted || IsFiltered;
    public string SortLabel => IsSorted ? $"{SortColumn} {(Descending ? "↓" : "↑")}" : "";
    internal GameId[] VisibleGameOrder() => View.Cast<EntryViewModel>().Select(e => e.Item).ToArray();
    public string RangeHint => !_ids.Valid || !_sessions.Valid || !_playtime.Valid
        ? "Invalid range. Try 2..10, >=2 or ? for missing."
        : IsReplay ? "Use 2..10 for a range, >=2 for a minimum or ? for missing. Playtime is in percent."
        : "Use ? to find missing titles or AppIDs. AppID ranges use 2..10.";

    private int ColumnFilterCount =>
        Active(TitleFilter) + Active(AppIdFilter) + Active(SessionsFilter) + Active(PlaytimeFilter);

    private static int Active(string input) => string.IsNullOrWhiteSpace(input) ? 0 : 1;

    partial void OnTitleFilterChanged(string value) => OnDetailFiltersChanged();
    partial void OnAppIdFilterChanged(string value)
    {
        _ids = NumericFilter.Parse(value);
        OnDetailFiltersChanged();
    }
    partial void OnSessionsFilterChanged(string value)
    {
        _sessions = NumericFilter.Parse(value);
        OnDetailFiltersChanged();
    }
    partial void OnPlaytimeFilterChanged(string value)
    {
        _playtime = NumericFilter.Parse(value, percent: true);
        OnDetailFiltersChanged();
    }

    private bool MatchesColumns(EntryViewModel row)
    {
        var facts = row.Facts.Annual;
        string title = TitleFilter.Trim();
        return (title == "?" ? row.MissingName : row.Title.Contains(title, StringComparison.CurrentCultureIgnoreCase))
            && (_playedYear == "*" || row.Facts.YearRows.Any(y => y.Year.ToString(System.Globalization.CultureInfo.InvariantCulture) == _playedYear))
            && (_progressFilter == "*" || row.Status.ToString() == _progressFilter)
            && (!ReplayingOnly || row.Replaying) && (!PerfectOnly || row.Perfect)
            && (_inclusionFilter == "*" || row.Included == (_inclusionFilter == "yes"))
            && _ids.Matches(row.Item.SteamId) && _sessions.Matches(facts?.TotalSessions)
            && _playtime.Matches(facts?.TotalPlaytimePercentageX100 / 100m);
    }

    [RelayCommand]
    public void SortBy(GameColumn column)
    {
        if (SortColumn == column && Descending) ClearSort();
        else SetSort(column, SortColumn == column);
    }

    [RelayCommand]
    private void ClearSort() => SetSort(null, false);

    private void SetSort(GameColumn? column, bool descending)
    {
        SortColumn = column;
        Descending = descending;
        ((ListCollectionView)View).CustomSort = column is { } key ? new RowComparer(key, descending) : null;
        OnPropertyChanged(nameof(IsSorted));
        OnPropertyChanged(nameof(SortLabel));
        OnPropertyChanged(nameof(HasViewChanges));
        OnPropertyChanged(nameof(FilterSummary));
        NotifyMutationCommands();
        FilterOrSearchChanged?.Invoke(this, EventArgs.Empty);
    }

    private void RefreshRows()
    {
        var selected = SelectedEntry?.Item ?? _hiddenSelection;
        View.Refresh();
        if (selected is { } id)
        {
            var row = Entries.FirstOrDefault(e => e.Item == id);
            bool visible = row != null && View.Contains(row);
            _hiddenSelection = visible || row == null ? null : id;
            SelectedEntry = visible ? row : null;
        }
    }

    private sealed class RowComparer(GameColumn column, bool descending) : IComparer
    {
        public int Compare(object? x, object? y)
        {
            var a = (EntryViewModel)x!;
            var b = (EntryViewModel)y!;
            var left = a.Facts.Annual;
            var right = b.Facts.Annual;
            int CompareNumber(long? first, long? second) => !first.HasValue || !second.HasValue
                ? second.HasValue.CompareTo(first.HasValue) : Direction(first.Value.CompareTo(second.Value));
            int Direction(int order) => descending ? -Math.Sign(order) : order;

            int result = column switch
            {
                GameColumn.Title => Direction(StringComparer.CurrentCultureIgnoreCase.Compare(a.Title, b.Title)),
                GameColumn.AppID => CompareNumber(a.Item.SteamId, b.Item.SteamId),
                GameColumn.Included => Direction(a.Included.CompareTo(b.Included)),
                GameColumn.Status => Direction(a.Status.CompareTo(b.Status)),
                GameColumn.Type => Direction(string.CompareOrdinal(a.Facts.Kind.ToString(), b.Facts.Kind.ToString())),
                GameColumn.Sessions => CompareNumber(left?.TotalSessions, right?.TotalSessions),
                GameColumn.Playtime => CompareNumber(left?.TotalPlaytimePercentageX100, right?.TotalPlaytimePercentageX100),
                _ => throw new InvalidOperationException()
            };
            return result == 0 ? a.Position.CompareTo(b.Position) : result;
        }
    }
}
