using System.ComponentModel;
using System.Data.Common;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using GameTierList.Core;
using GameTierList.Infrastructure.Data;
using Microsoft.Win32;

namespace GameTierList.Desktop;

public partial class MainWindow
{
    private const string CollectionFilter = "GameTierList collections (*.gamerank)|*.gamerank";
    private readonly CollectionStore store;
    private readonly Func<string?> savePath;
    private readonly Func<string?> openPath;
    private readonly Func<bool> confirmDiscard;
    private CollectionSnapshot? durable;
    private CollectionSnapshot? baseline;
    private PreviewRow[] rows = [];

    internal sealed record PreviewRow(ReplayGame Source)
    {
        private static readonly string[] KnownChoices = ["Include", "Skip"];
        private static readonly string[] UnknownChoices = ["Choose…", "Include", "Skip"];

        public int Position => Source.SourceOrdinal + 1;
        public uint AppId => Source.AppId;
        public string Kind => Source.Kind.ToString();
        public string Sessions => Source.TotalSessions?.ToString(CultureInfo.CurrentCulture) ?? "—";
        public string Share => Source.TotalPlaytimePercentageX100 is int share ? $"{share / 100m:F2}%" : "—";
        public IReadOnlyList<string> Choices => Source.Kind == GameKind.Unclassified ? UnknownChoices : KnownChoices;
        public required string Title { get; set; }
        public required string Choice { get; set; }
        public bool? Included => Choice switch { "Include" => true, "Skip" => false, _ => null };

        public static PreviewRow From(CollectionEntry entry) => new(entry.Observation)
        {
            Title = entry.Title,
            Choice = entry.Included switch { true => "Include", false => "Skip", null => "Choose…" }
        };
    }

    private bool HasChanges => baseline != null && (CountReview.IsChecked != baseline.CountReviewed ||
        rows.Where((row, i) => row.Title != baseline.Entries[i].Title || row.Included != baseline.Entries[i].Included).Any());

    private void BeginReview(CollectionSnapshot source)
    {
        baseline = source;
        rows = [.. source.Entries.Select(PreviewRow.From)];
        ModeLabel.Text = "Review";
        ChoiceColumn.Visibility = TitleColumn.Visibility = Visibility.Visible;
        SavedTitleColumn.Visibility = EditCopy.Visibility = Visibility.Collapsed;
        ReviewOptions.Visibility = SaveCollection.Visibility = Visibility.Visible;
        CountReview.Visibility = source.RequiresCountReview ? Visibility.Visible : Visibility.Collapsed;
        CountReview.IsChecked = source.CountReviewed;
        SetReviewEnabled(true);
        Demos.IsChecked = durable != null && Demos.IsEnabled;
        Playtests.IsChecked = durable != null && Playtests.IsEnabled;
        RefreshRows();
        UpdateSaveState();
    }

    private void RefreshRows()
    {
        Games.ItemsSource = rows.Where(row => row.Source.Kind switch
        {
            GameKind.Demo => Demos.IsChecked == true,
            GameKind.Playtest => Playtests.IsChecked == true,
            _ => true
        }).ToArray();
    }

    private void ReviewUpdated(object sender, DataTransferEventArgs e) => UpdateSaveState();
    private void CountReviewChanged(object sender, RoutedEventArgs e) => UpdateSaveState();

    private void UpdateSaveState()
    {
        if (baseline == null || !Games.IsEnabled)
            return;
        int selected = rows.Count(row => row.Included == true);
        int hidden = selected - Games.Items.Cast<PreviewRow>().Count(row => row.Included == true);
        var invalid = rows.FirstOrDefault(row => !CollectionSnapshot.IsValidTitle(row.Title));
        string? problem = rows.Any(row => row.Included == null) ? "Choose Include or Skip for each unclassified entry."
            : baseline.RequiresCountReview && CountReview.IsChecked != true ? "Review the count above before saving."
            : selected == 0 ? "Include at least one entry to save a collection."
            : invalid != null && CollectionSnapshot.HasIncompleteCharacter(invalid.Title)
                ? $"Retype the incomplete character in the title for row #{invalid.Position}."
            : invalid != null ? $"Check the title for {invalid.Kind.ToLowerInvariant()} #{invalid.Position}. Enter a name without links."
            : null;
        Feedback.Text = problem ?? (hidden > 0
            ? $"{selected} selected, including {hidden} hidden by filters."
            : $"{selected} selected. Edit titles and choose which games to include.");
        SaveCollection.IsEnabled = problem == null;
    }

    private void SetReviewEnabled(bool enabled)
    {
        Games.IsEnabled = ReviewOptions.IsEnabled = enabled;
        Discard.Visibility = !enabled || durable != null ? Visibility.Visible : Visibility.Collapsed;
        SaveCollection.Content = !enabled ? "_Retry save…" : durable == null ? "_Save collection…" : "_Save a copy…";
    }

    private void ShowSaved(CollectionSnapshot saved, string message)
    {
        durable = saved;
        baseline = null;
        rows = [.. saved.Entries.Where(e => e.Included == true).Select(PreviewRow.From)];
        OpenCollection.Visibility = Start.Visibility = Visibility.Collapsed;
        PreviewHeader.Visibility = Results.Visibility = Back.Visibility = Visibility.Visible;
        ModeLabel.Text = "Collection";
        Heading.Text = $"{saved.Year} collection";
        Summary.Text = $"{Quantity(rows.Length, "entry", "entries")} included   ·   {saved.Entries.Length - rows.Length} skipped";
        ChoiceColumn.Visibility = TitleColumn.Visibility = Visibility.Collapsed;
        SavedTitleColumn.Visibility = EditCopy.Visibility = Visibility.Visible;
        ReviewOptions.Visibility = CountReview.Visibility = SaveCollection.Visibility = Discard.Visibility = Visibility.Collapsed;
        Games.IsEnabled = true;
        Games.ItemsSource = rows;
        SetNotice(message, Brushes.Honeydew);
        Feedback.Text = saved.RequiresCountReview
            ? "The original Replay count was unverified or mismatched. You reviewed it before saving."
            : "Edit a copy to change titles or include skipped games.";
    }

    private void EditCopyClick(object sender, RoutedEventArgs e)
    {
        if (durable == null || activeOperation != null) return;
        ShowPreview(new ReplayPreview(durable.Year, durable.Entries.Select(entry => entry.Observation),
            durable.GamesPlayed) { IsManualCountOnly = durable.IsManualCountOnly }, durable);
    }

    private void DiscardClick(object sender, RoutedEventArgs e)
    {
        if (activeOperation != null) return;
        if (durable != null)
            ShowSaved(durable, "Changes discarded. Your saved collection is unchanged.");
        else
            ShowImport();
    }

    private string? ChooseDestination()
    {
        var dialog = new SaveFileDialog
        {
            Title = "Save a new collection", Filter = CollectionFilter, DefaultExt = ".gamerank",
            FileName = $"Games {baseline!.Year}", AddToRecent = false, OverwritePrompt = false
        };
        return dialog.ShowDialog(this) == true ? dialog.FileName : null;
    }

    private string? ChooseCollection()
    {
        var dialog = new OpenFileDialog { Title = "Open collection", Filter = CollectionFilter, AddToRecent = false };
        return dialog.ShowDialog(this) == true ? dialog.FileName : null;
    }

    private async void SaveCollectionClick(object sender, RoutedEventArgs e)
    {
        if (baseline == null || activeOperation != null || !SaveCollection.IsEnabled || savePath() is not { } path)
            return;
        var snapshot = baseline with
        {
            CountReviewed = CountReview.IsChecked == true,
            Entries = [.. baseline.Entries.Select((entry, i) => entry with
            {
                Included = rows[i].Included,
                TitleOverride = rows[i].Title.Trim() == entry.DefaultTitle ? null : rows[i].Title.Trim()
            })]
        };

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
        if (activeOperation != null || openPath() is not { } path) return;
        using var cancellation = new CancellationTokenSource();
        activeOperation = cancellation;
        SetBusy(true);
        SetNotice("Opening collection…", Brushes.AliceBlue);
        try
        {
            var saved = await Task.Run(() => CollectionStore.Open(path, cancellation.Token), cancellation.Token);
            cancellation.Token.ThrowIfCancellationRequested();
            ShowSaved(saved, "Collection opened offline.");
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            ShowMessage("Open cancelled.", false);
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            ShowMessage("Could not open this collection. Choose a readable GameTierList v1 file.");
        }
        finally
        {
            activeOperation = null;
            SetBusy(false);
        }
    }

    private static bool IsFileError(Exception ex) =>
        ex is IOException or InvalidDataException or UnauthorizedAccessException or DbException or ArgumentException;

    private void SetBusy(bool busy)
    {
        Inputs.IsEnabled = OpenCollection.IsEnabled = Results.IsEnabled = Back.IsEnabled = !busy;
        Cancel.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
    }

    private void WindowClosing(object? sender, CancelEventArgs e)
    {
        if (activeOperation != null && baseline != null)
        {
            activeOperation.Cancel();
            e.Cancel = true;
            return;
        }
        if (HasChanges && !confirmDiscard()) e.Cancel = true;
    }
}
