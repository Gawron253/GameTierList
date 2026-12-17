using System.IO;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GameTierList.Application.Session;
using GameTierList.Core;
using GameTierList.Infrastructure;

namespace GameTierList.Desktop.ViewModels;

public sealed record EditionOption(GameId? Steam, string Label)
{
    public override string ToString() => Label;
}

public sealed partial class LibraryChoice(LibraryGame game, string? existing, EditionOption[] options, Action update) : ObservableObject
{
    internal LibraryGame Game => game;
    public string Name => game.Title ?? $"Steam App {game.Item}";
    public string Identity => game.Product ?? $"Steam AppID {game.Item}";
    public IReadOnlyList<EditionOption> Editions => options;
    public bool CanLink => options.Length > 1;
    private int _editionIndex;
    public int EditionIndex
    {
        get => _editionIndex;
        set
        {
            // Detaching or rebinding a ComboBox can clear selection. Only a real option changes the match.
            if (value >= 0 && value < Editions.Count && SetProperty(ref _editionIndex, value)) update();
        }
    }
    public GameId Chosen => EditionIndex > 0 && EditionIndex < options.Length && options[EditionIndex].Steam is { } id
        ? id : game.Item;
    public string? Match => existing == null ? null : $"Same AppID in project   ·   {existing}";
    [ObservableProperty] private bool _keep = true;
    partial void OnKeepChanged(bool value) => update();
}

public sealed partial class AcquisitionViewModel
{
    [ObservableProperty] private bool _reviewingLibrary;
    [ObservableProperty] private bool _showFileHelp;
    [ObservableProperty] private bool _reviewingProducts;
    public string Examples { get; } = """
        Steam   ·   Saved GetOwnedGames response
        {"response":{"games":[{"appid":1001,"name":"Moonlit Isles"}]}}
        GOG   ·   Product ID and title
        {"store":"GOG","games":[{"id":42,"title":"Moonlit Isles"}]}
        Epic   ·   Namespace, catalog item ID and title
        {"store":"Epic","games":[{"namespace":"isles","catalogItemId":"day","title":"Moonlit Isles"}]}
        """;
    [ObservableProperty] private string _libraryName = "";
    [ObservableProperty] private string _libraryNotice = "";
    [ObservableProperty] private string _librarySummary = "";
    [ObservableProperty] private string _librarySearch = "";
    [ObservableProperty] private IReadOnlyList<LibraryChoice> _visibleLibrary = [];
    [ObservableProperty] private bool _canImportLibrary;
    private LibraryStore _store;
    private LibraryChoice[] _rows = [];

    [RelayCommand]
    private void PickLibrary()
    {
        if (Updating || IsFetching || HasPreview) return;
        ReviewingLibrary = true;
    }

    [RelayCommand]
    private void CloseLibrary()
    {
        ReadLibraryCommand.Cancel();
        ReviewingLibrary = false;
        ResetLibrary();
    }

    private void ResetLibrary()
    {
        ShowFileHelp = ReviewingProducts = false;
        _rows = [];
        LibraryName = LibrarySearch = LibraryNotice = "";
        FilterLibrary();
    }

    [RelayCommand]
    private async Task ReadLibraryAsync(CancellationToken token)
    {
        if (!ReviewingLibrary || project.App.Dialogs?.ChooseOpenFile("Choose a library", "Library JSON|*.json") is not { } path)
            return;
        ResetLibrary();
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(project.Lifetime, token);
        LibraryNotice = "Reading library…";
        try
        {
            var file = await LibraryFile.ReadAsync(path, linked.Token);
            linked.Token.ThrowIfCancellationRequested();
            var state = project.Session.Current;
            _store = file.Store;
            ReviewingProducts = _store != LibraryStore.Steam;
            var known = SteamTitles(state);
            var candidates = ReviewingProducts
                ? known.ToLookup(pair => pair.Value, pair => pair.Key, StringComparer.OrdinalIgnoreCase) : null;
            var options = new Dictionary<string, EditionOption[]>(StringComparer.OrdinalIgnoreCase);
            EditionOption[] Suggestions(string? title)
            {
                if (title == null || candidates == null || !candidates.Contains(title)) return [];
                if (!options.TryGetValue(title, out var matches))
                    options[title] = matches = [new(null, "Keep separate"),
                        .. candidates[title].Distinct().OrderBy(id => id.SteamId)
                            .Select(id => new EditionOption(id, $"Link Steam · {id}"))];
                return matches;
            }
            var byId = known.DistinctBy(x => x.Key).ToDictionary();
            _rows = file.Games.Select(g => new LibraryChoice(g, byId.GetValueOrDefault(g.Item),
                Suggestions(g.Title), CountLibrary)).ToArray();
            LibraryName = $"{file.Store} library";
            LibraryNotice = "";
            FilterLibrary();
        }
        catch (OperationCanceledException) when (linked.IsCancellationRequested) { }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or InvalidOperationException)
        {
            if (!linked.IsCancellationRequested)
                LibraryNotice = "Cannot read this library. Check format, visibility, game count and duplicate IDs.";
        }
    }

    private static IEnumerable<KeyValuePair<GameId, string>> SteamTitles(ProjectState state)
    {
        foreach (var collectionId in state.CollectionOrder)
        {
            var c = state.Collection(collectionId);
            foreach (var e in c.Entries)
                if (e.Item.SteamId != null)
                    yield return new(e.Item, state.ResolveTitle(c, e).Text);
        }
    }

    partial void OnLibrarySearchChanged(string value) => FilterLibrary();
    private void FilterLibrary()
    {
        var query = LibrarySearch.Trim();
        VisibleLibrary = query.Length == 0 ? _rows : _rows.Where(r =>
            r.Name.Contains(query, StringComparison.OrdinalIgnoreCase) || r.Identity.Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray();
        CountLibrary();
    }

    private void CountLibrary()
    {
        if (_rows.Length > 0) LibraryNotice = "";
        int count = _rows.Count(r => r.Keep);
        var links = ReviewingProducts ? _rows.Count(r => r.Keep && r.Chosen.SteamId.HasValue) : 0;
        CanImportLibrary = count > 0;
        LibrarySummary = _rows.Length == 0 ? "Up to 20,000 games   ·   16 MiB" :
            $"{count:N0} of {_rows.Length:N0} selected   ·   {VisibleLibrary.Count:N0} shown" +
            (ReviewingProducts ? $"   ·   {links} linked" : "");
    }

    [RelayCommand]
    private void ImportLibrary()
    {
        if (!ReviewingLibrary || !CanImportLibrary || project.EditsSuspended) return;
        var id = CollectionId.New();
        var kept = _rows.Where(r => r.Keep).ToArray();
        if (kept.DistinctBy(r => r.Chosen).Count() != kept.Length)
        {
            LibraryNotice = "Two editions use the same Steam AppID. Keep at least one separate.";
            return;
        }
        if (ReviewingProducts)
        {
            var current = SteamTitles(project.Session.Current).ToLookup(p => p.Key, p => p.Value);
            if (kept.Any(r => r.Chosen.SteamId != null &&
                !current[r.Chosen].Contains(r.Name, StringComparer.OrdinalIgnoreCase)))
            {
                LibraryNotice = "A linked game changed. Keep it separate or reload the file.";
                return;
            }
        }
        var selected = kept.Select((r, n) =>
            new SourceOccurrence(r.Chosen, n, null, r.Game.Title, true, Product: r.Game.Product)).ToArray();
        if (project.Execute("Import library", s => s.ImportLibrary(id, LibraryName.Trim(), _store, selected)) is SessionResult.Accepted)
        {
            Begin(null);
            project.ShowCollection(id);
        }
        else LibraryNotice = project.Status;
    }
}
