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
        Summary = row.Description;
        Devices = row.Devices;
        Source = $"{collection.Name}   ·   Steam AppID {entry.Item}";
    }

    [RelayCommand]
    private void Duplicate() => _board.DuplicateEntry(Entry.Item);
    [RelayCommand]
    private void RemoveCopy() => _board.RemoveDuplicateEntry(Entry.Key);
}
