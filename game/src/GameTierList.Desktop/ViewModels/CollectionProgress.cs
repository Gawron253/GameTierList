using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GameTierList.Application.Session;
using GameTierList.Core;

namespace GameTierList.Desktop.ViewModels;

public sealed partial class CollectionViewModel
{
    [ObservableProperty] private string _newGameTitle = "";
    [ObservableProperty] private string _newAppId = "";
    [ObservableProperty] private string _addMessage = "";
    public bool IsManual { get; }
    public bool IsReplay { get; }
    public IReadOnlyList<GameStatus> StatusOptions { get; } = Enum.GetValues<GameStatus>();
    public IReadOnlyList<FilterOption> ProgressOptions { get; } =
        [new("*", "Any status"), .. Enum.GetValues<GameStatus>().Select(x => new FilterOption(x.ToString(), x.ToString()))];
    private string _progressFilter = FilterOption.AnyValue;
    public string ProgressFilter { get => _progressFilter; set => SetDetailFilter(ref _progressFilter, value); }
    [ObservableProperty] private bool _replayingOnly;
    [ObservableProperty] private bool _perfectOnly;
    partial void OnReplayingOnlyChanged(bool value) => OnDetailFiltersChanged();
    partial void OnPerfectOnlyChanged(bool value) => OnDetailFiltersChanged();

    [RelayCommand]
    private void AddGame()
    {
        if (!IsManual || _project.EditsSuspended) return;
        AddMessage = "";
        var title = NewGameTitle.Trim();
        var input = NewAppId.Trim();
        if ((title.Length == 0 && input.Length == 0) || title.Length > 0 && !CollectionSnapshot.IsValidTitle(title))
        {
            AddMessage = "Enter a game title or Steam AppID.";
            return;
        }
        var state = _project.Session.Current;
        var collection = state.Collection(Id);
        var game = GameId.NewLocal();
        var sameTitle = title.Length > 0 && collection.Entries.Any(e =>
            state.ResolveTitle(collection, e).Text.Equals(title, StringComparison.OrdinalIgnoreCase));
        if (input.Length > 0)
        {
            if (!uint.TryParse(input, NumberStyles.None, CultureInfo.InvariantCulture, out uint appId) || appId == 0)
            {
                AddMessage = "Enter a positive Steam AppID or leave it blank.";
                return;
            }
            game = new GameId(appId);
            if (collection.IndexOf(game) >= 0)
            {
                AddMessage = "That Steam AppID is already in this collection.";
                return;
            }
            var matches = state.Collections.Values.Where(c => c.IndexOf(game) >= 0)
                .Select(c => state.ResolveTitle(c, c.Entry(game)).Text).Distinct().Take(3).ToArray();
            string note = matches.Length > 0 ? $"Other collections list it as {string.Join(", ", matches)}." :
                "No online check will be made. Verify this number in Steam.";
            if (_project.App.Dialogs?.Confirm("Confirm Steam identity",
                $"Add {(title.Length > 0 ? title : "this game")} as Steam AppID {appId}? {note}" +
                (sameTitle ? " The existing game with this title will remain separate." : "")) != true) return;
        }
        else if (sameTitle && _project.App.Dialogs?.Confirm("Same title",
            $"Add another game named {title}? Both will keep separate identities.") != true) return;

        if (_project.Execute("Add game", s => s.AddManual(Id, game, title.Length == 0 ? null : title)) is SessionResult.Accepted)
        {
            NewGameTitle = NewAppId = "";
            Refresh(_project.Session.Current);
            var row = Entries.Single(x => x.Item == game);
            if (View.Contains(row))
            {
                SelectedEntry = row;
                EntryMoved?.Invoke(this, row);
            }
            else AddMessage = "Added. Clear filters to see this game.";
        }
        else AddMessage = _project.Status;
    }

    internal void UpdateProgress(GameId item, GameStatus status, bool replaying, bool perfect)
    {
        if (_updating || _project.EditsSuspended) return;
        Edit("Change game status", collection =>
        {
            var entry = collection.Entry(item) with { Status = status, Replaying = replaying, Perfect = perfect };
            return collection.WithEntries(collection.Entries.SetItem(collection.IndexOf(item), entry));
        });
    }
}
