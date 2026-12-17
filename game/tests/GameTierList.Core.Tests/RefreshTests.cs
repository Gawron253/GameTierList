using static GameTierList.Core.Tests.TestData;

namespace GameTierList.Core.Tests;

public sealed class RefreshTests
{
    [Theory]
    [InlineData(false, 2, 2, false)]
    [InlineData(true, 2, 2, false)]
    [InlineData(false, 2, 3, true)]
    [InlineData(true, 2, 3, true)]
    [InlineData(true, null, 0, true)]
    [InlineData(false, 0, null, true)]
    public void ComparePlayByAppId(bool swap, int? before, int? after, bool changed)
    {
        static SourceSnapshot Snapshot(bool reverse, int? sessions) =>
            new(SnapshotId.New(), new(2026), [.. (reverse ? new[] { B, A } : [A, B]).Select((id, i) =>
                new SourceOccurrence(new ReplayGame(i, id.SteamId!.Value, false, false, 5000, id == A ? sessions : 7), Name(id), true))],
                2, false, false);

        var initial = Snapshot(false, before);
        var collection = CollectionOperations.Create(CollectionId.New(), "Test", initial);
        var review = CollectionOperations.PreviewRefresh(collection, Snapshot(swap, after), initial.Occurrence);
        Assert.Equal(swap, review.SourceOrderDiffers);
        Assert.Empty(review.TitleChanges);
        Assert.Empty(review.Added);
        Assert.Empty(review.NewlyMissing);
        Assert.Equal<GameId>(changed ? [A] : [], review.StatisticChanges);
    }
}
