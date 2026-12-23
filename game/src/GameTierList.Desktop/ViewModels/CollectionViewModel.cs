using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Data;
using System.Windows.Media;
using GameTierList.Infrastructure;
using GameTierList.Infrastructure.Assets;
using System.Windows.Media.Imaging;
using GameTierList.Application.Assets;
using GameTierList.Application.Covers;
using GameTierList.Application.Session;
using GameTierList.Core;
using GameTierList.Desktop.Services;
using GameTierList.Infrastructure.Exports;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EntryCoverStatus = GameTierList.Application.Covers.CoverStatus;

namespace GameTierList.Desktop.ViewModels;

/// <summary>Visual filter chips for collection curation. Filters affect display only, never stored order or exports.</summary>
public enum CollectionFilterMode
{
    All,
    Included,
    Excluded,
    NoCover,
    NeedsAttention,
}

/// <summary>
/// One choice in a details filter list. <see cref="Value"/> is <see cref="AnyValue"/> for no filter and
/// <see cref="UnknownValue"/> for games without the detail; the label carries the matching show count.
/// </summary>
public sealed record FilterOption(string Value, string Label)
{
    public const string AnyValue = "*";
    public const string UnknownValue = "?";

    /// <summary>Screen readers and UI Automation announce the label, not the record shape.</summary>
    public override string ToString() => Label;
}

/// <summary>
/// Curation of one collection: inclusion, explicit manual order, custom titles, cover acquisition,
/// reviewed cover recovery, reviewed refresh, and deletion. Search and filter chips only filter the view;
/// they never change membership, order, or export scope.
/// </summary>
public sealed partial class CollectionViewModel : ObservableObject
{
    private readonly ProjectViewModel _project;
    private readonly Dictionary<GameId, CoverEntryStatus> _coverStatuses = [];
    private bool _updating;
    private int _inspection;
    private CoverProvenance? _inspectedCover;
    private CoverReplacement? _offer;
    private string? _loadedOverride;
    private readonly HashSet<AssetHash> _checkedAssets = [];
    private readonly HashSet<AssetHash> _brokenAssets = [];
    private bool _scanning;
    private bool _showingDamageSummary;
    private bool _initialized;
    private string _kindFilter = FilterOption.AnyValue;
    private string _controllerFilter = FilterOption.AnyValue;
    private string _vrFilter = FilterOption.AnyValue;
    private string _deckFilter = FilterOption.AnyValue;

    [ObservableProperty]
    private string _name = string.Empty;

    [ObservableProperty]
    private string _contextLabel = string.Empty;

    [ObservableProperty]
    private string _summary = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFiltered), nameof(HasViewChanges), nameof(ShowInlineBulkActions), nameof(CanReorder), nameof(FilterSummary), nameof(HasSearchText))]
    [NotifyCanExecuteChangedFor(nameof(MoveUpCommand), nameof(MoveDownCommand), nameof(MoveToTopCommand), nameof(MoveToBottomCommand))]
    private string _searchText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFiltered), nameof(HasViewChanges), nameof(ShowInlineBulkActions), nameof(CanReorder), nameof(FilterSummary))]
    [NotifyCanExecuteChangedFor(nameof(MoveUpCommand), nameof(MoveDownCommand), nameof(MoveToTopCommand), nameof(MoveToBottomCommand))]
    private CollectionFilterMode _filterMode = CollectionFilterMode.All;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AllChipLabel))]
    private int _totalCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IncludedChipLabel))]
    private int _includedCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ExcludedChipLabel))]
    private int _excludedCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NoCoverChipLabel))]
    private int _noCoverCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AttentionChipLabel))]
    private int _needsAttentionCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FilterSummary), nameof(IncludeVisibleLabel), nameof(ExcludeVisibleLabel))]
    private int _visibleCount;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(FilterSummary))]
    private int _visibleIncludedCount;

    [ObservableProperty]
    private bool _showDetailFilters;

    public IReadOnlyList<FilterOption> KindOptions { get; } = [new("*", "All types"), new("Game", "Game"), new("Demo", "Demo"), new("Playtest", "Playtest"), new("Unclassified", "Unclassified")];
    public IReadOnlyList<FilterOption> ControllerOptions { get; } = DeviceOptions("Controller");
    public IReadOnlyList<FilterOption> DeckOptions { get; } = DeviceOptions("Deck");
    public IReadOnlyList<FilterOption> VrOptions { get; } = DeviceOptions("VR");

    private static FilterOption[] DeviceOptions(string name) =>
        [new("*", $"Any {name}"), new("yes", $"{name} · Yes"), new("no", $"{name} · No"), new("?", $"{name} · Unknown")];


    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowInlineFetchDetails))]
    private bool _isFetchingDetails;

    [ObservableProperty]
    private string _detailsStatus = string.Empty;

    [ObservableProperty]
    private int _detailsProgressCompleted;

    [ObservableProperty]
    private int _detailsProgressTotal = 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsGridView), nameof(IsListView))]
    private CollectionViewMode _viewMode;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EffectiveDensity), nameof(TileWidth), nameof(TileHeight), nameof(PosterHeight), nameof(PosterWidth), nameof(DesiredThumbnailHeight))]
    private CardDensity _density;

    /// <summary>0 = normal viewport, 1 = compact (&lt;260 DIP), 2 = ultra-compact (&lt;225 DIP, e.g. 960x540 with cover + save-failed banners).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCompactViewport), nameof(IsNotCompactViewport), nameof(EffectiveDensity), nameof(TileWidth), nameof(TileHeight), nameof(PosterHeight), nameof(PosterWidth), nameof(DesiredThumbnailHeight))]
    private int _compactViewportLevel;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowInlineBulkActions), nameof(ShowInlineFetchDetails))]
    private bool _isNarrowToolbar;

    [ObservableProperty]
    private bool _inspectorOpen;

    [ObservableProperty]
    private bool _isRenamingInline;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedEntry))]
    [NotifyCanExecuteChangedFor(nameof(ChooseCoverCommand), nameof(ToggleSelectedCommand), nameof(MoveUpCommand), nameof(MoveDownCommand), nameof(MoveToTopCommand), nameof(MoveToBottomCommand), nameof(SetTitleOverrideCommand), nameof(ClearTitleOverrideCommand))]
    private EntryViewModel? _selectedEntry;

    [ObservableProperty]
    private string _selectedReferencingBoards = "None";

    [ObservableProperty]
    private string _renameText = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SetTitleOverrideCommand))]
    private string _titleOverrideText = string.Empty;

    [ObservableProperty]
    private string _coverStatus = string.Empty;

    [ObservableProperty]
    private bool _isFetchingCovers;

    [ObservableProperty]
    private int _coverProgressCompleted;

    [ObservableProperty]
    private int _coverProgressTotal = 1;

    [ObservableProperty]
    private string _refreshStatus = string.Empty;

    [ObservableProperty]
    private bool _isCheckingUpdates;

    [ObservableProperty]
    private string _selectedCoverText = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreateBoardCommand))]
    private string _newBoardName = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(MarkCoverMissingCommand), nameof(UseNewCoverCommand))]
    private bool _selectedCoverBroken;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(UseNewCoverCommand))]
    private ImageSource? _offerThumbnail;

    /// <summary>Creates a collection curation view model initialized from portable UI preferences.</summary>
    public CollectionViewModel(ProjectViewModel project, CollectionId id)
    {
        _project = project;
        Id = id;
        var source = project.Session.Current.Collection(id);
        IsReplay = source.Context.IsReplay;
        IsManual = source.Context.IsManual;
        IsCombined = source.Context.IsCombined;
        YearSummaries = IsCombined ? CombinedYears.Summaries(project.Session.Current.Snapshots[source.AppliedSnapshot]) : [];
        PlayedYears = [new("*", "All years"), .. YearSummaries.Select(x => x.Year).Distinct()
            .Select(year => new FilterOption(year.ToString(CultureInfo.InvariantCulture), $"Played in {year}"))];
        ShowYearTotals = IsCombined;
        _viewMode = project.App.Preferences.Current.CollectionViewMode;
        _density = project.App.Preferences.Current.CollectionDensity;
        _inspectorOpen = project.App.Preferences.Current.CollectionInspectorOpen;
        View = CollectionViewSource.GetDefaultView(Entries);
        View.Filter = Matches;
        _initialized = true;
    }

    /// <summary>Raised after a keyboard order move so the view can scroll and keep keyboard focus on the moved entry.</summary>
    public event EventHandler<EntryViewModel>? EntryMoved;

    /// <summary>Raised when the user changes search text or filter chip so the view resets scroll to the top of results.</summary>
    public event EventHandler? FilterOrSearchChanged;

    public CollectionId Id { get; }

    public ProjectViewModel Project => _project;

    /// <summary>Formatted filter chip labels so UI Automation announces full text rather than raw numbers.</summary>
    public string AllChipLabel => $"All ({TotalCount})";

    public string IncludedChipLabel => $"Included ({IncludedCount})";

    public string ExcludedChipLabel => $"Excluded ({ExcludedCount})";

    public string NoCoverChipLabel => $"No cover ({NoCoverCount})";

    public string AttentionChipLabel => $"Attention ({NeedsAttentionCount})";

    public string IncludeVisibleLabel => $"Include shown ({VisibleCount})";

    public string ExcludeVisibleLabel => $"Exclude shown ({VisibleCount})";

    public string KindFilter { get => _kindFilter; set => SetDetailFilter(ref _kindFilter, value); }
    public string ControllerFilter { get => _controllerFilter; set => SetDetailFilter(ref _controllerFilter, value); }
    public string DeckFilter { get => _deckFilter; set => SetDetailFilter(ref _deckFilter, value); }
    public string VrFilter { get => _vrFilter; set => SetDetailFilter(ref _vrFilter, value); }
    public int ActiveDetailFilterCount =>
        ColumnFilterCount + Selected(_playedYear) + Selected(_progressFilter) + (PerfectOnly ? 1 : 0) + (ReplayingOnly ? 1 : 0) + Selected(_inclusionFilter) + Selected(_kindFilter) +
        Selected(_controllerFilter) + Selected(_deckFilter) + Selected(_vrFilter);

    private static int Selected(string filter) => filter == FilterOption.AnyValue ? 0 : 1;

    public bool HasDetailFilters => ActiveDetailFilterCount > 0;

    public string DetailFiltersLabel => HasDetailFilters ? $"Filters ({ActiveDetailFilterCount})" : "Filters";


    public ObservableCollection<EntryViewModel> Entries { get; } = [];

    public ICollectionView View { get; }

    public bool HasSelectedEntry => SelectedEntry is not null;

    /// <summary>True while the background check of selected cover files runs. Tests wait for it before changing cover files.</summary>
    internal bool IsCheckingCovers => _scanning;

    public bool HasSearchText => !string.IsNullOrWhiteSpace(SearchText);

    public bool IsFiltered => FilterMode != CollectionFilterMode.All || !string.IsNullOrWhiteSpace(SearchText) || HasDetailFilters;

    public bool CanReorder => !HasViewChanges && !_project.EditsSuspended;

    public bool IsGridView => ViewMode == CollectionViewMode.Grid;

    public bool IsListView => ViewMode == CollectionViewMode.List;

    public bool IsCompactViewport => CompactViewportLevel > 0;

    /// <summary>Effective card density (steps down to Compact on short viewports without altering saved Density).</summary>
    public CardDensity EffectiveDensity => IsCompactViewport ? CardDensity.Compact : Density;

    public bool IsNotCompactViewport => CompactViewportLevel == 0;

    /// <summary>When narrow (&lt;1000 DIP), Include/Exclude all fold cleanly into the overflow menu so the filter bar stays single-row.</summary>
    public bool ShowInlineBulkActions => !IsNarrowToolbar && !IsFiltered;

    /// <summary>The inline Fetch details button folds into the overflow menu on narrow viewports and gives way to Stop while running.</summary>
    public bool ShowInlineFetchDetails => !IsNarrowToolbar && !IsFetchingDetails;

    public double TileWidth => IsCompactViewport
        ? 108
        : EffectiveDensity switch
        {
            CardDensity.Compact => 116,
            CardDensity.Large => 168,
            _ => 142,
        };

    public double PosterHeight => CompactViewportLevel >= 2
        ? 112
        : CompactViewportLevel == 1
            ? 126
            : EffectiveDensity switch
            {
                CardDensity.Compact => 130,
                CardDensity.Large => 204,
                _ => 170,
            };

    /// <summary>Matches the 2:3 poster aspect ratio in ultra-compact viewports so short mats do not show dark pillarbox bars.</summary>
    public double PosterWidth => CompactViewportLevel >= 2
        ? Math.Round(PosterHeight * 0.70)
        : double.NaN;

    /// <summary>
    /// Total vertical card chrome outside the poster art box: SelectionFrame (2.5*2 + 1*2 = 7)
    /// + outer card border/padding (1.5*2 + 6*2 = 15) + caption margin/height (6 + 50 = 56).
    /// </summary>
    public const double CardVerticalChrome = 78;

    public double TileHeight => PosterHeight + CardVerticalChrome;

    private double _dpiScale = 1.0;

    /// <summary>Current monitor vertical DPI scale reported by the view (defaults to 1.0 at 96 DPI).</summary>
    public double DpiScale => _dpiScale;

    /// <summary>Updates the monitor DPI scale and refreshes thumbnails when the physical resolution bucket changes.</summary>
    public void SetDpiScale(double dpiScale)
    {
        if (!double.IsFinite(dpiScale) || dpiScale <= 0)
        {
            return;
        }

        var previousBucket = DesiredThumbnailHeight;
        _dpiScale = dpiScale;
        if (DesiredThumbnailHeight != previousBucket)
        {
            foreach (var entry in Entries)
            {
                entry.RefreshThumbnailResolution();
            }
        }
    }

    /// <summary>Target physical thumbnail height bucket derived from the rendered poster height and monitor DPI.</summary>
    public int DesiredThumbnailHeight => ThumbnailLoader.BucketHeight(
        (int)Math.Ceiling((ViewMode == CollectionViewMode.List ? 60.0 : PosterHeight) * _dpiScale));

    public string FilterSummary => $"{VisibleCount} shown   ·   {VisibleIncludedCount} for board" +
        (IsSorted ? $"   ·   {SortLabel}" : "");

    internal ProjectServices Services => _project.Services;

    private CollectionState? _renderedCollection;

    internal void OnProjectChanged(ProjectState state)
    {
        if (state.Collections.TryGetValue(Id, out var current) && ReferenceEquals(current, _renderedCollection))
        {
            // Save progress and unrelated edits do not change the immutable rows or their observations.
            UpdateReferencingBoards(state);
            NotifyMutationCommands();
            return;
        }
        Refresh(state);
    }

    /// <summary>Applies the current project revision to the view, keeping entry view models (and loaded thumbnails) stable.</summary>
    public void Refresh(ProjectState state)
    {
        if (!state.Collections.TryGetValue(Id, out var collection))
        {
            return;
        }

        _updating = true;
        try
        {
            Name = collection.Name;
            ContextLabel = ProjectViewModel.Describe(collection.Context);
            var included = collection.Entries.Count(e => e.Included);
            var missing = collection.Entries.Count(e => e.SourceMissing);
            TotalCount = collection.Entries.Length;
            IncludedCount = included;
            ExcludedCount = TotalCount - included;
            Summary = $"{included} of {collection.Entries.Length} included" + (missing > 0 ? $" · {missing} no longer listed by Steam Replay" : string.Empty);

            var existing = Entries.ToDictionary(e => e.Item);
            var noCover = 0;
            var attention = 0;
            for (var i = 0; i < collection.Entries.Length; i++)
            {
                var entry = collection.Entries[i];
                bool added = !existing.Remove(entry.Item, out var view);
                if (view == null)
                {
                    view = new EntryViewModel(this, entry.Item);
                }
                else if (!ReferenceEquals(Entries[i], view))
                {
                    // Only a move needs a search. Checking each unchanged row with IndexOf was quadratic.
                    Entries.Move(Entries.IndexOf(view), i);
                }

                var observed = state.Observation(entry.AcceptedOccurrence);
                var asset = entry.Cover is { } cover && state.Assets.TryGetValue(cover.Asset, out var record) ? record : null;
                var broken = asset is not null && _brokenAssets.Contains(asset.Hash);
                var facts = observed;
                view.Update(i + 1, entry, state.ResolveTitle(collection, entry), observed.Titles, asset, _coverStatuses.GetValueOrDefault(entry.Item), broken, facts);
                if (added) Entries.Insert(i, view);
                if (!view.HasCover)
                {
                    noCover++;
                }

                if (view.NeedsAttention)
                {
                    attention++;
                }
            }

            foreach (var removed in existing.Values)
            {
                Entries.Remove(removed);
            }

            _renderedCollection = collection;
            NoCoverCount = noCover;
            NeedsAttentionCount = attention;
            if (HasViewChanges)
            {
                RefreshRows();
            }

            UpdateVisibleCount();
            UpdateReferencingBoards(state);
            NotifyMutationCommands();

            if (_showingDamageSummary)
            {
                var damaged = collection.Entries.Count(e => e.Cover is { } c && _brokenAssets.Contains(c.Asset));
                CoverStatus = damaged == 0 ? string.Empty
                    : $"{damaged} {(damaged == 1 ? "entry has a" : "entries have")} missing or damaged cover file{(damaged == 1 ? string.Empty : "s")}. Choose a replacement or mark the cover missing before looking it up again.";
            }

            var toCheck = collection.Entries.Where(e => e.Cover is { } c && !_checkedAssets.Contains(c.Asset)).Select(e => state.Assets[e.Cover!.Asset]).Distinct().ToList();
            if (toCheck.Count > 0 && !_scanning)
            {
                _ = CheckCoverFilesAsync(toCheck);
            }

            if (SelectedEntry is { } selected && collection.IndexOf(selected.Item) >= 0)
            {
                var saved = collection.Entry(selected.Item).TitleOverride;
                if (saved != _loadedOverride)
                {
                    // Only a saved change replaces the text box, so progress and save notifications never discard typing.
                    _loadedOverride = saved;
                    TitleOverrideText = saved ?? string.Empty;
                }

                if (collection.Entry(selected.Item).Cover != _inspectedCover)
                {
                    _ = InspectSelectedCoverAsync();
                }
            }
        }
        finally
        {
            _updating = false;
        }
    }

    internal bool SetIncluded(GameId item, bool included) =>
        Edit(included ? "Include entry" : "Exclude entry", c => CollectionOperations.SetIncluded(c, [item], included));

    /// <summary>Updates cover-count chips and active cover-status filters when an entry's async thumbnail load fails or recovers.</summary>
    internal void NotifyEntryThumbnailStateChanged()
    {
        NoCoverCount = Entries.Count(e => !e.HasCover);
        NeedsAttentionCount = Entries.Count(e => e.NeedsAttention);
        if (FilterMode is CollectionFilterMode.NoCover or CollectionFilterMode.NeedsAttention)
        {
            RefreshRows();
        }

        UpdateVisibleCount();
    }

    /// <summary>Toggles inclusion for one or more selected entries as a single undoable command.</summary>
    public bool ToggleEntries(IReadOnlyList<EntryViewModel> entries)
    {
        if (entries.Count == 0)
        {
            return false;
        }

        if (entries.Count == 1)
        {
            return SetIncluded(entries[0].Item, !entries[0].Included);
        }

        var includeAll = entries.Any(e => !e.Included);
        var items = entries.Select(e => e.Item).ToList();
        return Edit(includeAll ? $"Include {items.Count} entries" : $"Exclude {items.Count} entries",
            c => CollectionOperations.SetIncluded(c, items, includeAll));
    }

    /// <summary>Moves an entry to an explicit collection index when no visual filter is active.</summary>
    public bool MoveEntryTo(EntryViewModel entry, int targetIndex)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (!CanReorder)
        {
            _project.Status = "Clear sorting and filters before moving games.";
            return false;
        }

        var from = Entries.IndexOf(entry);
        if (from < 0)
        {
            return false;
        }

        var destination = from < targetIndex ? targetIndex - 1 : targetIndex;
        destination = Math.Clamp(destination, 0, Entries.Count - 1);
        if (destination == from)
        {
            return false;
        }

        return Edit("Move entry", c => CollectionOperations.Move(c, entry.Item, destination));
    }

    [RelayCommand]
    private void SetFilterMode(CollectionFilterMode mode) => FilterMode = mode;

    [RelayCommand]
    private void ClearSearch() => SearchText = string.Empty;

    [RelayCommand]
    private void ClearFilters()
    {
        SearchText = string.Empty;
        FilterMode = CollectionFilterMode.All;
        ClearDetailFilters();
    }

    [RelayCommand]
    private void ClearDetailFilters()
    {
        if (!HasDetailFilters)
        {
            return;
        }

        _playedYear = _progressFilter = _kindFilter = _controllerFilter = _deckFilter = _vrFilter = _inclusionFilter = FilterOption.AnyValue;
        ReplayingOnly = PerfectOnly = false;
        TitleFilter = AppIdFilter = SessionsFilter = PlaytimeFilter = "";
        OnDetailFiltersChanged();
    }

    [RelayCommand]
    private void ToggleDetailFilters() => ShowDetailFilters = !ShowDetailFilters;

    [RelayCommand]
    private void SetViewMode(CollectionViewMode mode) => ViewMode = mode;

    [RelayCommand]
    private void SetDensity(CardDensity next)
    {
        if (IsCompactViewport && next == EffectiveDensity)
        {
            return;
        }

        Density = next;
    }

    partial void OnCompactViewportLevelChanged(int value)
    {
        foreach (var entry in Entries)
        {
            entry.RefreshThumbnailResolution();
        }
    }

    partial void OnViewModeChanged(CollectionViewMode value)
    {
        if (!_initialized)
        {
            return;
        }

        _project.App.Preferences.Update(s => s with { CollectionViewMode = value });
        foreach (var entry in Entries)
        {
            entry.RefreshThumbnailResolution();
        }
    }

    partial void OnDensityChanged(CardDensity value)
    {
        if (!_initialized)
        {
            return;
        }

        _project.App.Preferences.Update(s => s with { CollectionDensity = value });
        foreach (var entry in Entries)
        {
            entry.RefreshThumbnailResolution();
        }
    }

    [RelayCommand]
    private void ToggleInspector()
    {
        InspectorOpen = !InspectorOpen;
        _project.App.Preferences.Update(s => s with { CollectionInspectorOpen = InspectorOpen });
    }

    [RelayCommand]
    private void CloseInspector()
    {
        if (InspectorOpen)
        {
            InspectorOpen = false;
            _project.App.Preferences.Update(s => s with { CollectionInspectorOpen = false });
        }
    }

    [RelayCommand(CanExecute = nameof(CanEdit))]
    private void BeginInlineRename()
    {
        RenameText = Name;
        IsRenamingInline = true;
    }

    [RelayCommand]
    private void CommitInlineRename()
    {
        IsRenamingInline = false;
        Rename();
    }

    [RelayCommand]
    private void CancelInlineRename()
    {
        RenameText = Name;
        IsRenamingInline = false;
    }

    /// <summary>Preview the exact scope of the new board before pinning games.</summary>
    [RelayCommand(CanExecute = nameof(CanEdit))]
    private async Task PromptCreateBoardAsync()
    {
        var suggestion = string.IsNullOrWhiteSpace(NewBoardName) ? $"{Name} ranking" : NewBoardName;
        var source = _project.Session.Current.Collection(Id);
        var visibleOrder = VisibleGameOrder();
        int count = VisibleIncludedCount;
        int hidden = IncludedCount - count;
        var countLabel = count == 1 ? "1 game" : $"{count} games";
        var note = count == 0 ? "No included games are visible. The board starts empty unless you add games."
            : $"Unranked starts with {countLabel} in the order shown ({(IsSorted ? SortLabel : "manual order")}).";
        var option = hidden > 0 ? new PromptOption(hidden == 1
            ? "Add the other included game at the end"
            : $"Add the other {hidden} included games at the end in manual order") : null;
        var chosen = _project.App.Dialogs?.PromptText(
            "Create board",
            $"Create a new ranking board from '{Name}'.",
            "Board _name",
            suggestion,
            "Create board",
            note, option);
        if (string.IsNullOrWhiteSpace(chosen))
        {
            return;
        }

        NewBoardName = chosen;
        await CreateBoardFromViewAsync(source, visibleOrder, option?.Checked == true);
    }

    [RelayCommand]
    private void DismissCoverStatus()
    {
        _showingDamageSummary = false;
        CoverStatus = string.Empty;
    }

    [RelayCommand]
    private void DismissRefreshStatus() => RefreshStatus = string.Empty;

    [RelayCommand(CanExecute = nameof(CanEdit))]
    private void IncludeAll() => Edit("Include all", c => CollectionOperations.SetAllIncluded(c, true));

    [RelayCommand(CanExecute = nameof(CanEdit))]
    private void ExcludeAll() => Edit("Exclude all", c => CollectionOperations.SetAllIncluded(c, false));

    [RelayCommand(CanExecute = nameof(CanEdit))]
    private void IncludeVisible()
    {
        var items = View.Cast<EntryViewModel>().Select(e => e.Item).ToList();
        if (items.Count > 0)
        {
            Edit("Include shown entries", c => CollectionOperations.SetIncluded(c, items, true));
        }
    }

    [RelayCommand(CanExecute = nameof(CanEdit))]
    private void ExcludeVisible()
    {
        var items = View.Cast<EntryViewModel>().Select(e => e.Item).ToList();
        if (items.Count > 0)
        {
            Edit("Exclude shown entries", c => CollectionOperations.SetIncluded(c, items, false));
        }
    }

    private bool CanEdit() => !_project.EditsSuspended;

    [RelayCommand(CanExecute = nameof(CanEdit))]
    private void GamesOnly()
    {
        var state = _project.Session.Current;
        var skip = state.Collection(Id).Entries.Where(e => state.Observation(e.AcceptedOccurrence).Kind is { } kind && kind != GameKind.Game)
            .Select(e => e.Item).ToList();
        if (skip.Count != 0) Edit("Games only", c => CollectionOperations.SetIncluded(c, skip, false));
    }

    [ObservableProperty] private bool _showLookup;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(NeedsKey))] private int _provider;
    public bool NeedsKey => Provider == 2;
    public IReadOnlyList<string> Providers { get; } = ["Steam Store (experimental)", "Wikidata · names only", "SteamGridDB · own key"];
    [RelayCommand]
    private void ToggleLookup() => ShowLookup = !ShowLookup;

    [RelayCommand(IncludeCancelCommand = true, CanExecute = nameof(CanEdit))]
    private async Task FetchDetailsAsync(System.Windows.Controls.PasswordBox? keyBox, CancellationToken cancellationToken)
    {
        var secret = Provider == 2 ? keyBox?.Password : null;
        keyBox?.Clear();
        ShowLookup = false;
        var provider = Provider switch { 1 => DetailsProvider.Wikidata, 2 => DetailsProvider.SteamGridDb, _ => DetailsProvider.Steam };
        var state = _project.Session.Current;
        if (!state.Collections.TryGetValue(Id, out var collection)) return;
        if (_project.IsFetchingDetails) { DetailsStatus = "Another lookup is running. Stop it or wait for it to finish."; return; }
        var requests = collection.Entries.Where(e => e.Item.SteamId.HasValue).Select(e =>
            new DetailRequest(e.Item.SteamId!.Value, e.TitleOverride == null && e.LookupTitle == null &&
                state.Observation(e.AcceptedOccurrence).EmbeddedTitle == null, provider != DetailsProvider.Wikidata && e.Cover == null))
            .Where(r => r.NeedTitle || r.NeedCover).ToList();
        if (requests.Count == 0) { DetailsStatus = "Nothing missing for this provider."; return; }
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(_project.Lifetime, cancellationToken);
        _project.IsFetchingDetails = IsFetchingDetails = true;
        DetailsProgressTotal = requests.Count;
        DetailsProgressCompleted = 0;
        DetailsStatus = $"Looking up {requests.Count} games…";
        try
        {
            var progress = new Progress<LookupProgress>(p => { if (IsFetchingDetails) DetailsProgressCompleted = p.Completed; });
            var report = await _project.App.Details.FindAsync(requests, provider, secret, progress, linked.Token);
            var results = new Dictionary<GameId, (string? Title, AssetRecord? Art, long? Grid)>();
            foreach (var detail in report.Results)
            {
                linked.Token.ThrowIfCancellationRequested();
                var art = detail.Cover == null ? null : await SavePixelsAsync(detail.Cover, linked.Token);
                results[new GameId(detail.AppId)] = (detail.Title, art, detail.Cover?.SteamGridId);
            }
            linked.Token.ThrowIfCancellationRequested();
            if (!_project.Session.Current.Collections.TryGetValue(Id, out var latest) || latest.AppliedSnapshot != collection.AppliedSnapshot)
            {
                DetailsStatus = "Collection changed. Run lookup again.";
                return;
            }

            var requested = collection.Entries.ToDictionary(e => e.Item);
            var result = _project.Execute("Find names and covers", current =>
            {
                var source = current.Collection(Id);
                var entries = source.Entries.ToBuilder();
                for (int i = 0; i < entries.Count; i++)
                {
                    var e = entries[i];
                    if (!results.TryGetValue(e.Item, out var found) || e != requested.GetValueOrDefault(e.Item)) continue;
                    if (found.Art != null && e.Cover == null)
                    {
                        current = current.WithAsset(found.Art);
                        e = e with { Cover = new CoverProvenance(e.AcceptedOccurrence, found.Art.Hash, found.Grid, provider == DetailsProvider.Steam) };
                    }
                    if (e.TitleOverride == null && e.LookupTitle == null && found.Title != null && current.Observation(e.AcceptedOccurrence).EmbeddedTitle == null)
                        e = e with { LookupTitle = found.Title };
                    entries[i] = e;
                }
                return current.WithCollection(source.WithEntries(entries.ToImmutable()));
            });
            DetailsStatus = result is SessionResult.Rejected or SessionResult.Suspended ? "Changes suspended. Check save status."
                : report.Issue == LookupIssue.Missing ? $"Missing details for {report.Unresolved} of {requests.Count}. Try another source or edit by hand."
                : report.Issue == LookupIssue.None ? $"Lookup finished for {requests.Count} games. Existing edits kept."
                : report.Issue == LookupIssue.InvalidKey ? "Check your SteamGridDB API key and try again."
                : $"Lookup incomplete ({report.Issue}). {report.Unresolved} unresolved. Review the results before retrying.";
        }
        catch (OperationCanceledException) { DetailsStatus = "Lookup stopped. No changes applied."; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or InvalidDataException or ArgumentException)
        { DetailsStatus = "Could not apply lookup results. Check storage and retry."; }
        finally { _project.IsFetchingDetails = IsFetchingDetails = false; }
    }

    private async Task<AssetRecord> SavePixelsAsync(Cover cover, CancellationToken token)
    {
        var bytes = await Task.Run(() =>
        {
            var image = BitmapSource.Create(Cover.Width, Cover.Height, 96, 96, PixelFormats.Rgb24, null, cover.Pixels.ToArray(), Cover.Width * 3);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(image));
            using var stream = new MemoryStream();
            png.Save(stream);
            return stream.ToArray();
        }, token);
        if (ImageValidator.Validate(bytes, ImageLimits.Default) is not ImageValidation.Accepted ok)
            throw new InvalidDataException();
        return await Services.Assets.InstallAsync(bytes, ok.Asset, token);
    }

    [RelayCommand]
    private void DismissDetailsStatus() => DetailsStatus = string.Empty;

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void ToggleSelected()
    {
        if (SelectedEntry is { } entry)
        {
            SetIncluded(entry.Item, !entry.Included);
        }
    }

    [RelayCommand(CanExecute = nameof(CanMoveSelected))]
    private void MoveUp() => MoveSelected(index => index - 1);

    [RelayCommand(CanExecute = nameof(CanMoveSelected))]
    private void MoveDown() => MoveSelected(index => index + 1);

    [RelayCommand(CanExecute = nameof(CanMoveSelected))]
    private void MoveToTop() => MoveSelected(_ => 0);

    [RelayCommand(CanExecute = nameof(CanMoveSelected))]
    private void MoveToBottom() => MoveSelected(_ => Entries.Count - 1);

    private bool HasSelection() => SelectedEntry is not null && !_project.EditsSuspended;

    private bool CanMoveSelected() => SelectedEntry is not null && CanReorder;

    [RelayCommand(CanExecute = nameof(CanEdit))]
    private void Rename()
    {
        if (!string.IsNullOrWhiteSpace(RenameText) && RenameText.Trim() != Name)
        {
            Edit("Rename collection", c => CollectionOperations.Rename(c, RenameText));
        }
    }

    [RelayCommand(CanExecute = nameof(CanSetTitleOverride))]
    private void SetTitleOverride()
    {
        if (SelectedEntry is { } entry)
        {
            Edit("Set custom title", c => CollectionOperations.SetTitleOverride(c, entry.Item, TitleOverrideText));
        }
    }

    private bool CanSetTitleOverride() => SelectedEntry is not null && CollectionSnapshot.IsValidTitle(TitleOverrideText) && !_project.EditsSuspended;

    [RelayCommand(CanExecute = nameof(CanClearTitleOverride))]
    private void ClearTitleOverride()
    {
        if (SelectedEntry is { } entry)
        {
            Edit("Clear custom title", c => CollectionOperations.SetTitleOverride(c, entry.Item, null));
        }
    }

    private bool CanClearTitleOverride() => SelectedEntry is { HasCustomTitle: true } && !_project.EditsSuspended;

    [RelayCommand(CanExecute = nameof(CanEdit))]
    private void CheckForUpdates() { if (IsReplay) _project.UpdateCollection(Id); }


    [RelayCommand(CanExecute = nameof(CanMarkCoverMissing))]
    private async Task MarkCoverMissingAsync()
    {
        if (SelectedEntry is not { } entry)
        {
            return;
        }

        var title = entry.Title;
        if (_project.App.Dialogs?.Confirm("Mark cover missing",
                $"Clear the damaged cover of '{title}'? The entry keeps its title, position, and inclusion, and displays no cover until you choose another. Undo restores the current reference.") != true)
        {
            return;
        }

        var result = await CoverRecovery.MarkMissingAsync(_project.Session, Services.Assets, Id, entry.Item, _project.Lifetime);
        FinishRecovery(entry.Item, result, $"The cover of '{title}' is marked missing.");
    }

    private bool CanMarkCoverMissing() => SelectedCoverBroken && !_project.EditsSuspended;

    [RelayCommand(CanExecute = nameof(CanUseNewCover))]
    private async Task UseNewCoverAsync()
    {
        if (SelectedEntry is not { } entry || _offer is not { } offer)
        {
            return;
        }

        var result = await CoverRecovery.ReplaceAsync(_project.Session, Services.Assets, Id, entry.Item, offer, _project.Lifetime);
        FinishRecovery(entry.Item, result, $"'{entry.Title}' now uses the new cover from Steam Replay.");
    }

    private bool CanUseNewCover() => SelectedCoverBroken && OfferThumbnail is not null && !_project.EditsSuspended;

    /// <summary>Snapshot the visible order before checking covers, including rows outside the viewport.</summary>
    [RelayCommand(CanExecute = nameof(CanCreateBoard))]
    private Task CreateBoardAsync() => CreateBoardFromViewAsync(
        _project.Session.Current.Collection(Id), VisibleGameOrder(), false);

    private async Task CreateBoardFromViewAsync(CollectionState collection, GameId[] visibleOrder, bool appendHidden)
    {
        var state = _project.Session.Current;
        if (!state.Collections.TryGetValue(Id, out var current) || !ReferenceEquals(current, collection))
        {
            _project.Status = "The collection changed. Check the visible games and create the board again.";
            return;
        }

        var visible = visibleOrder.ToHashSet();
        GameId[] order = appendHidden
            ? [.. visibleOrder, .. collection.IncludedEntries.Where(e => !visible.Contains(e.Item)).Select(e => e.Item)]
            : visibleOrder;
        var name = NewBoardName.Trim();
        IReadOnlySet<AssetHash> intact;
        try
        {
            intact = await AssetChecks.IntactAsync(Services.Assets, collection.IncludedEntries
                .Where(e => (appendHidden || visible.Contains(e.Item)) && e.Cover is not null)
                .Select(e => state.Assets[e.Cover!.Asset]), _project.Lifetime);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (_project.Lifetime.IsCancellationRequested)
        {
            return;
        }

        var id = BoardId.New();
        var result = _project.Execute($"Create board '{name}'", s =>
        {
            if (!ReferenceEquals(s.Collection(Id), collection) || !visibleOrder.SequenceEqual(VisibleGameOrder()))
                throw new InvalidOperationException("The collection or view changed. Check the visible games and create the board again.");
            return s.WithBoard(BoardOperations.Create(id, name, collection, e => s.ResolveTitle(collection, e), intact.Contains,
                BoardOperations.DefaultTiers(), order));
        });
        if (result is SessionResult.Accepted)
        {
            NewBoardName = string.Empty;
            _project.ShowBoard(id);
        }
    }

    private bool CanCreateBoard() => !string.IsNullOrWhiteSpace(NewBoardName) && !_project.EditsSuspended;

    /// <summary>
    /// Exports the included games' covers from the saved revision, in effective order (search never applies), into
    /// a new folder created inside the chosen location.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanEdit))]
    private async Task ExportCoversAsync()
    {
        var count = _project.Session.Current.Collections.TryGetValue(Id, out var shown) ? shown.IncludedEntries.Count() : 0;
        if (_project.App.Dialogs?.ChooseFolder($"Choose where to create the cover folder for '{Name}' ({count} included games in collection order)") is not { } parent)
        {
            return;
        }

        if (await _project.SavedRevisionAsync() is not { } saved || !saved.Collections.TryGetValue(Id, out var collection))
        {
            return;
        }

        var uncovered = collection.IncludedEntries.Count(e => e.Cover is null);
        var covered = collection.IncludedEntries.Count() - uncovered;
        if (uncovered > 0 && covered > 0 && _project.App.Dialogs?.Confirm("Export the covers you have?",
            $"{uncovered} of {uncovered + covered} included games {(uncovered == 1 ? "has" : "have")} no cover. Export the other {covered}? The manifest will list what was left out.") != true)
        {
            _project.Status = "Covers not exported.";
            return;
        }

        var baseName = (ProjectFolderName.From(collection.Name) ?? "Covers") + " covers";
        var destination = Path.Combine(parent, baseName);
        for (var n = 2; Directory.Exists(destination) || File.Exists(destination); n++)
        {
            destination = Path.Combine(parent, $"{baseName} ({n})");
        }

        try
        {
            var manifest = await SelectedCoverExporter.ExportAsync(collection, e => saved.ResolveTitle(collection, e).Text, saved.Assets, Services.Assets, destination,
                skipMissing: uncovered > 0, _project.Lifetime);
            _project.Status = $"Exported {manifest.Entries.Length} covers to {destination}." +
                (manifest.Skipped.IsEmpty ? "" : $" {manifest.Skipped.Length} without a cover left out.");
        }
        catch (ExportException ex)
        {
            _project.App.Dialogs?.Inform("Covers not exported", ex.Message, ex.Affected.IsEmpty ? null : ex.Affected);
            _project.Status = "Covers not exported: " + ex.Message;
        }
        catch (OperationCanceledException)
        {
        }
    }

    [RelayCommand(CanExecute = nameof(CanEdit))]
    private void Delete()
    {
        var state = _project.Session.Current;
        if (!state.Collections.TryGetValue(Id, out var collection))
        {
            return;
        }

        var boards = state.Boards.Values.Where(b => b.Collection == Id).Select(b => b.Name).Order(StringComparer.CurrentCulture).ToList();
        if (boards.Count > 0)
        {
            _project.Status = $"'{collection.Name}' cannot be deleted while these boards use it: {string.Join(", ", boards)}. Delete those boards first.";
            return;
        }

        if (_project.App.Dialogs?.Confirm("Delete collection",
                $"Delete the collection '{collection.Name}' ({collection.Entries.Length} games)? Downloaded covers stay in the project. You can undo this until the project is closed.") != true)
        {
            return;
        }

        if (_project.Execute($"Delete collection '{collection.Name}'", s => s.WithoutCollection(Id)) is SessionResult.Accepted)
        {
            _project.Status = $"Deleted '{collection.Name}'. Use Undo to restore it.";
        }
    }

    partial void OnSearchTextChanged(string value)
    {
        RefreshRows();
        UpdateVisibleCount();
        FilterOrSearchChanged?.Invoke(this, EventArgs.Empty);
    }

    partial void OnFilterModeChanged(CollectionFilterMode value)
    {
        RefreshRows();
        UpdateVisibleCount();
        FilterOrSearchChanged?.Invoke(this, EventArgs.Empty);
    }

    partial void OnSelectedEntryChanged(EntryViewModel? value)
    {
        if (GalleryOpen) CloseGallery();
        if (value != null) _hiddenSelection = null;
        var state = _project.Session.Current;
        _loadedOverride = value is not null && state.Collections.TryGetValue(Id, out var c) && c.IndexOf(value.Item) >= 0
            ? c.Entry(value.Item).TitleOverride
            : null;
        TitleOverrideText = _loadedOverride ?? string.Empty;
        UpdateReferencingBoards(state);
        _ = InspectSelectedCoverAsync();
    }

    private void UpdateReferencingBoards(ProjectState state)
    {
        if (SelectedEntry is not { } entry)
        {
            SelectedReferencingBoards = "None";
            return;
        }

        var names = state.Boards.Values
            .Where(b => b.Contains(entry.Item))
            .Select(b => b.Name)
            .Order(StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        SelectedReferencingBoards = names.Count == 0 ? "Not on any board yet" : string.Join(", ", names);
    }

    private void UpdateVisibleCount()
    {
        VisibleCount = ((ListCollectionView)View).Count;
        VisibleIncludedCount = IsFiltered ? View.Cast<EntryViewModel>().Count(row => row.Included) : IncludedCount;
    }

    private void NotifyMutationCommands()
    {
        BeginInlineRenameCommand.NotifyCanExecuteChanged();
        PromptCreateBoardCommand.NotifyCanExecuteChanged();
        IncludeAllCommand.NotifyCanExecuteChanged();
        ExcludeAllCommand.NotifyCanExecuteChanged();
        IncludeVisibleCommand.NotifyCanExecuteChanged();
        RenameCommand.NotifyCanExecuteChanged();
        ChooseCoverCommand.NotifyCanExecuteChanged();
        GamesOnlyCommand.NotifyCanExecuteChanged();
        FetchDetailsCommand.NotifyCanExecuteChanged();
        ExcludeVisibleCommand.NotifyCanExecuteChanged();
        CheckForUpdatesCommand.NotifyCanExecuteChanged();
        ExportCoversCommand.NotifyCanExecuteChanged();
        DeleteCommand.NotifyCanExecuteChanged();
        MarkCoverMissingCommand.NotifyCanExecuteChanged();
        ToggleSelectedCommand.NotifyCanExecuteChanged();
        MoveUpCommand.NotifyCanExecuteChanged();
        MoveDownCommand.NotifyCanExecuteChanged();
        MoveToTopCommand.NotifyCanExecuteChanged();
        MoveToBottomCommand.NotifyCanExecuteChanged();
        SetTitleOverrideCommand.NotifyCanExecuteChanged();
        ClearTitleOverrideCommand.NotifyCanExecuteChanged();
        CreateBoardCommand.NotifyCanExecuteChanged();
        UseNewCoverCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(CanReorder));
    }

    /// <summary>
    /// Checks the selected entry's cover file and offers the recovery actions that apply. Superseded checks are
    /// ignored. The task handles its own failures, leaving the actions disabled.
    /// </summary>
    private async Task InspectSelectedCoverAsync()
    {
        var version = ++_inspection;
        var entry = SelectedEntry;
        var state = _project.Session.Current;
        _inspectedCover = entry is not null && state.Collections.TryGetValue(Id, out var collection) && collection.IndexOf(entry.Item) >= 0
            ? collection.Entry(entry.Item).Cover
            : null;
        if (entry is null)
        {
            ShowCoverCondition(null, null, string.Empty);
            return;
        }

        try
        {
            var condition = await CoverRecovery.InspectAsync(state, Id, entry.Item, Services.Assets, _project.Lifetime);
            if (version != _inspection)
            {
                return;
            }

            var status = _coverStatuses.GetValueOrDefault(entry.Item);
            var offer = condition == CoverCondition.Broken && status?.Replacement is { } r && r.Provenance.Occurrence == _inspectedCover?.Occurrence ? r : null;
            var thumbnail = offer is null ? null : await Services.Thumbnails.LoadAsync(offer.Asset, ThumbnailLoader.MediumPixelHeight, _project.Lifetime);
            if (version != _inspection)
            {
                return;
            }

            if (condition == CoverCondition.Broken && _inspectedCover is { } brokenCover)
            {
                if (_brokenAssets.Add(brokenCover.Asset))
                {
                    _showingDamageSummary = true;
                    Refresh(_project.Session.Current);
                }
            }
            else if (condition == CoverCondition.Valid && _inspectedCover is { } validCover)
            {
                var removedBroken = _brokenAssets.Remove(validCover.Asset);
                var clearedUnavailable = false;
                if (state.Collections.TryGetValue(Id, out var currentCol))
                {
                    foreach (var candidate in Entries.Where(e => e.CoverUnavailable))
                    {
                        if (currentCol.IndexOf(candidate.Item) >= 0 && currentCol.Entry(candidate.Item).Cover?.Asset == validCover.Asset)
                        {
                            candidate.ResetThumbnailFailure();
                            clearedUnavailable = true;
                        }
                    }
                }

                // The selected entry, when unavailable, is one of the candidates above. Resetting it again would start a
                // second load of the same thumbnail, which races the first on the cache file and can mark it unavailable.
                if (removedBroken || clearedUnavailable)
                {
                    Refresh(_project.Session.Current);
                }
            }

            ShowCoverCondition(condition, thumbnail is null ? null : offer, condition switch
            {
                CoverCondition.Valid => "Cover: saved and intact.",
                CoverCondition.None when status?.Status == EntryCoverStatus.Missing => "Cover: no usable cover was found.",
                CoverCondition.None => "Cover: none. Choose a file or find covers.",
                _ when thumbnail is not null => "Cover: the saved file is missing or damaged, and a different cover is available. Use it, or mark the cover missing.",
                _ => "Cover: the saved file is missing or damaged. Choose a cover or mark the missing file.",
            }, thumbnail);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException or NotSupportedException or InvalidOperationException or FormatException or COMException or ArgumentException)
        {
            if (version == _inspection)
            {
                ShowCoverCondition(null, null, "Cover: the file could not be checked (" + ex.Message + ").");
            }
        }
    }

    /// <summary>
    /// Checks selected cover files against their recorded size and hash in the background, so damaged or missing
    /// files are shown as such without a network request. The task handles its own failures; an unreadable file is
    /// left unmarked and is reported when the entry is selected.
    /// </summary>
    private async Task CheckCoverFilesAsync(List<AssetRecord> assets)
    {
        _scanning = true;
        var addedDamage = false;
        try
        {
            foreach (var asset in assets)
            {
                AssetAvailability availability;
                try
                {
                    availability = await Services.Assets.CheckAsync(asset, _project.Lifetime);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    _checkedAssets.Add(asset.Hash);
                    continue;
                }

                _checkedAssets.Add(asset.Hash);
                if (availability == AssetAvailability.Available)
                {
                    _brokenAssets.Remove(asset.Hash);
                }
                else if (_brokenAssets.Add(asset.Hash))
                {
                    addedDamage = true;
                }
            }
        }
        catch (OperationCanceledException)
        {
            return;
        }
        finally
        {
            _scanning = false;
        }

        _showingDamageSummary |= addedDamage;

        // Files that became checkable meanwhile (new covers) are picked up by this refresh.
        Refresh(_project.Session.Current);
    }

    private void ShowCoverCondition(CoverCondition? condition, CoverReplacement? offer, string text, ImageSource? thumbnail = null)
    {
        _offer = offer;
        OfferThumbnail = thumbnail;
        SelectedCoverBroken = condition == CoverCondition.Broken;
        SelectedCoverText = text;
    }

    private void FinishRecovery(GameId item, SessionResult result, string success)
    {
        if (result is SessionResult.Accepted)
        {
            _coverStatuses.Remove(item);
            _project.Status = success;
            Refresh(_project.Session.Current);
        }
        else if (result is SessionResult.Rejected rejected)
        {
            _project.Status = rejected.Reason;
        }
        else if (result is SessionResult.Suspended)
        {
            _project.Status = "Changes are suspended because saving failed. Retry the save or discard unsaved changes.";
        }

        _ = InspectSelectedCoverAsync();
    }

    partial void OnNameChanged(string value)
    {
        if (string.IsNullOrWhiteSpace(RenameText) || _updating)
        {
            RenameText = value;
        }
    }

    private void MoveSelected(Func<int, int> target)
    {
        if (SelectedEntry is not { } entry || !CanReorder)
        {
            return;
        }

        var index = Entries.IndexOf(entry);
        var destination = Math.Clamp(target(index), 0, Entries.Count - 1);
        if (destination != index && Edit("Move entry", c => CollectionOperations.Move(c, entry.Item, destination)))
        {
            EntryMoved?.Invoke(this, entry);
        }
    }

    private bool Edit(string label, Func<CollectionState, CollectionState> edit)
    {
        if (_project.Execute(label, s => s.WithCollection(edit(s.Collection(Id)))) is not SessionResult.Accepted)
        {
            return false;
        }

        Refresh(_project.Session.Current);
        return true;
    }

    private bool Matches(object item)
    {
        if (item is not EntryViewModel entry)
        {
            return true;
        }

        if (HasDetailFilters && (!MatchesColumns(entry) || !MatchesDetailFilters(entry.Facts)))
        {
            return false;
        }

        var chipOk = FilterMode switch
        {
            CollectionFilterMode.Included => entry.Included,
            CollectionFilterMode.Excluded => !entry.Included,
            CollectionFilterMode.NoCover => !entry.HasCover,
            CollectionFilterMode.NeedsAttention => entry.NeedsAttention,
            _ => true,
        };
        if (!chipOk)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(SearchText))
        {
            return true;
        }

        return entry.SearchText.Contains(SearchText.Trim(), StringComparison.CurrentCultureIgnoreCase);
    }

    private bool MatchesDetailFilters(SourceOccurrence item)
    {
        static bool Match(string filter, bool? value) =>
            filter == "*" || filter == (value switch { true => "yes", false => "no", null => "?" });
        return (_kindFilter == "*" || _kindFilter == item.Kind.ToString()) &&
            Match(_controllerFilter, item.Annual?.PlayedController) && Match(_deckFilter, item.Annual?.PlayedDeck) && Match(_vrFilter, item.Annual?.PlayedVr);
    }

    private void SetDetailFilter(ref string field, string? value, [CallerMemberName] string? name = null)
    {
        // A combo box clears its selection while its options are replaced; that is not a user choice.
        if (value is null || field == value)
        {
            return;
        }

        field = value;
        OnPropertyChanged(name);
        OnDetailFiltersChanged();
    }

    private void OnDetailFiltersChanged()
    {
        NotifyDetailFilterValues();
        OnPropertyChanged(nameof(InclusionFilter));
        OnPropertyChanged(nameof(HasViewChanges));
        OnPropertyChanged(nameof(RangeHint));
        OnPropertyChanged(nameof(ShowInlineBulkActions));
        OnPropertyChanged(nameof(ActiveDetailFilterCount));
        OnPropertyChanged(nameof(HasDetailFilters));
        OnPropertyChanged(nameof(DetailFiltersLabel));
        OnPropertyChanged(nameof(IsFiltered));
        OnPropertyChanged(nameof(CanReorder));
        OnPropertyChanged(nameof(FilterSummary));
        MoveUpCommand.NotifyCanExecuteChanged();
        MoveDownCommand.NotifyCanExecuteChanged();
        MoveToTopCommand.NotifyCanExecuteChanged();
        MoveToBottomCommand.NotifyCanExecuteChanged();
        RefreshRows();
        UpdateVisibleCount();
        FilterOrSearchChanged?.Invoke(this, EventArgs.Empty);
    }

    private void NotifyDetailFilterValues()
    {
        OnPropertyChanged(nameof(PlayedYear));
        OnPropertyChanged(nameof(ProgressFilter));
        OnPropertyChanged(nameof(KindFilter));
        OnPropertyChanged(nameof(ControllerFilter));
        OnPropertyChanged(nameof(DeckFilter));
        OnPropertyChanged(nameof(VrFilter));
    }
}
