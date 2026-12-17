using GameTierList.Core;
using GameTierList.Infrastructure.Data;
using Xunit;

namespace GameTierList.Infrastructure.Tests;

public sealed class CollectionEditorTests
{
    private static readonly CollectionFilter All = new("", true, true);
    private static readonly CollectionFilter Echo = new(" eCHO ", false, false);

    private static CollectionSnapshot Sample(int count = 7)
    {
        var annual = Enumerable.Range(0, count).Select(i => new ReplayGame(i, (uint)(901 + i),
            i == 3 ? null : i == 1, i == 4, i, i + 1, true, null, false));
        var source = CollectionSnapshot.FromPreview(new ReplayPreview(2026, annual, count - 3));
        return source with
        {
            Entries = [.. source.Entries.Select((entry, i) => entry with
            {
                TitleOverride = i == 2 ? "Other" : i % 2 == 0 ? "Echo" : "Echo volume II"
            })]
        };
    }

    private static uint[] Ids(CollectionEditor editor, CollectionFilter filter) =>
        [.. editor.Entries.Where(filter.MatchesAt).Select(e => e.Observation.AppId)];

    [Fact]
    public void GamesOnlyPreservesPendingDecisionsAndRestoresByIdentityAcrossMoves()
    {
        var source = Sample();
        var editor = new CollectionEditor(source);
        editor.Choose(source.Entries[1].GameId, true);
        editor.Choose(source.Entries[0].GameId, false);
        var before = editor.Entries.ToArray();
        editor.SetGamesOnly(true);
        Assert.True(editor.GamesOnly);
        Assert.Equal<bool?>([false, false, true, null, false, true, true], editor.Entries.Select(e => e.Included));
        Assert.Throws<InvalidDataException>(() => editor.Snapshot(true).ValidateForSave());
        editor.Undo();
        Assert.False(editor.GamesOnly);
        Assert.Equal<CollectionEntry>(before, editor.Entries);
        editor.Redo();
        editor.Choose(source.Entries[1].GameId, true);
        Assert.False(editor.Entries[1].Included);
        editor.Choose(source.Entries[3].GameId, false);
        editor.SetMatches(All, true);
        editor.Move(source.Entries[1].GameId, All, 1);
        editor.SetGamesOnly(false);
        Assert.True(editor.Entries[0].Included);
        Assert.Equal(before[1], editor.Entries[2]);
        Assert.False(editor.Entries[3].Included);
        Assert.False(editor.Entries[4].Included);
        editor.Undo();
        Assert.True(editor.GamesOnly);
        Assert.False(editor.Entries[2].Included);
    }

    [Fact]
    public void HeaderFiltersIntersectWithSearchAndBulkScope()
    {
        var editor = new CollectionEditor(Sample(130));
        var filter = All with
        {
            Query = "echo", Title = "VOLUME", AppId = "9", Sessions = ">=10", Share = "<=0,15%",
            Position = ">10", Inclusion = InclusionFilter.Included, Kind = GameKind.Game
        };
        Assert.Equal<uint>([912, 914, 916], Ids(editor, filter));
        editor.SetMatches(filter, false);
        Assert.Empty(Ids(editor, filter));
        Assert.Equal<uint>([912, 914, 916], Ids(editor, filter with { Inclusion = InclusionFilter.Skipped }));
        editor.Undo();
        Assert.False(editor.HasChanges);
        Assert.Equal<uint>([904], Ids(editor, All with { Inclusion = InclusionFilter.Pending }));
        var absent = new ReplayGame(0, 7, false, false, null, 0);
        Assert.True((All with { Sessions = "0", Share = "?" }).Matches(absent, "Game", true, 1));
        Assert.False((All with { Sessions = "?" }).Matches(absent, "Game", true, 1));
        Assert.False((All with { Share = "0" }).Matches(absent, "Game", true, 1));
    }

    [Fact]
    public void SearchCombinesCurrentTitleAndAppIdWithGroupFiltersWithoutEditing()
    {
        var editor = new CollectionEditor(Sample());
        Assert.Equal<uint>([901, 904, 906, 907], Ids(editor, Echo));
        Assert.Equal<uint>([901, 902, 904, 906, 907], Ids(editor, Echo with { ShowDemos = true }));
        Assert.Equal<uint>([901, 904, 905, 906, 907], Ids(editor, Echo with { ShowPlaytests = true }));
        Assert.Equal<uint>([903], Ids(editor, All with { Query = "903" }));
        Assert.Empty(Ids(editor, Echo with { Query = "902" }));
        Assert.False(editor.HasChanges);
        Assert.False(editor.CanUndo);
        editor.Rename(editor.Entries[2].GameId, "ECHO III");
        Assert.Equal<uint>([901, 903, 904, 906, 907], Ids(editor, Echo));
        Assert.Equal<uint>([903], Ids(editor, All with { Query = "903" }));
        Assert.Equal<uint>([901, 902, 903, 904, 905, 906, 907], Ids(editor, All));
    }

    [Fact]
    public void OneBulkStepTouchesEveryClassifiedMatchOnly()
    {
        var source = Sample(130);
        var editor = new CollectionEditor(source);
        editor.SetMatches(Echo, false);
        Assert.Equal<bool?>([false, false, true, null, false, false, false], editor.Entries.Take(7).Select(e => e.Included));
        Assert.All(editor.Entries.Skip(7), e => Assert.False(e.Included));
        editor.Undo();
        Assert.Equal<CollectionEntry>(source.Entries, editor.Entries);
        Assert.False(editor.CanUndo);
        Assert.False(editor.HasChanges);
        editor.Redo();
        editor.Choose(source.Entries[3].GameId, false);
        editor.SetMatches(All, true);
        Assert.False(editor.Entries[3].Included);
        Assert.All(editor.Entries.Where((_, i) => i != 3), e => Assert.True(e.Included));
        editor.Undo();
        Assert.False(editor.Entries[^1].Included);
        Assert.False(editor.Entries[3].Included);
        editor.Undo();
        Assert.Null(editor.Entries[3].Included);
    }

    [Fact]
    public void FilteredMovesSwapMatchingSlotsWithoutChangingSkippedOrHiddenFacts()
    {
        var source = Sample();
        var editor = new CollectionEditor(source);
        var id = source.Entries[0].GameId;
        editor.Choose(id, false);
        editor.Move(id, Echo, -1);
        editor.Move(source.Entries[1].GameId, Echo, 1);
        editor.Move(id, Echo, 1);
        Assert.Equal<uint>([904, 902, 903, 901, 905, 906, 907], Ids(editor, All));
        Assert.Equal<uint>([904, 901, 906, 907], Ids(editor, Echo));
        Assert.Equal(source.Entries[0] with { Included = false }, editor.Entries[3]);
        editor.Undo();
        Assert.Equal<uint>([901, 902, 903, 904, 905, 906, 907], Ids(editor, All));
        editor.Redo();
        Assert.Equal(id, editor.Entries[3].GameId);
        editor.Undo();
        editor.Undo();
        Assert.False(editor.CanUndo);
        Assert.False(editor.HasChanges);
    }

    [Fact]
    public void TitleTypingGroupsByEditAndNewChangesInvalidateRedo()
    {
        var source = Sample();
        var editor = new CollectionEditor(source);
        var id = source.Entries[0].GameId;
        editor.Rename(id, "A");
        editor.Rename(id, "ABC");
        editor.EndTitleEdit();
        editor.Rename(id, "DEF");
        editor.Undo();
        Assert.Equal("ABC", editor.Entries[0].Title);
        editor.Undo();
        Assert.False(editor.HasChanges);
        editor.Redo();
        Assert.Equal("ABC", editor.Entries[0].Title);
        editor.SetMatches(All with { Query = "absent" }, false);
        Assert.True(editor.CanRedo);
        editor.Choose(id, false);
        Assert.False(editor.CanRedo);
        editor.Redo();
        Assert.Equal("ABC", editor.Entries[0].Title);
        Assert.False(editor.Entries[0].Included);
    }

    [Fact]
    public void ReturningToOriginalTitleDropsTheEmptyStep()
    {
        var editor = new CollectionEditor(Sample());
        var first = editor.Entries[0];
        editor.Rename(first.GameId, "Different");
        editor.Rename(first.GameId, first.Title);
        Assert.False(editor.HasChanges);
        Assert.False(editor.CanUndo);
    }

    [Fact]
    public void SqliteKeepsCuratedOrderChoicesAndExactAnnualRowsAfterUndoRedo()
    {
        var source = Sample(130);
        var editor = new CollectionEditor(source);
        editor.SetMatches(Echo, false);
        editor.Choose(source.Entries[3].GameId, true);
        editor.Rename(source.Entries[2].GameId, "夏 🎮");
        editor.Move(source.Entries[0].GameId, Echo, 1);
        editor.Undo();
        editor.Redo();
        var snapshot = editor.Snapshot(false);
        var expected = source.Entries.Select((entry, i) => entry with
        {
            Included = i is 2 or 3,
            TitleOverride = i == 2 ? "夏 🎮" : entry.TitleOverride
        }).ToArray();
        (expected[0], expected[3]) = (expected[3], expected[0]);
        Assert.Equal<CollectionEntry>(expected, snapshot.Entries);
        string path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.gamerank");
        try
        {
            var token = TestContext.Current.CancellationToken;
            new CollectionStore().SaveNew(path, snapshot, token);
            var reopened = CollectionStore.Open(path, token);
            Assert.Equal<CollectionEntry>(expected, reopened.Entries);
            Assert.Equal(source.Year, reopened.Year);
            Assert.Equal(source.GamesPlayed, reopened.GamesPlayed);
            var next = new CollectionEditor(reopened);
            Assert.False(next.HasChanges);
            Assert.False(next.CanUndo);
            Assert.False(next.CanRedo);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
