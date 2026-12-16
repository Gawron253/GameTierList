using GameTierList.Core;
using GameTierList.Infrastructure.Data;
using Microsoft.Data.Sqlite;
using Xunit;

namespace GameTierList.Infrastructure.Tests;

public sealed class CollectionStoreTests : IDisposable
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("gtl-");
    private string PathName => Path.Combine(folder.FullName, "year.gamerank");
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private const string Annual = """
        {"year":2026,"games":[{"appid":41,"played_controller":false}],"game_summary":[
          {"appid":41,"demo":false,"playtest":false,"total_sessions":0,"total_playtime_percentagex100":1250,
           "played_controller":true,"played_vr":false,"played_deck":null},
          {"appid":7,"demo":true,"playtest":false,"played_deck":true,"total_playtime_percentagex100":0},
          {"appid":19,"demo":true,"playtest":true,"played_controller":false,"played_vr":true,"played_deck":false},
          {"appid":3,"playtest":false,"total_sessions":6},
          {"appid":4294967295,"demo":false,"playtest":false}
        ]}
        """;

    private static CollectionSnapshot Draft(int? count = 2, bool manual = false)
    {
        var preview = Assert.IsType<ReplayPreview>(ReplayParser.Parse(Annual, count)) with { IsManualCountOnly = manual };
        return CollectionSnapshot.FromPreview(preview);
    }

    private static CollectionSnapshot Reviewed()
    {
        var draft = Draft();
        return draft with
        {
            Entries = [.. draft.Entries.Select((e, i) => e with
            {
                Included = i is 0 or 1 or 3,
                TitleOverride = i is 0 or 3 ? "Echo '雪'" : null
            })]
        };
    }

    [Fact]
    public void AnnualFactsAndDefaultDecisionsAreIndependent()
    {
        var draft = Draft();
        Assert.Equal<bool?>([true, false, false, null, true], draft.Entries.Select(e => e.Included));
        Assert.Equal("Steam App 41", draft.Entries[0].Title);
        Assert.Equal<ReplayGame>([
            new(0, 41, false, false, 1250, 0, true, false, null),
            new(1, 7, true, false, 0, null, null, null, true),
            new(2, 19, true, true, null, null, false, true, false),
            new(3, 3, null, false, null, 6),
            new(4, uint.MaxValue, false, false, null, null)
        ], draft.Entries.Select(e => e.Observation));
        Assert.Throws<InvalidDataException>(() => new CollectionStore().SaveNew(PathName, draft, Token));
        Assert.Empty(folder.GetFiles());
    }

    [Theory]
    [InlineData("played_controller")]
    [InlineData("played_vr")]
    [InlineData("played_deck")]
    public void DeviceFlagsRequireBooleanOrNull(string field)
    {
        var json = $$"""{"year":2026,"game_summary":[{"appid":4,"{{field}}":1}]}""";
        Assert.Equal(new ReplayFailure(ReplayError.InvalidFlag, 0), ReplayParser.Parse(json));
    }

    [Theory]
    [InlineData(3, false)]
    [InlineData(null, false)]
    [InlineData(2, true)]
    [InlineData(1, true)]
    public void UnverifiedOrMismatchedCountRequiresRecordedReview(int? count, bool manual)
    {
        var draft = Draft(count, manual) with { Entries = Reviewed().Entries };
        var store = new CollectionStore();
        Assert.Throws<InvalidDataException>(() => store.SaveNew(PathName, draft, Token));
        Assert.False(File.Exists(PathName));
        store.SaveNew(PathName, draft with { CountReviewed = true }, Token);
        var opened = CollectionStore.Open(PathName, Token);
        Assert.Equal(count, opened.GamesPlayed);
        Assert.Equal(manual, opened.IsManualCountOnly);
        Assert.True(opened.CountReviewed);
    }

    [Fact]
    public void InvalidChoicesAndDuplicateIdentitiesCannotPublish()
    {
        var source = Reviewed();
        var first = source.Entries[0];
        var second = source.Entries[1];
        var store = new CollectionStore();
        foreach (var invalid in new[]
        {
            first with { TitleOverride = " " },
            first with { TitleOverride = new string('a', CollectionSnapshot.TitleLimit + 1) },
            first with { TitleOverride = "https://example.invalid/" },
            first with { Included = null },
            first with { GameId = second.GameId },
            first with { Observation = first.Observation with { AppId = second.Observation.AppId } },
            first with { Observation = first.Observation with { SourceOrdinal = second.Observation.SourceOrdinal } }
        })
        {
            var changed = source with { Entries = source.Entries.SetItem(0, invalid) };
            Assert.Throws<InvalidDataException>(() => store.SaveNew(PathName, changed, Token));
        }
        var empty = source with { Entries = [.. source.Entries.Select(e => e with { Included = false })] };
        Assert.Throws<InvalidDataException>(() => store.SaveNew(PathName, empty, Token));
        Assert.Empty(folder.GetFiles());
    }

    [Fact]
    public void CancelledOpenAndMissingFileCannotCreateOrChangeProject()
    {
        Assert.Throws<SqliteException>(() => CollectionStore.Open(PathName, Token));
        Assert.Empty(folder.GetFiles());
        var source = Reviewed();
        new CollectionStore().SaveNew(PathName, source, Token);
        Assert.Throws<OperationCanceledException>(() => CollectionStore.Open(PathName, new CancellationToken(true)));
        Assert.Equal<CollectionEntry>(source.Entries, CollectionStore.Open(PathName, Token).Entries);
    }

    [Fact]
    public void CloseAndReopenPreservesEveryFieldAndIndependentPositions()
    {
        var source = Reviewed();
        var ordered = source with { Entries = [.. source.Entries.Reverse()] };
        new CollectionStore().SaveNew(PathName, ordered, Token);
        Assert.Single(folder.GetFiles());
        var reopened = CollectionStore.Open(PathName, Token);
        Assert.Equal(2026, reopened.Year);
        Assert.Equal(2, reopened.GamesPlayed);
        Assert.False(reopened.IsManualCountOnly);
        Assert.False(reopened.CountReviewed);
        Assert.Equal<CollectionEntry>(ordered.Entries, reopened.Entries);
        Assert.Equal<ReplayGame>(source.Entries.Select(e => e.Observation), reopened.Entries
            .Select(e => e.Observation).OrderBy(g => g.SourceOrdinal));
        Assert.Equal<uint>([3, 7, 41], reopened.Entries.Where(e => e.Included == true).Select(e => e.Observation.AppId));
        Assert.Equal(5, reopened.Entries.Select(e => e.GameId).Distinct().Count());
        Assert.DoesNotContain(reopened.Entries, e => e.GameId == Guid.Empty);
        File.Delete(PathName);
        Assert.Empty(folder.GetFiles());
    }

    [Fact]
    public void ExistingDestinationAndRacingWriterAreNeverReplaced()
    {
        var original = Reviewed();
        var second = Reviewed();
        var store = new CollectionStore();
        var racing = new CollectionStore(beforePublish: () => store.SaveNew(PathName, original, Token));
        Assert.Throws<IOException>(() => racing.SaveNew(PathName, second, Token));
        Assert.Throws<IOException>(() => store.SaveNew(PathName, second, Token));
        Assert.Equal<CollectionEntry>(original.Entries, CollectionStore.Open(PathName, Token).Entries);
        Assert.Single(folder.GetFiles());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CancellationBeforeOrAfterCommitLeavesNoPublishedFile(bool committed)
    {
        using var cts = new CancellationTokenSource();
        var store = committed ? new CollectionStore(beforePublish: cts.Cancel)
            : new CollectionStore(beforeCommit: (_, _) => cts.Cancel());
        Assert.Throws<OperationCanceledException>(() => store.SaveNew(PathName, Reviewed(), cts.Token));
        Assert.Empty(folder.GetFiles());
        Assert.Throws<OperationCanceledException>(() => store.SaveNew(PathName, Reviewed(), cts.Token));
        Assert.Empty(folder.GetFiles());
    }

    [Fact]
    public void SqliteFailureRollsBackAndRetryPublishesSameIdentities()
    {
        var draft = Reviewed();
        bool fail = true;
        var store = new CollectionStore(beforeCommit: (connection, transaction) =>
        {
            Assert.False(File.Exists(PathName));
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "SELECT COUNT(*) FROM choices";
            Assert.Equal(5L, command.ExecuteScalar());
            if (!fail) return;
            command.CommandText = "INSERT INTO choices SELECT * FROM choices";
            command.ExecuteNonQuery();
        });
        Assert.Throws<SqliteException>(() => store.SaveNew(PathName, draft, Token));
        Assert.Empty(folder.GetFiles());
        fail = false;
        store.SaveNew(PathName, draft, Token);
        Assert.Equal<CollectionEntry>(draft.Entries, CollectionStore.Open(PathName, Token).Entries);
    }

    [Theory]
    [InlineData("PRAGMA user_version=9")]
    [InlineData("PRAGMA application_id=0")]
    [InlineData("DELETE FROM choices WHERE position=1")]
    [InlineData("UPDATE observations SET ordinal=90 WHERE ordinal=0")]
    [InlineData("UPDATE choices SET position=90 WHERE position=0")]
    [InlineData("UPDATE annual SET games_played=50")]
    public void InvalidProjectIsRejectedWithoutWriting(string change)
    {
        var store = new CollectionStore();
        store.SaveNew(PathName, Reviewed(), Token);
        using (var db = new SqliteConnection($"Data Source={PathName};Pooling=False"))
        {
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = change;
            command.ExecuteNonQuery();
        }
        var original = File.ReadAllBytes(PathName);
        Assert.Throws<InvalidDataException>(() => CollectionStore.Open(PathName, Token));
        Assert.Equal(original, File.ReadAllBytes(PathName));
    }

    public void Dispose() => folder.Delete(true);
}
