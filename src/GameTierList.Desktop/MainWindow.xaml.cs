using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using GameTierList.Core;
using GameTierList.Infrastructure;
using GameTierList.Infrastructure.Data;
using Microsoft.Win32;

namespace GameTierList.Desktop;

public partial class MainWindow : Window
{
    private readonly ReplayImporter importer;
    private readonly Action<Uri> launchBrowser;
    private CancellationTokenSource? activeOperation;

    public MainWindow() : this(new ReplayImporter(), uri =>
        Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true })?.Dispose(),
        dataRoot: Path.Combine(AppContext.BaseDirectory, "data")) { }

    internal MainWindow(ReplayImporter importer, Action<Uri> launchBrowser, CollectionStore? store = null,
        Func<string?>? savePath = null, Func<string?>? openPath = null, Func<bool>? confirmDiscard = null,
        Func<string?>? chooseFolder = null, Func<string?>? chooseCover = null, IOnlineDetails? online = null,
        string? dataRoot = null, Func<string, bool>? confirmDelete = null, Func<string?>? chooseRoot = null)
    {
        this.online = online ?? new OnlineDetails(CoverImages.DecodeOnline, CoverImages.DecodeSteam);
        this.chooseFolder = chooseFolder ?? ChooseSteamFolder;
        this.chooseCover = chooseCover ?? ChooseCoverFile;
        this.importer = importer;
        this.launchBrowser = launchBrowser;
        this.store = store ?? new CollectionStore();
        this.savePath = savePath ?? ChooseDestination;
        this.openPath = openPath ?? ChooseCollection;
        this.confirmDiscard = confirmDiscard ?? (() => MessageBox.Show(this, "Discard your unsaved changes?",
            "GameTierList", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes);
        this.confirmDelete = confirmDelete ?? (name => MessageBox.Show(this, boardId == null
            ? $"Delete “{name}” and its games from this project?"
            : $"Permanently delete the board “{name}”? The collection and other boards stay unchanged.",
            boardId == null ? "Delete collection" : "Delete board", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes);
        this.chooseRoot = chooseRoot ?? ChooseDataFolder;
        InitializeComponent();
        CardSize.ItemsSource = new[] { "Compact", "Standard", "Large" };
        CardSize.SelectedIndex = 1;
        ConfigureHeaders();
        Loaded += MonitorTheme;
        FileYear.Text = DateTime.Today.Year.ToString(CultureInfo.InvariantCulture);
        if (dataRoot != null) PickProject(dataRoot);
    }

    private void LinkChanged(object sender, RoutedEventArgs e)
    {
        DetectedYear.Text = ReplayLink.ImportYear(Link.Text.Trim()) is int year ? $"Steam Replay {year}" : "";
        InputsChanged(sender, e);
    }

    private void OpenBrowser(object sender, RoutedEventArgs e)
    {
        if (activeOperation != null)
            return;
        var input = Link.Text.Trim();
        var uri = ReplayLink.ForBrowser(input.Length == 0 ? "https://store.steampowered.com/replay/" : input);
        if (uri == null)
        {
            ShowMessage("Clear the link to open your own Steam Replay, or paste a Steam Replay sharing link.");
            return;
        }

        try
        {
            launchBrowser(uri);
            Link.Clear();
            ShowMessage("In Steam Replay, choose Share to copy the public link or press Ctrl+S to save a private copy.", false);
        }
        catch (Win32Exception)
        {
            ShowMessage("Windows could not open your browser. Open Steam Replay manually and save the page.");
        }
    }

    private bool TryGetCount(out int? gamesPlayed)
    {
        gamesPlayed = null;
        if (Count.Text.Length > 0)
        {
            if (!int.TryParse(Count.Text, NumberStyles.None, CultureInfo.InvariantCulture, out int count))
            {
                CountOptions.IsExpanded = true;
                ShowMessage("Enter the number next to Games Played or leave it blank.");
                Count.Focus();
                return false;
            }
            gamesPlayed = count;
        }
        return true;
    }

    private async void ImportLink(object sender, RoutedEventArgs e)
    {
        if (activeOperation != null)
            return;

        string link = Link.Text.Trim();
        if (ReplayLink.ImportYear(link) is not int year)
        {
            ShowMessage(link.Length == 0
                ? "Paste a public link first. Choose Open Steam Replay to find yours."
                : "Open your year in Steam Replay and choose Share. Paste the full public link here.");
            Link.Focus();
            return;
        }
        if (!TryGetCount(out int? gamesPlayed))
            return;
        await RunPreviewAsync(token => importer.ImportAsync(link, year, gamesPlayed, token), fromLink: true);
    }

    private async void ChooseFile(object sender, RoutedEventArgs e)
    {
        if (activeOperation != null)
            return;
        if (!int.TryParse(FileYear.Text, NumberStyles.None, CultureInfo.InvariantCulture, out int year) ||
            year is < 2022 or > 2099)
        {
            ShowMessage("Enter the four-digit year shown in the saved Replay, starting with 2022.");
            FileYear.Focus();
            return;
        }
        if (!TryGetCount(out int? gamesPlayed))
            return;

        var dialog = new OpenFileDialog
        {
            Title = "Choose a saved Steam Replay",
            Filter = "HTML pages (*.html, *.htm)|*.html;*.htm",
            AddToRecent = false
        };
        if (dialog.ShowDialog(this) != true)
            return;

        await PreviewFileAsync(dialog.FileName, year, gamesPlayed);
    }

    internal Task PreviewFileAsync(string path, int year, int? gamesPlayed) =>
        RunPreviewAsync(async token =>
        {
            await using var stream = File.OpenRead(path);
            return await SavedReplayPage.ReadAsync(stream, year, gamesPlayed, token).ConfigureAwait(false);
        }, fromLink: false);

    private async Task RunPreviewAsync(Func<CancellationToken, Task<ReplayResult>> read, bool fromLink)
    {
        if (activeOperation != null)
            return;

        using var cancellation = new CancellationTokenSource();
        activeOperation = cancellation;
        SetBusy(true);
        ShowMessage(fromLink ? "Importing public Replay…" : "Reading the saved page…", false);
        Cancel.Visibility = Visibility.Visible;
        Cancel.Focus();
        var token = cancellation.Token;
        try
        {
            var result = await Task.Run(() => read(token), token);
            token.ThrowIfCancellationRequested();
            if (result is ReplayPreview ready)
                ShowPreview(ready);
            else if (result is ReplayFailure failure)
            {
                if (failure.Error == ReplayError.CountConflict)
                    CountOptions.IsExpanded = true;
                if (fromLink && failure.Error == ReplayError.AccessRequired)
                    FileOptions.IsExpanded = true;
                ShowMessage(Explain(failure, fromLink));
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            ShowMessage("Preview cancelled. No changes were saved.", false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowMessage("The file could not be read. Choose an accessible local copy.");
        }
        finally
        {
            activeOperation = null;
            SetBusy(false);
            UpdateSaveState();
            ProjectChanged();
        }
    }

    private void ShowPreview(ReplayPreview result, CollectionSnapshot? saved = null)
    {
        portraitNames = result.PortraitNames;
        durable = saved;
        OpenCollection.Visibility = Visibility.Collapsed;
        Start.Visibility = Visibility.Collapsed;
        PreviewHeader.Visibility = Back.Visibility = Visibility.Visible;
        Heading.Text = $"Steam Replay {result.Year}";
        Summary.Text = string.Join("   ·   ", Quantity(result.Regular.Length, "game"), Quantity(result.Demos.Length, "demo"),
            Quantity(result.Playtests.Length, "playtest"), $"{result.Unknown.Length} unclassified");
        string regular = Quantity(result.Regular.Length, "regular game");
        var message = result.Comparison switch
        {
            CountComparison.Match when result.IsManualCountOnly =>
                $"Your count ({result.GamesPlayed}) matches the list, but the total on Steam is unverified.",
            CountComparison.Mismatch when result.IsManualCountOnly =>
                $"Count mismatch. You entered {result.GamesPlayed} for {regular}. The headline is unverified.",
            CountComparison.Match => $"The game count matches your Steam Replay ({result.GamesPlayed}).",
            CountComparison.Mismatch => $"Count mismatch. Games Played shows {result.GamesPlayed}, but the annual list has {regular}. Check the original Replay.",
            _ => "Games Played is unverified. To compare it yourself, go back to import and enter the count shown on Steam."
        };
        if (result.IsEmpty)
            message += " The annual list is empty.";
        if (!result.Unknown.IsEmpty)
            message += " Steam did not identify every entry as a game, demo or playtest.";
        SetNotice(message, result.CanAcceptAutomatically ? NoticeKind.Success : NoticeKind.Warning);
        Results.Visibility = Visibility.Visible;
        BeginReview(saved ?? CollectionSnapshot.FromPreview(result));
        if (Session != null && activeId == null) PrepareDraft(result.Year, saved != null);
        Back.Focus();
    }

    private static string Quantity(int count, string noun, string? plural = null) =>
        count == 1 ? $"1 {noun}" : $"{count} {plural ?? noun + "s"}";

    private void ShowImport()
    {
        ResetDetails();
        durable = baseline = null;
        editor = null;
        issue = null;
        CountReview.Visibility = Visibility.Collapsed;
        rows = [];
        ModeLabel.Text = "Preview";
        OpenCollection.Visibility = Visibility.Visible;
        Games.ItemsSource = Posters.ItemsSource = null;
        GameInfo.DataContext = null;
        Inspector.Visibility = Visibility.Collapsed;
        PreviewHeader.Visibility = Results.Visibility = Back.Visibility = Notice.Visibility = Visibility.Collapsed;
        Start.Visibility = Visibility.Visible;
        Status.Text = string.Empty;
    }

    private void BackToImport(object sender, RoutedEventArgs e)
    {
        if (Session != null)
        {
            if (LeaveEditor()) Activate(Session.Current.Collections.FirstOrDefault()?.Id);
            return;
        }
        if (activeOperation != null || (HasChanges && !confirmDiscard()))
            return;
        ShowImport();
        Link.Focus();
        Link.SelectAll();
    }

    private void ShowMessage(string text, bool warning = true)
    {
        ShowImport();
        if (Session != null) Back.Visibility = Visibility.Visible;
        SetNotice(text, warning ? NoticeKind.Warning : NoticeKind.Info);
    }

    private enum NoticeKind { Info, Success, Warning }

    private void SetNotice(string text, NoticeKind kind)
    {
        var (surface, ink) = NoticeColors(kind);
        Notice.SetResourceReference(BackgroundProperty, surface);
        Status.SetResourceReference(ForegroundProperty, ink);
        Notice.Visibility = Visibility.Visible;
        Status.Text = text;
    }

    private static (string Surface, string Ink) NoticeColors(NoticeKind kind) => kind switch
    {
        NoticeKind.Success => ("SuccessSurface", "SuccessText"),
        NoticeKind.Warning => ("WarningSurface", "WarningText"),
        _ => ("AccentSurface", "Accent")
    };

    private static string Explain(ReplayFailure failure, bool fromLink) => failure.Error switch
    {
        ReplayError.InvalidLink => "Choose Share on your Steam Replay and paste the public link for that year.",
        ReplayError.RedirectRejected => "This link didn't lead to a supported Replay. Try a new link from Steam or choose a saved file.",
        ReplayError.RateLimited => "Steam is limiting requests. Try again later or choose a saved file.",
        ReplayError.ImportTimedOut => "Steam took too long to respond. Try again or choose a saved file.",
        ReplayError.NetworkFailure => "Couldn’t load the Replay. Check the link and your connection, or choose a saved file.",
        ReplayError.PageTooLarge => "This page exceeds the size or nesting limit. Save the Replay as HTML only (up to 16 MiB).",
        ReplayError.AccessRequired => "This Replay may be private. Select Open Steam Replay, save the page, then select Choose saved file.",
        ReplayError.YearMismatch or ReplayError.InvalidYear when fromLink =>
            "The Replay year doesn't match the link. Copy a new link from the year you want on Steam.",
        ReplayError.YearMismatch or ReplayError.InvalidYear => "The year could not be verified. Check the file year and choose the saved file again.",
        ReplayError.AmbiguousPage => "Found multiple Replay records. Save a single Replay page and try again.",
        ReplayError.CountConflict when failure.ConflictingCounts is { } counts =>
            $"Your entry ({counts.Entered}) conflicts with Games Played ({counts.Headline}). The annual list has {counts.Regular} regular games. Check the original Replay.",
        ReplayError.MissingSummary or ReplayError.InvalidSummary => "Missing or unreadable annual summary. Save the full Replay page again.",
        _ when failure.SourceOrdinal.HasValue => $"Annual entry {failure.SourceOrdinal + 1} is invalid ({failure.Error}). Check the original page and save again.",
        _ => "Unsupported page. Check that the Replay is visible, then save as HTML only. The page layout may have changed."
    };

    private void InputsChanged(object sender, RoutedEventArgs e)
    {
        if (baseline != null || Notice.Visibility == Visibility.Visible)
            ShowImport();
        CountOptions.Header = Count.Text.Length == 0
            ? "Compare the game count (optional)"
            : $"Compare the game count ({Count.Text})";
    }

    private void CancelOperation(object sender, RoutedEventArgs e) => activeOperation?.Cancel();
    private void WindowClosed(object? sender, EventArgs e)
    {
        activeOperation?.Cancel();
        ApiKey.Clear();
    }
}
