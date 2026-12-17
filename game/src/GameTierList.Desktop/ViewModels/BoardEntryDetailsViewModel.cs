using GameTierList.Application.Session;
using CommunityToolkit.Mvvm.Input;

namespace GameTierList.Desktop.ViewModels;

public sealed partial class BoardEntryDetailsViewModel
{
    private readonly BoardViewModel _board;
    public BoardEntryViewModel Entry { get; }
    public string Summary { get; }
    public string Devices { get; }
    public string Source { get; }
    public BoardEntryDetailsViewModel(BoardViewModel board, BoardEntryViewModel entry, ProjectState state)
    {
        _board = board;
        Entry = entry;
        var collection = state.Collection(board.Collection);
        var row = state.Observation(collection.Entry(entry.Item).AcceptedOccurrence);
        Summary = row.Years.IsDefaultOrEmpty ? row.Description :
            string.Join(Environment.NewLine, row.Years.Select(y => $"{y.Label}   ·   {y.Detail}"));
        Devices = row.Devices;
        Source = entry.Item.SteamId is { } id ? $"{collection.Name}   ·   Steam AppID {id}" : $"{collection.Name}   ·   Local game";
        if (row.Product != null) Source = $"{collection.Name}   ·   {row.Product}" +
            (entry.Item.SteamId is { } app ? $"   ·   Steam AppID {app}" : "");
    }

    [RelayCommand]
    private void Duplicate() => _board.DuplicateEntry(Entry.Item);
    [RelayCommand]
    private void RemoveCopy() => _board.RemoveDuplicateEntry(Entry.Key);
}
