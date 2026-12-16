using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using GameTierList.Core;
using GameTierList.Infrastructure;
using Microsoft.Win32;

namespace GameTierList.Desktop;

public partial class MainWindow : Window
{
    private readonly ReplayImporter importer;
    private readonly Action<Uri> launchBrowser;
    private CancellationTokenSource? activeRead;
    private ReplayPreview? preview;

    public MainWindow() : this(new ReplayImporter(), uri =>
        Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true })?.Dispose()) { }

    internal MainWindow(ReplayImporter importer, Action<Uri> launchBrowser)
    {
        this.importer = importer;
        this.launchBrowser = launchBrowser;
        InitializeComponent();
        Year.Text = DateTime.Today.Year.ToString(CultureInfo.InvariantCulture);
    }

    private void LinkChanged(object sender, RoutedEventArgs e)
    {
        if (ReplayLink.ImportYear(Link.Text.Trim()) is int year)
            Year.Text = year.ToString(CultureInfo.InvariantCulture);
        InputsChanged(sender, e);
    }

    private void OpenBrowser(object sender, RoutedEventArgs e)
    {
        if (activeRead != null)
            return;
        var input = Link.Text.Trim();
        var uri = ReplayLink.ForBrowser(input.Length == 0 ? "https://store.steampowered.com/replay/" : input);
        if (uri == null)
        {
            ShowMessage("Use an HTTPS Steam Store Replay or s.team year link. Leave the field blank for your own Replay.");
            return;
        }

        try
        {
            launchBrowser(uri);
            Link.Clear();
            ShowMessage("When the Replay is visible, save the page as HTML only. Keep the saved file private.", false);
        }
        catch (Win32Exception)
        {
            ShowMessage("Windows could not open your browser. Open Steam Replay manually and save the page.");
        }
    }

    private bool TryGetInputs(out int year, out int? gamesPlayed)
    {
        gamesPlayed = null;
        if (!int.TryParse(Year.Text, NumberStyles.None, CultureInfo.InvariantCulture, out year) ||
            year is < 2022 or > 2099)
        {
            ShowMessage("Enter the four-digit Replay year, starting with 2022.");
            Year.Focus();
            return false;
        }

        if (Count.Text.Length > 0)
        {
            if (!int.TryParse(Count.Text, NumberStyles.None, CultureInfo.InvariantCulture, out int count))
            {
                ShowMessage("Enter a nonnegative whole number for Games Played or leave it blank.");
                Count.Focus();
                return false;
            }
            gamesPlayed = count;
        }
        return true;
    }

    private async void ImportLink(object sender, RoutedEventArgs e)
    {
        if (activeRead != null || !TryGetInputs(out int year, out int? gamesPlayed))
            return;

        string link = Link.Text.Trim();
        await RunPreviewAsync(token => importer.ImportAsync(link, year, gamesPlayed, token), fromLink: true);
    }

    private async void ChooseFile(object sender, RoutedEventArgs e)
    {
        if (activeRead != null || !TryGetInputs(out int year, out int? gamesPlayed))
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
        if (activeRead != null)
            return;

        using var cancellation = new CancellationTokenSource();
        activeRead = cancellation;
        Inputs.IsEnabled = false;
        Cancel.Visibility = Visibility.Visible;
        Cancel.Focus();
        ShowMessage(fromLink ? "Importing public Replay…" : "Reading the saved page…", false);
        var token = cancellation.Token;
        try
        {
            var result = await Task.Run(() => read(token), token);
            token.ThrowIfCancellationRequested();
            if (result is ReplayPreview ready)
                ShowPreview(ready);
            else if (result is ReplayFailure failure)
                ShowMessage(Explain(failure) + (fromLink ? " You can use Open in browser and then Choose HTML file." : ""));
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
            activeRead = null;
            Inputs.IsEnabled = true;
            Cancel.Visibility = Visibility.Collapsed;
        }
    }

    private void ShowPreview(ReplayPreview result)
    {
        preview = result;
        Heading.Text = $"Steam Replay {result.Year}";
        Summary.Text = string.Join("   ·   ", Quantity(result.Regular.Length, "game"), Quantity(result.Demos.Length, "demo"),
            Quantity(result.Playtests.Length, "playtest"), $"{result.Unknown.Length} unclassified");
        var message = result.Comparison switch
        {
            CountComparison.Match when result.IsManualCountOnly =>
                $"Unverified headline. Your entry ({result.GamesPlayed}) matches the list. Review the selected year's Games Played count.",
            CountComparison.Mismatch when result.IsManualCountOnly =>
                $"Count mismatch. You entered {result.GamesPlayed} for {result.Regular.Length} regular games. The headline is unverified.",
            CountComparison.Match => $"Games Played matches the regular game count ({result.GamesPlayed}).",
            CountComparison.Mismatch => $"Count mismatch. Games Played shows {result.GamesPlayed}, but the annual list has {result.Regular.Length} regular games. Check the original Replay.",
            _ => "Games Played unverified. Check the selected year's headline. Enter its count and preview again to compare manually."
        };
        if (result.IsEmpty)
            message += " The annual list is empty.";
        if (!result.Unknown.IsEmpty)
            message += " Review the unclassified entries. Their flags are incomplete.";
        SetNotice(message, !result.CanAcceptAutomatically);
        Empty.Visibility = Visibility.Collapsed;
        Results.Visibility = Visibility.Visible;
        Demos.IsChecked = Playtests.IsChecked = false;
        Demos.IsEnabled = !result.Demos.IsEmpty;
        Playtests.IsEnabled = !result.Playtests.IsEmpty;
        RefreshRows();
    }

    private static string Quantity(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count} {noun}s";

    internal sealed record PreviewRow(int Position, uint AppId, string Kind, string Sessions, string Share);

    private void RefreshRows()
    {
        if (preview == null)
            return;
        var rows = preview.Regular.Select(row => (Row: row, Kind: "Game"))
            .Concat(preview.Unknown.Select(row => (Row: row, Kind: "Unclassified")));
        if (Demos.IsChecked == true)
            rows = rows.Concat(preview.Demos.Select(row => (Row: row, Kind: "Demo")));
        if (Playtests.IsChecked == true)
            rows = rows.Concat(preview.Playtests.Select(row => (Row: row, Kind: "Playtest")));

        Games.ItemsSource = rows.OrderBy(item => item.Row.SourceOrdinal).Select(item => new PreviewRow(
            item.Row.SourceOrdinal + 1,
            item.Row.AppId,
            item.Kind,
            item.Row.TotalSessions?.ToString(CultureInfo.CurrentCulture) ?? "—",
            item.Row.TotalPlaytimePercentageX100 is int share ? $"{share / 100m:F2}%" : "—"
        )).ToArray();
    }

    private void ShowMessage(string text, bool warning = true)
    {
        preview = null;
        Games.ItemsSource = null;
        Heading.Text = "Replay preview";
        Summary.Text = "Import a public link or choose a saved page.";
        Results.Visibility = Visibility.Collapsed;
        Empty.Visibility = Visibility.Visible;
        SetNotice(text, warning);
    }

    private void SetNotice(string text, bool warning)
    {
        Status.Text = text;
        Notice.Background = warning ? Brushes.PapayaWhip : Brushes.Honeydew;
    }

    private static string Explain(ReplayFailure failure) => failure.Error switch
    {
        ReplayError.InvalidLink => "Paste a public HTTPS Steam Replay link with a year or an s.team Replay short link.",
        ReplayError.RedirectRejected => "Steam redirected outside the supported Replay route or exceeded the redirect limit.",
        ReplayError.RateLimited => "Steam is limiting requests. Wait before trying again.",
        ReplayError.ImportTimedOut => "The Replay request timed out.",
        ReplayError.NetworkFailure => "The Replay could not be retrieved. Check the link and your connection.",
        ReplayError.PageTooLarge => "This page exceeds the size or nesting limit. Save the Replay as HTML only (up to 16 MiB).",
        ReplayError.AccessRequired => "Replay unavailable. Sign in to Steam in your browser, check visibility and save the visible Replay.",
        ReplayError.YearMismatch or ReplayError.InvalidYear => "The year could not be verified. Select the matching Replay year.",
        ReplayError.AmbiguousPage => "Found multiple Replay records. Save a single Replay page and try again.",
        ReplayError.CountConflict when failure.ConflictingCounts is { } counts =>
            $"Your entry ({counts.Entered}) conflicts with Games Played ({counts.Headline}). The annual list has {counts.Regular} regular games. Check the original Replay.",
        ReplayError.MissingSummary or ReplayError.InvalidSummary => "Missing or unreadable annual summary. Save the full Replay page again.",
        _ when failure.SourceOrdinal.HasValue => $"Annual entry {failure.SourceOrdinal + 1} is invalid ({failure.Error}). Check the original page and save again.",
        _ => "Unsupported page. Check that the Replay is visible, then save as HTML only. The page layout may have changed."
    };

    private void InputsChanged(object sender, RoutedEventArgs e)
    {
        if (preview != null)
            ShowMessage("Import a link or choose a file to check the new values.", false);
    }

    private void FilterChanged(object sender, RoutedEventArgs e) => RefreshRows();
    private void CancelRead(object sender, RoutedEventArgs e) => activeRead?.Cancel();
    private void WindowClosed(object? sender, EventArgs e) => activeRead?.Cancel();
}
