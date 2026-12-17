using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GameTierList.Core;

namespace GameTierList.Desktop.ViewModels;

public sealed partial class CollectionViewModel
{
    // A lookup can filter the edited row out of the list. Keep the editor anchored
    // to that game until Apply, Cancel or navigation away from the collection.
    private CollectionEntry? _infoTarget;
    public EntryViewModel? InfoEntry { get; private set; }
    [ObservableProperty] private bool _infoOpen;
    [ObservableProperty] private string _genres = "";
    [ObservableProperty] private string _engine = "";
    [ObservableProperty] private Support _hdr;
    [ObservableProperty] private Support _ultrawide;
    [ObservableProperty] private string _infoMessage = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanReadStore))]
    private StoreOverview? _overview;
    public bool HasSteamPage => _infoTarget?.Item.SteamId != null;
    public bool CanReadStore => HasSteamPage &&
        (Overview?.Description == null || Overview.Developers == null || Overview.SteamRelease == null);
    public Support[] SupportChoices { get; } = Enum.GetValues<Support>();
    public string NotesLabel => _infoTarget?.Info?.Notes is { } notes ? $"My notes   ·   {notes.Edited:yyyy-MM-dd}" : "My notes";

    [RelayCommand]
    private void ShowInfo()
    {
        if (SelectedEntry == null || InfoOpen) return;
        _infoTarget = _project.Session.Current.Collection(Id).Entry(SelectedEntry.Item);
        InfoEntry = SelectedEntry;
        OnPropertyChanged(nameof(InfoEntry));
        Overview = _infoTarget.Info?.Store;
        var notes = _infoTarget.Info?.Notes;
        Genres = notes?.Genres ?? "";
        Engine = notes?.Engine ?? "";
        Hdr = notes?.Hdr ?? Support.Unknown;
        Ultrawide = notes?.Ultrawide ?? Support.Unknown;
        OnPropertyChanged(nameof(HasSteamPage));
        OnPropertyChanged(nameof(CanReadStore));
        OnPropertyChanged(nameof(NotesLabel));
        InfoMessage = CanReadStore ? $"Lookup sends only AppID {_infoTarget.Item.SteamId} to Steam. Apply to keep the result." : "";
        InfoOpen = true;
    }

    [RelayCommand]
    private void VisitGame(string site)
    {
        if (_infoTarget?.Item.SteamId is not uint id) return;
        var url = site switch
        {
            "store" => $"https://store.steampowered.com/app/{id}/",
            "db" => $"https://steamdb.info/app/{id}/",
            "wiki" => $"https://pcgamingwiki.com/api/appid.php?appid={id}",
            _ => null
        };
        if (url != null && _project.App.Dialogs?.OpenGameLink(new Uri(url)) != true)
            InfoMessage = "Could not open your browser.";
    }

    [RelayCommand]
    private async Task ReadStoreAsync(CancellationToken token)
    {
        var target = _infoTarget;
        if (!CanReadStore || target?.Item.SteamId is not uint id) return;
        if (_project.IsFetchingDetails) { InfoMessage = "Another lookup is running."; return; }
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(_project.Lifetime, token);
        _project.IsFetchingDetails = true;
        InfoMessage = "Reading Steam Store…";
        try
        {
            var result = await _project.App.Details.OverviewAsync(id, linked.Token);
            if (linked.IsCancellationRequested || target != _infoTarget) return;
            bool staged = Overview != target.Info?.Store;
            if (result == null)
            {
                InfoMessage = staged ? "No new results. Apply to keep the earlier details." :
                    "No verified details returned. Try again later.";
                return;
            }
            var merged = new StoreOverview(Overview?.Description ?? result.Description,
                Overview?.Developers ?? result.Developers, Overview?.SteamRelease ?? result.SteamRelease, result.Retrieved);
            if (Overview is { } saved && saved == (merged with { Retrieved = saved.Retrieved }))
            {
                InfoMessage = staged ? "No additional details returned. Apply to keep the earlier details." :
                    "No additional details returned. Your saved information is unchanged.";
                return;
            }
            Overview = merged;
            InfoMessage = "Apply to keep this information offline.";
        }
        catch (OperationCanceledException) when (linked.IsCancellationRequested) { }
        finally { _project.IsFetchingDetails = false; }
    }

    [RelayCommand]
    private void CloseInfo()
    {
        ReadStoreCommand.Cancel();
        InfoOpen = false;
        _infoTarget = null;
        InfoEntry = null;
        OnPropertyChanged(nameof(InfoEntry));
    }

    [RelayCommand]
    private void ApplyInfo()
    {
        if (_infoTarget is not { } target || _project.EditsSuspended) return;
        var collection = _project.Session.Current.Collection(Id);
        var index = collection.IndexOf(target.Item);
        if (index < 0 || collection.Entries[index].Info != target.Info ||
            collection.Entries[index].AcceptedOccurrence != target.AcceptedOccurrence)
        {
            InfoMessage = "The game changed. Close and reopen its details.";
            return;
        }
        string? Clean(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        var prior = target.Info?.Notes;
        TechnicalNotes? notes = new(Clean(Genres), Clean(Engine), Hdr, Ultrawide, prior?.Edited ?? default);
        if (notes.Genres == null && notes.Engine == null && Hdr == Support.Unknown && Ultrawide == Support.Unknown)
            notes = null;
        if (notes != null && notes != prior)
            notes = notes with { Edited = DateOnly.FromDateTime(DateTime.UtcNow) };
        if (notes?.Engine is { } engine && !StoreOverview.IsText(engine, 120) ||
            notes?.Genres is { } genres && !StoreOverview.IsText(genres, 120))
        {
            InfoMessage = "Use plain text up to 120 characters per field.";
            return;
        }
        GameInfo? info = notes == null && Overview == null ? null : new(Overview, notes);
        if (target.Info == info || Edit("Edit game details", c =>
            c.WithEntries(c.Entries.SetItem(index, c.Entries[index] with { Info = info })))) CloseInfo();
    }
}
