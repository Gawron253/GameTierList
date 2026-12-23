using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using GameTierList.Application.Session;
using GameTierList.Core;
using GameTierList.Infrastructure;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;

namespace GameTierList.Desktop.ViewModels;

public sealed partial class PreviewEntryItem : ObservableObject
{
    private readonly Action _changed;
    public SourceOccurrence Observation { get; }
    public string Title => Observation.Titles.Displayed;
    public int Ordinal => Observation.Ordinal + 1;
    public string Stats => Observation.Description;
    public string AccessibleName => $"{Title}, Steam AppID {Observation.Item}, {Stats}";
    public bool Pending => Include is null;
    public bool CanChoose { get; init; } = true;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Pending))]
    private bool? _include;

    internal PreviewEntryItem(SourceOccurrence observation, bool? include, Action changed)
    {
        Observation = observation;
        _include = include;
        _changed = changed;
    }

    partial void OnIncludeChanged(bool? value) => _changed();
    [RelayCommand]
    private void Skip() => Include = false;
    [RelayCommand]
    private void Accept() => Include = true;
}

public sealed partial class AcquisitionViewModel(ProjectViewModel project) : ObservableObject
{
    private ReplayPreview? _preview;
    private CollectionId? _update;
    private int _version;
    [ObservableProperty] private string _link = "";
    [ObservableProperty] private string _countText = "";
    [ObservableProperty] private string _yearText = DateTime.Today.Year.ToString(CultureInfo.InvariantCulture);
    [ObservableProperty] private string _progressText = "Only Import games contacts Steam. Names and covers are a separate step.";
    [ObservableProperty] private string? _failure;
    [ObservableProperty] private string _previewSummary = "";
    [ObservableProperty] private bool _hasPreview;
    [ObservableProperty] private bool _needsReview;
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(CreateCommand))] private bool _reviewed;
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(CreateCommand))] private string _collectionName = "";
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(FetchCommand), nameof(SavedCommand), nameof(CreateCommand))]
    private bool _isFetching;

    public ObservableCollection<PreviewEntryItem> PreviewEntries { get; } = [];
    [ObservableProperty] private string _reviewSearch = "";
    private string _reviewKind = "All types";
    public string ReviewKind
    {
        get => _reviewKind;
        set
        {
            // A selector may clear its binding while the review view detaches.
            if (value != null && SetProperty(ref _reviewKind, value)) FilterReview();
        }
    }
    [ObservableProperty] private bool _undecidedOnly;
    [ObservableProperty] private bool _gamesOnly;
    private bool _changingSelection;
    private readonly HashSet<PreviewEntryItem> _hiddenSelections = [];
    [ObservableProperty] private IReadOnlyList<PreviewEntryItem> _reviewRows = [];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasUndecided))] private int _undecidedCount;
    public bool HasUndecided => UndecidedCount > 0;
    public IReadOnlyList<string> ReviewKinds { get; } = ["All types", "Game", "Demo", "Playtest", "Unclassified"];

    partial void OnReviewSearchChanged(string value) => FilterReview();
    partial void OnGamesOnlyChanged(bool value)
    {
        _changingSelection = true;
        try
        {
            if (value)
            {
                ReviewKind = ReviewKinds[0];
                foreach (var row in PreviewEntries.Where(r => r.CanChoose && r.Include == true &&
                    r.Observation.Kind is GameKind.Demo or GameKind.Playtest))
                {
                    _hiddenSelections.Add(row);
                    row.Include = false;
                }
            }
            else
            {
                foreach (var row in _hiddenSelections) row.Include = true;
                _hiddenSelections.Clear();
            }
        }
        finally { _changingSelection = false; }
        FilterReview();
        UpdateSummary();
    }

    partial void OnUndecidedOnlyChanged(bool value)
    {
        if (value)
        {
            ReviewSearch = "";
            ReviewKind = ReviewKinds[0];
        }
        FilterReview();
    }

    private void FilterReview()
    {
        string text = ReviewSearch.Trim();
        ReviewRows = UndecidedOnly ? PreviewEntries.Where(e => e.Pending).ToArray() :
            PreviewEntries.Where(e => (!GamesOnly || e.Observation.Kind is not (GameKind.Demo or GameKind.Playtest)) &&
                (ReviewKind == ReviewKinds[0] || e.Observation.Kind?.ToString() == ReviewKind) &&
                (e.Title.Contains(text, StringComparison.OrdinalIgnoreCase) || e.Observation.Item.ToString().Contains(text, StringComparison.Ordinal))).ToArray();
    }

    [RelayCommand]
    private void ClearReviewFilters()
    {
        ReviewSearch = "";
        ReviewKind = ReviewKinds[0];
        UndecidedOnly = false;
    }

    public bool Updating => _update.HasValue;
    public string CreateLabel => Updating ? "Review update" : "Create collection";
    public string Heading => Updating ? "Update collection from Steam Replay" : "New collection";

    internal void NotifyEditsSuspendedChanged() => CreateCommand.NotifyCanExecuteChanged();

    internal void Begin(CollectionId? id)
    {
        FetchCommand.Cancel();
        SavedCommand.Cancel();
        CloseLibrary();
        Combining = false;
        _update = id;
        Link = CountText = "";
        Clear();
        if (id is { } key) YearText = project.Session.Current.Collection(key).Context.Year?.ToString(CultureInfo.InvariantCulture) ?? "";
        OnPropertyChanged(nameof(Updating));
        OnPropertyChanged(nameof(CreateLabel));
        OnPropertyChanged(nameof(Heading));
        ProgressText = "Only Import games contacts Steam. Names and covers are a separate step.";
    }

    partial void OnLinkChanged(string value)
    {
        Clear();
        Failure = null;
        if (ReplayLink.ImportYear(value.Trim()) is int year) YearText = year.ToString(CultureInfo.InvariantCulture);
    }

    partial void OnYearTextChanged(string value) => Clear();
    partial void OnCountTextChanged(string value) => Clear();

    [RelayCommand]
    private void CreateManual()
    {
        if (project.EditsSuspended || IsFetching || Updating) return;
        string? name = project.App.Dialogs?.PromptText("Manual collection", "Add games by title or Steam AppID.",
            "Collection name", "", "Create collection")?.Trim();
        if (name == null) return;
        var id = CollectionId.New();
        if (project.Execute("Create manual collection", s => s.CreateManual(id, name)) is SessionResult.Accepted)
        {
            Begin(null);
            project.ShowCollection(id);
        }
        else Failure = project.Status;
    }

    private void Clear()
    {
        _version++;
        _preview = null;
        PreviewEntries.Clear();
        _hiddenSelections.Clear();
        GamesOnly = false;
        ClearReviewFilters();
        ReviewRows = [];
        UndecidedCount = 0;
        HasPreview = Reviewed = NeedsReview = false;
        Failure = null;
        CreateCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private void Browser()
    {
        try
        {
            var uri = ReplayLink.ForBrowser(string.IsNullOrWhiteSpace(Link) ? "https://store.steampowered.com/replay/" : Link.Trim());
            if (uri != null) Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
            else Failure = "Check your Replay link or leave it blank to open Steam.";
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Failure = "Could not open your browser.";
        }
    }

    [RelayCommand]
    private void Stop()
    {
        FetchCommand.Cancel();
        SavedCommand.Cancel();
    }

    private bool Available() => !IsFetching;
    [RelayCommand(IncludeCancelCommand = true, CanExecute = nameof(Available))]
    private Task FetchAsync(CancellationToken cancellationToken) => ReadAsync(null, cancellationToken);

    [RelayCommand(IncludeCancelCommand = true, CanExecute = nameof(Available))]
    private async Task SavedAsync(CancellationToken cancellationToken)
    {
        var dialog = new OpenFileDialog { Filter = "Saved HTML|*.html;*.htm", AddToRecent = false };
        if (dialog.ShowDialog() == true) await ReadAsync(dialog.FileName, cancellationToken);
    }

    internal async Task ReadAsync(string? file, CancellationToken token)
    {
        if (IsFetching) return;
        Clear();
        var version = _version;
        int? year = file == null ? ReplayLink.ImportYear(Link.Trim()) :
            int.TryParse(YearText, NumberStyles.None, CultureInfo.InvariantCulture, out int parsed) ? parsed : null;
        if (year is null or < 1900 or > 2200)
        {
            Failure = file == null ? "Paste a valid public Steam Replay link." : "Check the file year.";
            return;
        }
        if (_update is { } update && (!project.Session.Current.Collections.TryGetValue(update, out var current) || current.Context.Year != year))
        {
            Failure = "Use the same year as this collection or start a new collection.";
            return;
        }
        int? count = null;
        if (!string.IsNullOrWhiteSpace(CountText))
        {
            if (!int.TryParse(CountText.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int number))
            {
                Failure = "Enter a nonnegative Games Played count or leave it blank.";
                return;
            }
            count = number;
        }
        IsFetching = true;
        ProgressText = "Reading annual summary…";
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, project.Lifetime);
        try
        {
            ReplayResult result;
            if (file == null) result = await project.App.Importer.ImportAsync(Link.Trim(), year.Value, count, linked.Token);
            else
            {
                await using var stream = File.OpenRead(file);
                result = await SavedReplayPage.ReadAsync(stream, year.Value, count, linked.Token);
            }
            linked.Token.ThrowIfCancellationRequested();
            if (_version != version) return;
            if (result is not ReplayPreview { IsEmpty: false } preview)
            {
                Failure = result is ReplayFailure error ? error.Error switch
                {
                    ReplayError.AccessRequired => "Access denied. Open your Replay in the browser and save HTML only.",
                    ReplayError.RateLimited => "Steam limited access. Try later or open saved HTML.",
                    ReplayError.YearMismatch => "The page year differs from the requested year.",
                    ReplayError.CountConflict => "The displayed and entered totals differ. Check the original page.",
                    ReplayError.ImportTimedOut => "Steam did not answer in time. The first import in a new copy of the app can be slow. Try again or use saved HTML.",
                    ReplayError.NetworkFailure => "Cannot get this Replay from Steam. Check the link and your connection, or use saved HTML.",
                    _ => $"Cannot read this Replay ({error.Error}). Check the link or use saved HTML."
                } : "No annual games found.";
                return;
            }
            // The input is transient. Do not retain a shared address after a successful read.
            Link = "";
            version = _version;
            _preview = preview;
            CollectionState? source = null;
            if (_update is { } target && !project.Session.Current.Collections.TryGetValue(target, out source))
            {
                Clear();
                Failure = "Collection unavailable.";
                return;
            }
            CollectionName = source?.Name ?? $"Steam Replay {preview.Year}";
            NeedsReview = preview.Comparison != CountComparison.Match || preview.IsManualCountOnly;
            var prior = source?.Entries.ToDictionary(e => e.Item.SteamId!.Value, e => e.Included);
            foreach (var e in CollectionSnapshot.FromPreview(preview).Entries)
            {
                bool? included = e.Included;
                if (prior != null)
                    included = prior.TryGetValue(e.Observation.AppId, out bool original) ? original : e.Included.HasValue ? false : null;
                PreviewEntries.Add(new PreviewEntryItem(new SourceOccurrence(e.Observation, e.SourceTitle, false), included, UpdateSummary)
                {
                    CanChoose = prior == null || !prior.ContainsKey(e.Observation.AppId),
                });
            }
            FilterReview();
            HasPreview = true;
            UpdateSummary();
        }
        catch (OperationCanceledException) { if (_version == version) Failure = "Import cancelled."; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Failure = "Unable to read this file.";
        }
        finally
        {
            IsFetching = false;
            if (_version == version) ProgressText = HasPreview ? Updating ? "Existing games stay. Only checked new games will be added." : "Only checked games will be saved, including checked games hidden by search or type." : "Nothing was saved.";
        }
    }

    private void UpdateSummary()
    {
        if (_preview == null || _changingSelection) return;
        UndecidedCount = PreviewEntries.Count(e => e.Pending);
        if (UndecidedOnly)
        {
            if (UndecidedCount == 0) ClearReviewFilters();
            else FilterReview();
        }
        string count = _preview.GamesPlayed?.ToString(CultureInfo.CurrentCulture) ?? "unknown";
        PreviewSummary = $"{_preview.Year}   ·   {_preview.Regular.Length} games   ·   Games Played {count}   ·   " +
            $"{PreviewEntries.Count(e => e.Include == true)} of {PreviewEntries.Count} checked   ·   {UndecidedCount} undecided";
        CreateCommand.NotifyCanExecuteChanged();
    }

    private bool CanCreate() => !IsFetching && _preview != null && !project.EditsSuspended &&
        CollectionSnapshot.IsValidTitle(CollectionName.Trim()) && (!NeedsReview || Reviewed) &&
        PreviewEntries.All(x => !x.Pending) && (Updating || PreviewEntries.Any(x => x.Include == true));

    [RelayCommand(CanExecute = nameof(CanCreate))]
    private void Create()
    {
        if (!CanCreate() || _preview is not { } preview) return;
        var snapshot = new SourceSnapshot(SnapshotId.New(), new(preview.Year),
            [.. PreviewEntries.Select(e => e.Observation with { Included = e.Include == true })],
            preview.GamesPlayed, preview.IsManualCountOnly, Reviewed);
        var id = _update ?? CollectionId.New();
        var state = project.Session.Current;
        SessionResult result;
        if (Updating)
        {
            if (!state.Collections.TryGetValue(id, out var collection)) { Failure = "Collection unavailable."; return; }
            var existing = collection.Entries.Select(e => e.Item).ToHashSet();
            if (!snapshot.Rows.Any(row => row.Included || existing.Contains(row.Item)))
            {
                Failure = "No existing games match this Replay. Select at least one new game or cancel the update.";
                return;
            }
            snapshot = snapshot.KeepSelectedGames(existing);
            var changes = CollectionOperations.PreviewRefresh(collection, snapshot, state.Observation);
            var review = new RefreshReviewViewModel(collection, snapshot, changes, state);
            if (project.App.Dialogs?.ShowRefreshReview(review) != true) return;
            var included = snapshot.Rows.Where(row => row.Included).Select(row => row.Item).Intersect(changes.Added).ToList();
            result = project.Execute("Apply Replay update", s =>
            {
                var refreshed = CollectionOperations.ApplyRefresh(s.Collection(id), snapshot, review.AdoptSourceOrder);
                return s.WithSnapshot(snapshot).WithCollection(CollectionOperations.SetIncluded(refreshed, included, true));
            });
        }
        else
        {
            string name = CollectionName.Trim();
            if (state.Collections.Values.Any(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            {
                Failure = "Choose a unique collection name.";
                return;
            }
            snapshot = snapshot.KeepSelectedGames();
            result = project.Execute("Create collection", s => s.WithSnapshot(snapshot).WithCollection(CollectionOperations.Create(id, name, snapshot)));
        }
        if (result is SessionResult.Accepted)
        {
            Begin(null);
            project.ShowCollection(id);
        }
    }
}
