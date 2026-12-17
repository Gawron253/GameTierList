using GameTierList.Core;
using GameTierList.Infrastructure.Data;
using Microsoft.Data.Sqlite;
using Xunit;

namespace GameTierList.Infrastructure.Tests;

public sealed class ProjectTests : IAsyncLifetime
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("gt-project-");
    private readonly List<ProjectSession> sessions = [];
    private Projects Library => new(root.FullName);
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private ProjectSession Track(ProjectSession session)
    {
        sessions.Add(session);
        return session;
    }

    private static CollectionSnapshot Sample(int year, int version = 1)
    {
        var row = new CollectionEntry(Guid.NewGuid(), new ReplayGame(1, 25, false, false, 0, year, true, null, false), true, "Edited 🎲");
        var skipped = new CollectionEntry(Guid.NewGuid(), new ReplayGame(0, 77, true, false, null, null), false, null);
        if (version > 1)
            skipped = skipped with { SourceTitle = "Shared", Cover = new Cover(new byte[Cover.ByteCount], version == 3 ? 312 : null) };
        return new(year, 3, true, true, [row, skipped]);
    }

    private static void Equal(CollectionSnapshot expected, CollectionSnapshot actual)
    {
        Assert.Equal((expected.Year, expected.CountReviewed, expected.GamesPlayed, expected.IsManualCountOnly),
            (actual.Year, actual.CountReviewed, actual.GamesPlayed, actual.IsManualCountOnly));
        Assert.Equal<CollectionEntry>(expected.Entries, actual.Entries);
    }

    [Fact]
    public async Task AnnualRowsAndCreditsRemainIndependentAcrossRestartAndProjects()
    {
        var project = Track(Library.Create("Library"));
        var one = Sample(2025, 3);
        var two = Sample(2026, 2);
        Guid first = project.Add("First", one);
        Guid second = project.Add("Second", two);
        Assert.Throws<ArgumentException>(() => project.Add(" FIRST ", two));
        Assert.Throws<ArgumentException>(() => project.Rename(second, "first"));
        project.Move(second, -1);
        project.Rename(first, "Past");
        var changed = one with { Entries = [one.Entries[1], one.Entries[0] with { TitleOverride = "New name" }] };
        project.Edit(first, changed);
        var extra = project.Add("Temporary", two);
        project.Delete(extra);
        Assert.True(await project.TryCloseAsync());
        var other = Track(Library.Create("Other"));
        Assert.Empty(other.Current.Collections);
        Assert.Equal(2, Library.List().Count);
        var opened = Track(Library.Open("Library"));
        Assert.Equal(7, opened.Current.Revision);
        Assert.Equal([second, first], opened.Current.Collections.Select(c => c.Id));
        Assert.Equal(["Second", "Past"], opened.Current.Collections.Select(c => c.Name));
        Equal(changed, opened.Current.Get(first).Snapshot);
        Equal(two, opened.Current.Get(second).Snapshot);
        Assert.Throws<IOException>(() => Library.Open("Library"));
        Assert.ThrowsAny<IOException>(() => Library.Create("Library"));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task StandaloneAndEditedCopyKeepEveryFieldWithoutTouchingSources(int version)
    {
        var source = Sample(2024, version);
        var copy = source with { Entries = [source.Entries[0] with { TitleOverride = "Another" }, source.Entries[1]] };
        var project = Track(Library.Create("Import"));
        foreach (var (name, snapshot) in new[] { ("Original", source), ("Edited", copy) })
        {
            string path = Path.Combine(root.FullName, name + ".gamerank");
            new CollectionStore().SaveNew(path, snapshot, Token);
            var bytes = File.ReadAllBytes(path);
            var preview = CollectionStore.Open(path, Token);
            Assert.Equal(name == "Edited" ? 1 : 0, project.Current.Collections.Length);
            project.Add(name, preview);
            await project.FlushAsync();
            Assert.Equal(bytes, File.ReadAllBytes(path));
            Assert.Single(Directory.GetFiles(root.FullName, name + ".*"));
        }
        Assert.True(await project.TryCloseAsync());
        var restored = Track(Library.Open("Import")).Current;
        Equal(source, restored.Collections[0].Snapshot);
        Equal(copy, restored.Collections[1].Snapshot);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FailedTransactionSuspendsQueueAndCloseUntilResolved(bool retry)
    {
        using var release = new ManualResetEventSlim();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var attempts = new List<long>();
        var session = Track(Library.Create("Queue"));
        var id = session.Add("Original", Sample(2025));
        await session.FlushAsync();
        session.BeforeCommit = revision =>
        {
            attempts.Add(revision);
            if (attempts.Count > 1) return;
            entered.SetResult();
            if (!release.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException();
            throw new IOException();
        };
        session.Rename(id, "In flight");
        await entered.Task.WaitAsync(Token);
        session.Rename(id, "Final");
        Assert.Equal(ProjectStatus.Saving, session.Status);
        Assert.Equal(1, session.Committed.Revision);
        var close = session.TryCloseAsync();
        var again = session.TryCloseAsync();
        Assert.False(close.IsCompleted);
        Assert.Throws<InvalidOperationException>(() => session.Delete(id));
        release.Set();
        Assert.False(await close);
        Assert.False(await again);
        Assert.Equal(ProjectStatus.Failed, session.Status);
        Assert.Throws<InvalidOperationException>(() => session.Rename(id, "Blocked"));
        Assert.Throws<IOException>(() => Library.Open("Queue"));
        using (var db = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(root.FullName, "projects", "Queue", "project.sqlite"),
            Mode = SqliteOpenMode.ReadOnly, Pooling = false
        }.ToString()))
        {
            db.Open();
            using var query = db.CreateCommand();
            query.CommandText = "SELECT name FROM collections";
            Assert.Equal("Original", query.ExecuteScalar());
        }
        if (retry) await session.RetryAsync();
        else session.Discard();
        Assert.Equal(ProjectStatus.Saved, session.Status);
        Assert.Equal<long>(retry ? [2, 2, 3] : [2], attempts);
        Assert.True(await session.TryCloseAsync());
        Assert.Equal(retry ? "Final" : "Original", Track(Library.Open("Queue")).Current.Get(id).Name);
    }

    [Fact]
    public async Task CloseWaitsForFinalCommitAndReleasesExclusiveLock()
    {
        var session = Track(Library.Create("Lock"));
        using var gate = new ManualResetEventSlim();
        session.BeforeCommit = _ => gate.Wait(TimeSpan.FromSeconds(10));
        var id = session.Add("Pending", Sample(2026));
        var closing = session.TryCloseAsync();
        Assert.False(closing.IsCompleted);
        Assert.Throws<IOException>(() => Library.Open("Lock"));
        gate.Set();
        Assert.True(await closing);
        Assert.Equal("Pending", Track(Library.Open("Lock")).Current.Get(id).Name);
    }

    [Fact]
    public void ReadOnlyOrBlockedRootAndUnsafeNamesAreRejected()
    {
        var blocked = Path.Combine(root.FullName, "file");
        File.WriteAllText(blocked, "occupied");
        Assert.ThrowsAny<IOException>(() => new Projects(blocked).List());
        foreach (string name in new[] { "..", "aux.txt", "a/b", " ", "name.", "https://example.invalid", "CON", new string('a', 81) })
            Assert.Throws<ArgumentException>(() => Library.Create(name));
        Assert.Empty(Library.List());
    }

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;
    public async ValueTask DisposeAsync()
    {
        foreach (var session in sessions)
        {
            if (!await session.TryCloseAsync()) { session.Discard(); await session.TryCloseAsync(); }
        }
        root.Delete(true);
    }
}
