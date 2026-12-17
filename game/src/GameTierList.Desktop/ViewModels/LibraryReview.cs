using System.IO;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GameTierList.Application.Session;
using GameTierList.Core;
using GameTierList.Infrastructure;

namespace GameTierList.Desktop.ViewModels;

public sealed partial class LibraryChoice(LibraryGame game, string? existing, Action update) : ObservableObject
{
    internal LibraryGame Game => game;
    public string Name => game.Title ?? $"Steam App {game.Item}";
    public string Identity => $"Steam AppID {game.Item}";
    public string? Match => existing == null ? null : $"Same AppID in project   ·   {existing}";
    [ObservableProperty] private bool _keep = true;
    partial void OnKeepChanged(bool value) => update();
}

public sealed partial class AcquisitionViewModel
{
    [ObservableProperty] private bool _reviewingLibrary;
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
            var known = new Dictionary<GameId, string>();
            foreach (var c in state.Collections.Values)
                foreach (var e in c.Entries)
                    if (e.Item.SteamId != null && !known.ContainsKey(e.Item))
                        known.Add(e.Item, state.ResolveTitle(c, e).Text);
            _store = file.Store;
            _rows = file.Games.Select(g => new LibraryChoice(g, known.GetValueOrDefault(g.Item), CountLibrary)).ToArray();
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
        int count = _rows.Count(r => r.Keep);
        CanImportLibrary = count > 0;
        LibrarySummary = _rows.Length == 0 ? "Up to 20,000 games   ·   16 MiB" :
            $"{count:N0} of {_rows.Length:N0} selected   ·   {VisibleLibrary.Count:N0} shown";
    }

    [RelayCommand]
    private void ImportLibrary()
    {
        if (!ReviewingLibrary || !CanImportLibrary || project.EditsSuspended) return;
        var id = CollectionId.New();
        var selected = _rows.Where(r => r.Keep).Select((r, n) =>
            new SourceOccurrence(r.Game.Item, n, null, r.Game.Title, true)).ToArray();
        if (project.Execute("Import library", s => s.ImportLibrary(id, LibraryName.Trim(), _store, selected)) is SessionResult.Accepted)
        {
            Begin(null);
            project.ShowCollection(id);
        }
        else LibraryNotice = project.Status;
    }
}
