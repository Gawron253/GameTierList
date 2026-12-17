using System.ComponentModel;
using System.Data.Common;
using System.Globalization;
using System.IO;
using System.Windows;
using GameTierList.Core;
using GameTierList.Infrastructure.Data;
using Microsoft.Win32;

namespace GameTierList.Desktop;

public partial class MainWindow
{
    private const string FileFilter = "GameTierList collections (*.gamerank)|*.gamerank";
    private readonly CollectionStore store;
    private readonly Func<string?> savePath;
    private readonly Func<string?> openPath;
    private readonly Func<bool> confirmDiscard;
    private CollectionSnapshot? durable;
    private CollectionSnapshot? baseline;
    private CollectionEditor? editor;
    private PreviewRow[] rows = [];

    internal sealed class PreviewRow(CollectionEntry entry, int index, bool gamesOnly = false) : INotifyPropertyChanged
    {
        public Guid GameId { get; } = entry.GameId;
        public ReplayGame Source { get; } = entry.Observation;
        public int Position { get; } = index + 1;
        public string ReplayPosition => $"Original Replay position: {Source.SourceOrdinal + 1}";
        public uint AppId => Source.AppId;
        public string Kind => Source.Kind.ToString();
        public string Sessions => Source.TotalSessions?.ToString(CultureInfo.CurrentCulture) ?? "—";
        public string Share => Source.TotalPlaytimePercentageX100 is int share ? $"{share / 100m:F2}%" : "—";
        public Cover? Cover { get; } = entry.Cover;
        public string? CoverCredit { get; } = entry.Cover?.SteamGridId is long id ? string.Create(CultureInfo.InvariantCulture,
            $"SteamGridDB · Grid #{id}\nCredit: https://www.steamgriddb.com/grid/{id}") : null;
        private string title = entry.Title;
        public event PropertyChangedEventHandler? PropertyChanged;
        public string Title
        {
            get => title;
            set
            {
                if (title == value) return;
                title = value;
                PropertyChanged?.Invoke(this, new(nameof(Title)));
            }
        }
        private static string Flag(bool? value) => value switch { true => "Yes", false => "No", _ => "—" };
        public string Stats => $"Sessions   {Sessions}    ·    Playtime   {Share}\nController   {Flag(Source.PlayedController)}\nVR   {Flag(Source.PlayedVr)}    ·    Deck   {Flag(Source.PlayedDeck)}";
        public bool? Included { get; } = entry.Included;
        public bool CanToggle { get; } = !gamesOnly || entry.Observation.Kind == GameKind.Game;
    }

    private bool HasChanges => baseline != null &&
        (CountReview.IsChecked != baseline.CountReviewed || editor!.HasChanges);

    private void BeginReview(CollectionSnapshot source)
    {
        baseline = source;
        editor = activeId is Guid id ? editors[id] : new CollectionEditor(source);
        DetailTools.Visibility = Visibility.Visible;
        ModeLabel.Text = "Review";
        ChoiceColumn.Visibility = TitleColumn.Visibility = Visibility.Visible;
        TitleColumn.CellTemplate = (DataTemplate)Resources["EditableTitle"];
        EditCopy.Visibility = Visibility.Collapsed;
        ReviewOptions.Visibility = SaveCollection.Visibility = Visibility.Visible;
        CountReview.Visibility = source.RequiresCountReview ? Visibility.Visible : Visibility.Collapsed;
        CountReview.IsChecked = source.CountReviewed;
        SetReviewEnabled(true);
        StartList(editor.Entries, showExtras: durable != null);
    }

    private void CountReviewChanged(object sender, RoutedEventArgs e) => UpdateSaveState();

    private void UpdateSaveState()
    {
        if (baseline == null || !Games.IsEnabled)
            return;
        int selected = rows.Count(row => row.Included == true);
        int hidden = selected - Games.Items.Cast<PreviewRow>().Count(row => row.Included == true);
        issue = rows.FirstOrDefault(row => row.Included == null) ??
            rows.FirstOrDefault(row => !CollectionSnapshot.IsValidTitle(row.Title));
        FindIssue.Visibility = issue == null ? Visibility.Collapsed : Visibility.Visible;
        string? problem = issue is { Included: null } ? $"{rows.Count(r => r.Included == null)} pending. " +
                (editor!.GamesOnly ? "Skip each unknown or turn off Games only to include it." : "Check to include or press Skip for each unknown.")
            : issue != null && CollectionSnapshot.HasIncompleteCharacter(issue.Title)
                ? $"Retype the incomplete character in the title for row #{issue.Position}."
            : issue != null ? $"Check the title for {issue.Kind.ToLowerInvariant()} #{issue.Position}. Enter a name without links."
            : baseline.RequiresCountReview && CountReview.IsChecked != true ? "Review the count above before saving."
            : selected == 0 ? "Include at least one entry to save a collection."
            : null;
        string total = hidden > 0 ? $"{selected} selected, including {hidden} hidden." : $"{selected} selected.";
        Feedback.Text = total + " " + (problem ?? (editor!.GamesOnly
            ? "All non-games skipped. Untick Games only to restore choices."
            : "Edit titles or check rows to include them."));
        if (Draft && problem == null && (!CollectionSnapshot.IsValidTitle(CollectionName.Text.Trim()) ||
            Session!.Current.Collections.Any(item => string.Equals(item.Name, CollectionName.Text.Trim(), StringComparison.OrdinalIgnoreCase))))
        {
            problem = "Choose a unique collection name without links.";
            Feedback.Text = problem;
        }
        SaveCollection.IsEnabled = problem == null;
    }

    private void SetReviewEnabled(bool enabled)
    {
        Games.IsEnabled = Filters.IsEnabled = ReviewOptions.IsEnabled = enabled;
        Discard.Visibility = !enabled || durable != null ? Visibility.Visible : Visibility.Collapsed;
        SaveCollection.Content = !enabled ? "_Retry save…" : durable == null ? "_Save collection…" : "_Save a copy…";
    }

    private void ShowSaved(CollectionSnapshot saved, string message)
    {
        durable = saved;
        baseline = null;
        editor = null;
        OpenCollection.Visibility = Start.Visibility = Visibility.Collapsed;
        PreviewHeader.Visibility = Results.Visibility = Back.Visibility = Visibility.Visible;
        ResetDetails();
        ModeLabel.Text = "Collection";
        Heading.Text = $"{saved.Year} collection";
        ChoiceColumn.Visibility = Visibility.Collapsed;
        TitleColumn.CellTemplate = (DataTemplate)Resources["SavedTitle"];
        EditCopy.Visibility = Visibility.Visible;
        ReviewOptions.Visibility = CountReview.Visibility = SaveCollection.Visibility = Discard.Visibility = Visibility.Collapsed;
        Games.IsEnabled = Filters.IsEnabled = true;
        StartList(saved.Entries.Where(e => e.Included == true), showExtras: true);
        Summary.Text = $"{Quantity(rows.Length, "entry", "entries")} included   ·   {saved.Entries.Length - rows.Length} skipped";
        SetNotice(message, NoticeKind.Success);
        Feedback.Text = saved.RequiresCountReview
            ? "The original Replay count was unverified or mismatched. You reviewed it before saving."
            : "Edit a copy to change titles or include skipped games.";
    }

    private void EditCopyClick(object sender, RoutedEventArgs e)
    {
        if (Session != null || durable == null || activeOperation != null) return;
        ShowPreview(new ReplayPreview(durable.Year, durable.Entries.Select(entry => entry.Observation),
            durable.GamesPlayed) { IsManualCountOnly = durable.IsManualCountOnly }, durable);
    }

    private void DiscardClick(object sender, RoutedEventArgs e)
    {
        if (Session != null || activeOperation != null) return;
        if (durable != null)
            ShowSaved(durable, "Changes discarded. Your saved collection is unchanged.");
        else
            ShowImport();
    }

    private string? ChooseDestination()
    {
        var dialog = new SaveFileDialog
        {
            Title = "Save a new collection", Filter = FileFilter, DefaultExt = ".gamerank",
            FileName = $"Games {baseline!.Year}", AddToRecent = false, OverwritePrompt = false
        };
        return dialog.ShowDialog(this) == true ? dialog.FileName : null;
    }

    private string? ChooseCollection()
    {
        var dialog = new OpenFileDialog { Title = "Open collection", Filter = FileFilter, AddToRecent = false };
        return dialog.ShowDialog(this) == true ? dialog.FileName : null;
    }

    private async void SaveCollectionClick(object sender, RoutedEventArgs e)
    {
        if (Session != null) { CreateDraft(); return; }
        if (baseline == null || activeOperation != null || !SaveCollection.IsEnabled || savePath() is not { } path)
            return;
        editor!.EndTitleEdit();
        var snapshot = editor.Snapshot(CountReview.IsChecked == true);

        using var cancellation = new CancellationTokenSource();
        activeOperation = cancellation;
        SetBusy(true);
        Feedback.Text = "Saving collection…";
        try
        {
            await Task.Run(() => store.SaveNew(path, snapshot, cancellation.Token), cancellation.Token);
            // Once publication succeeds, a late Cancel cannot undo the save.
            ShowSaved(snapshot, "Collection saved. You can reopen it offline.");
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            Feedback.Text = "Save cancelled. No file was created.";
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            SetReviewEnabled(false);
            Feedback.Text = File.Exists(path)
                ? "That file already exists. Retry with a new name or discard changes."
                : "Could not save. Retry in a writable folder or discard changes.";
        }
        finally
        {
            activeOperation = null;
            SetBusy(false);
        }
    }

    private async void OpenCollectionClick(object sender, RoutedEventArgs e)
    {
        if (Busy || openPath() is not { } path) return;
        if (Session != null)
        {
            if (!LeaveEditor()) return;
            Activate(null);
            Start.Visibility = Back.Visibility = Visibility.Visible;
            NoCollections.Visibility = Visibility.Collapsed;
        }
        using var cancellation = new CancellationTokenSource();
        activeOperation = cancellation;
        SetBusy(true);
        SetNotice("Opening collection…", NoticeKind.Info);
        try
        {
            var saved = await Task.Run(() => CollectionStore.Open(path, cancellation.Token), cancellation.Token);
            cancellation.Token.ThrowIfCancellationRequested();
            if (Session != null) ShowPreview(Preview(saved), saved);
            else ShowSaved(saved, "Collection opened offline.");
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            ShowMessage("Open cancelled.", false);
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            ShowMessage("Could not open this collection. Choose a readable GameTierList file.");
        }
        finally
        {
            activeOperation = null;
            SetBusy(false);
            UpdateSaveState();
        }
    }

    private static bool IsFileError(Exception ex) =>
        ex is IOException or InvalidDataException or UnauthorizedAccessException or DbException or ArgumentException;

    private void SetBusy(bool busy)
    {
        ProjectBar.IsEnabled = Sidebar.IsEnabled = !busy && !LookupOpen;
        Results.IsEnabled = Back.IsEnabled = !busy && !LookupOpen;
        Inputs.IsEnabled = OpenCollection.IsEnabled = !busy;
        // The lookup panel covers the workspace and has its own cancel button.
        Cancel.Visibility = busy && !LookupOpen ? Visibility.Visible : Visibility.Collapsed;
    }

    private void WindowClosing(object? sender, CancelEventArgs e)
    {
        if (!Picker.IsEnabled || Session != null)
        {
            CloseProjectWindow(e);
            return;
        }
        if (activeOperation != null && baseline != null)
        {
            activeOperation.Cancel();
            e.Cancel = true;
            return;
        }
        if (HasChanges && !confirmDiscard()) e.Cancel = true;
    }
}
