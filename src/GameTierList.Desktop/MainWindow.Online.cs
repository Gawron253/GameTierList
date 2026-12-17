using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using GameTierList.Core;
using GameTierList.Infrastructure;

namespace GameTierList.Desktop;

// Online lookup setup. Opening, switching source and closing never send anything.
// Only Start lookup or Try again calls the selected provider, with no fallback.
public partial class MainWindow
{
    private static readonly Uri KeyPage = new("https://www.steamgriddb.com/profile/preferences");
    private readonly IOnlineDetails online;

    private bool LookupOpen => LookupPanel.Visibility == Visibility.Visible;
    private DetailsProvider Provider => UseSteam.IsChecked == true ? DetailsProvider.Steam :
        UseSteamGrid.IsChecked == true ? DetailsProvider.SteamGridDb : DetailsProvider.Wikidata;
    private string ProviderName => Provider == DetailsProvider.Steam ? "Steam" : Provider == DetailsProvider.SteamGridDb ? "SteamGridDB" : "Wikidata";

    private void FindDetailsClick(object sender, RoutedEventArgs e)
    {
        if (!CanEdit) return;
        editor!.EndTitleEdit();
        RefreshTitleView();
        LookupHint.Text = activeId != null ? "This fills gaps only. Changes save automatically. Undo reverses this lookup." :
            "Your edits stay intact. Undo reverses this lookup. Create the collection to keep results.";
        LookupPanel.Visibility = Visibility.Visible;
        ProjectBar.IsEnabled = Sidebar.IsEnabled = false;
        Results.IsEnabled = Back.IsEnabled = false;
        ResetLookup();
        (UseSteam.IsChecked == true ? UseSteam : UseSteamGrid.IsChecked == true ? UseSteamGrid : UseWikidata).Focus();
    }

    private void HideLookup()
    {
        if (!LookupOpen) return;
        LookupPanel.Visibility = Visibility.Collapsed;
        ProjectBar.IsEnabled = Sidebar.IsEnabled = activeOperation == null;
        Results.IsEnabled = Back.IsEnabled = activeOperation == null;
    }

    private void ProviderChanged(object sender, RoutedEventArgs e)
    {
        // The initial selection is applied while the window is still loading.
        if (editor != null) ResetLookup();
    }

    private void ResetLookup()
    {
        LookupNotice.Visibility = LookupProgressPanel.Visibility = Visibility.Collapsed;
        StartLookup.Content = "Start _lookup";
        UpdateLookupScope();
    }

    private int UpdateLookupScope()
    {
        bool grids = Provider == DetailsProvider.SteamGridDb;
        KeySetup.Visibility = grids ? Visibility.Visible : Visibility.Collapsed;
        NamesNote.Visibility = Provider == DetailsProvider.Wikidata ? Visibility.Visible : Visibility.Collapsed;
        SteamNote.Visibility = Provider == DetailsProvider.Steam ? Visibility.Visible : Visibility.Collapsed;
        var requests = DetailRequest.Missing(editor!.Entries, Provider);
        int names = requests.Count(r => r.NeedTitle);
        int covers = requests.Count(r => r.NeedCover);
        StartLookup.IsEnabled = requests.Length != 0;
        string wanted = Provider == DetailsProvider.Wikidata ? Quantity(names, "name")
            : $"{Quantity(names, "name")} and {Quantity(covers, "cover")}";
        LookupScope.Text = requests.Length != 0
            ? $"Missing {wanted}. {ProviderName} is a third-party service. It will receive " +
                Quantity(requests.Length, "Steam AppID") + (grids ? " and your API key." : ".") +
                " This includes hidden and skipped entries. No playtime, session counts or Replay link are sent."
            : Provider == DetailsProvider.Wikidata ? "Every entry already has a name. Wikidata has no covers to add."
            : editor.Entries.Any(e => e.Cover == null) ? $"Limit of {Cover.MaxPerCollection} covers reached. Remove one to look up another."
            : "Every entry already has a name and cover.";
        return requests.Length;
    }

    private void OpenKeyPageClick(object sender, RoutedEventArgs e)
    {
        if (activeOperation != null) return;
        try
        {
            launchBrowser(KeyPage);
        }
        catch (Win32Exception)
        {
            SetLookupNotice("Windows could not open your browser. Go to steamgriddb.com, then Preferences and API.", NoticeKind.Warning);
        }
    }

    private void CloseLookupClick(object sender, RoutedEventArgs e)
    {
        if (activeOperation == null)
        {
            HideLookup();
            FindDetails.Focus();
            return;
        }
        activeOperation.Cancel();
        CloseLookup.IsEnabled = false;
        LookupProgressText.Text = "Cancelling…";
    }

    private async void StartLookupClick(object sender, RoutedEventArgs e)
    {
        if (editor is not { } current || activeOperation != null || !LookupOpen) return;
        var provider = Provider;
        string? key = provider == DetailsProvider.SteamGridDb ? ApiKey.Password.Trim() : null;
        if (key is "")
        {
            SetLookupNotice("Paste your SteamGridDB API key first, or choose Wikidata for names without a key.", NoticeKind.Warning);
            ApiKey.Focus();
            return;
        }
        // Build the list again on each retry, so filled entries are not requested twice.
        var requests = DetailRequest.Missing(current.Entries, provider);
        if (requests.Length == 0) return;

        using var cancellation = new CancellationTokenSource();
        activeOperation = cancellation;
        SetLookupBusy(true);
        ShowProgress(new(0, requests.Length));
        var progress = new Progress<LookupProgress>(value =>
        {
            if (activeOperation == cancellation && !cancellation.IsCancellationRequested) ShowProgress(value);
        });
        LookupReport? report = null;
        try
        {
            report = await RequestAsync(requests, provider, key, progress, cancellation.Token);
            cancellation.Token.ThrowIfCancellationRequested();
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            report = null;
        }
        finally
        {
            activeOperation = null;
            SetLookupBusy(false);
        }
        if (editor != current || !LookupOpen || Session?.Status == Infrastructure.Data.ProjectStatus.Failed) return;
        if (report == null)
            SetLookupNotice("Lookup cancelled. Nothing was changed.", NoticeKind.Info);
        else
            ApplyLookup(current, requests, report);
    }

    private async Task<LookupReport> RequestAsync(DetailRequest[] requests, DetailsProvider provider, string? key,
        IProgress<LookupProgress> progress, CancellationToken token)
    {
        try
        {
            return await Task.Run(() => online.FindAsync(requests, provider, key, progress, token), token);
        }
        catch (Exception)
        {
            token.ThrowIfCancellationRequested();
            // A provider fault must not end the app and lose the unsaved review.
            // Show only fixed text, since exceptions can quote addresses or replies.
            return new([], LookupIssue.InvalidResponse, requests.Length);
        }
    }

    private void ApplyLookup(CollectionEditor current, DetailRequest[] requests, LookupReport report)
    {
        var before = CountDetails(current.Entries);
        // Apply exactly the fields disclosed before starting, even if a service
        // returned extra details. Ambiguous IDs remain unresolved.
        var scope = requests.ToDictionary(request => request.AppId);
        var allowed = report.Results.Where(item => scope.ContainsKey(item.AppId))
            .GroupBy(item => item.AppId).Where(group => group.Count() == 1)
            .Select(group =>
            {
                var item = group.Single();
                var request = scope[group.Key];
                return new GameDetails(group.Key, request.NeedTitle ? item.Title : null,
                    request.NeedCover ? item.Cover : null);
            });
        Results.IsEnabled = true;
        try { ApplyEdit(target => target.FillMissing(allowed)); }
        finally { Results.IsEnabled = false; }
        var after = CountDetails(current.Entries);
        int names = after.Names - before.Names, covers = after.Covers - before.Covers;
        string added = names + covers == 0 ? "Nothing new was added."
            : covers == 0 ? $"Added {Quantity(names, "name")}."
            : names == 0 ? $"Added {Quantity(covers, "cover")}."
            : $"Added {Quantity(names, "name")} and {Quantity(covers, "cover")}.";

        int remaining = UpdateLookupScope();
        if (remaining == 0)
        {
            HideLookup();
            DetailStatus.Text = added;
            FindDetails.Focus();
            return;
        }
        StartLookup.Content = "_Try again";
        string left = remaining == 1 ? "1 entry still needs details." : $"{remaining} entries still need details.";
        SetLookupNotice($"{added} {left} {Explain(report.Issue)}",
            report.Issue is LookupIssue.None or LookupIssue.Missing ? NoticeKind.Info : NoticeKind.Warning);
        if (report.Issue == LookupIssue.InvalidKey)
        {
            ApiKey.Focus();
            ApiKey.SelectAll();
        }
    }

    private string Explain(LookupIssue reason) => reason switch
    {
        LookupIssue.InvalidKey => "SteamGridDB did not accept this key. Copy it again from Preferences, API.",
        LookupIssue.RateLimited => $"{ProviderName} is limiting requests. Wait a few minutes and try again.",
        LookupIssue.Network => $"Could not reach {ProviderName}. Check your connection and try again.",
        LookupIssue.InvalidResponse => $"{ProviderName} sent a reply this app could not read. Try again later.",
        LookupIssue.InvalidImage => "Some covers could not be used. Try again or choose your own with + in the list.",
        LookupIssue.Limit => "This lookup reached its limit. Try again to continue with the rest.",
        _ when Provider == DetailsProvider.Steam => "Steam has no usable match for the rest. Try SteamGridDB, Wikidata or your own files.",
        _ => $"{ProviderName} has no match for them. Close this panel to type a name or choose a cover with +."
    };

    private void ShowProgress(LookupProgress value)
    {
        LookupProgressBar.Maximum = Math.Max(1, value.Total);
        LookupProgressBar.Value = value.Completed;
        LookupProgressText.Text = $"Checked {value.Completed} of {value.Total} on {ProviderName}…";
    }

    private void SetLookupBusy(bool busy)
    {
        SetBusy(busy);
        LookupSetup.IsEnabled = StartLookup.IsEnabled = SteamFolder.IsEnabled = !busy;
        CloseLookup.IsEnabled = true;
        CloseLookup.Content = busy ? "_Cancel lookup" : "Close";
        LookupProgressPanel.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        if (busy)
        {
            LookupNotice.Visibility = Visibility.Collapsed;
            CloseLookup.Focus();
        }
    }

    private void SetLookupNotice(string text, NoticeKind kind)
    {
        var (surface, ink) = NoticeColors(kind);
        LookupNotice.SetResourceReference(BackgroundProperty, surface);
        LookupStatus.SetResourceReference(ForegroundProperty, ink);
        LookupNotice.Visibility = Visibility.Visible;
        LookupStatus.Text = text;
    }
}
