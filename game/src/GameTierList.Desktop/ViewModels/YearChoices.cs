using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GameTierList.Application.Session;
using GameTierList.Core;

namespace GameTierList.Desktop.ViewModels;

public sealed partial class YearChoice(CollectionState source, Action changed) : ObservableObject
{
    internal CollectionState Source => source;
    public string Label => $"{source.Context.Year}   ·   {source.Name}   ·   {source.Entries.Length} games";
    [ObservableProperty] private bool _chosen;
    partial void OnChosenChanged(bool value) => changed();
}

public sealed partial class AcquisitionViewModel
{
    [ObservableProperty] private bool _combining;
    [ObservableProperty] private string _combinedName = "";
    [ObservableProperty] private string _combinationSummary = "";
    [ObservableProperty] private string _combineError = "";
    public ObservableCollection<YearChoice> Sources { get; } = [];

    [RelayCommand]
    private void PickYears()
    {
        if (Updating || IsFetching || HasPreview) return;
        var state = project.Session.Current;
        Sources.Clear();
        foreach (var id in state.CollectionOrder)
        {
            var source = state.Collection(id);
            if (source.Context.IsReplay) Sources.Add(new(source, UpdateSummaryForYears));
        }
        Combining = true;
        CombinedName = "Years in review";
        CombineError = "";
        UpdateSummaryForYears();
    }

    private void UpdateSummaryForYears()
    {
        var selected = Sources.Where(x => x.Chosen).Select(x => x.Source).ToArray();
        var rows = selected.SelectMany(x => x.Entries).GroupBy(x => x.Item).ToArray();
        int shared = rows.Count(g => g.Count() > 1);
        CombinationSummary = Sources.Count < 2 ? "Create at least two Replay collections first." :
            $"{selected.Length} selected   ·   {rows.Length} distinct AppIDs   ·   {shared} shared   ·   " +
            $"{rows.Count(g => g.Any(e => e.Included))} included";
    }

    [RelayCommand]
    private void CancelCombine() => Combining = false;

    [RelayCommand]
    private void Combine()
    {
        if (!Combining || project.EditsSuspended) return;
        var selected = Sources.Where(x => x.Chosen).Select(x => x.Source).ToArray();
        if (selected.Length < 2) { CombineError = "Select at least two collections."; return; }
        var state = project.Session.Current;
        if (selected.Any(c => !state.Collections.TryGetValue(c.Id, out var current) || !ReferenceEquals(current, c)))
        {
            CombineError = "A source changed. Cancel and select the collections again.";
            return;
        }
        var id = CollectionId.New();
        var ids = selected.Select(c => c.Id).ToArray();
        if (project.Execute("Combine years", s => s.Combine(id, CombinedName.Trim(), ids)) is SessionResult.Accepted)
        {
            Begin(null);
            project.ShowCollection(id);
        }
        else CombineError = project.Status;
    }
}

public sealed partial class CollectionViewModel
{
    private string _playedYear = FilterOption.AnyValue;
    public string PlayedYear { get => _playedYear; set => SetDetailFilter(ref _playedYear, value); }
    public IReadOnlyList<FilterOption> PlayedYears { get; }
    public bool IsCombined { get; }
    public IReadOnlyList<YearSummary> YearSummaries { get; }
    [ObservableProperty] private bool _showYearTotals;
    [RelayCommand]
    private void ToggleYearTotals() => ShowYearTotals = !ShowYearTotals;
}
