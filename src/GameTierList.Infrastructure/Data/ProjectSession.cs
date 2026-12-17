using System.Collections.Immutable;
using GameTierList.Core;

namespace GameTierList.Infrastructure.Data;

public enum ProjectStatus { Saved, Saving, Failed }
public sealed record CollectionItem(Guid Id, string Name, CollectionSnapshot Snapshot);
public sealed record ProjectState(long Revision, ImmutableArray<CollectionItem> Collections)
{
    public ImmutableArray<RankingBoard> Boards { get; init; } = [];
    public RankingBoard Board(Guid id) => Boards.Single(b => b.Id == id);
    public CollectionItem Get(Guid id) => Collections.Single(c => c.Id == id);
}

// Each working revision is immutable. One writer owns the queue head until the
// transaction finishes, including while a retry or a close is pending.
public sealed partial class ProjectSession
{
    private readonly object gate = new();
    private readonly ProjectDatabase database;
    private readonly FileStream lease;
    private readonly Queue<ProjectState> pending = new();
    private ProjectState committed;
    private ProjectState current;
    private bool failed;
    private bool closed;
    private Task writer = Task.CompletedTask;
    private Task<bool>? closing;
    internal Action<long>? BeforeCommit { get; set; }
    public event Action? Changed;

    internal ProjectSession(ProjectDatabase database, FileStream lease, ProjectState initial)
    {
        this.database = database;
        this.lease = lease;
        committed = current = initial;
    }

    public ProjectState Current { get { lock (gate) return current; } }
    public ProjectState Committed { get { lock (gate) return committed; } }
    public ProjectStatus Status
    {
        get { lock (gate) return failed ? ProjectStatus.Failed : pending.Count > 0 ? ProjectStatus.Saving : ProjectStatus.Saved; }
    }

    internal static string Name(string input)
    {
        string name = input.Trim();
        if (name.Length > 80 || !CollectionSnapshot.IsValidTitle(name)) throw new ArgumentException("Invalid name.");
        return name.Normalize();
    }

    private string UniqueName(string input, Guid? except = null)
    {
        string name = Name(input);
        if (current.Collections.Any(c => c.Id != except && string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("That name is already in use.");
        return name;
    }

    public Guid Add(string name, CollectionSnapshot snapshot)
    {
        snapshot.ValidateForSave();
        var id = Guid.NewGuid();
        Change(items => items.Add(new(id, UniqueName(name), snapshot)));
        return id;
    }

    public void Rename(Guid id, string name) => Change(items =>
    {
        var item = current.Get(id);
        return items.Replace(item, item with { Name = UniqueName(name, id) });
    });

    public void Move(Guid id, int direction) => Change(items =>
    {
        var item = current.Get(id);
        int index = items.IndexOf(item);
        if (direction is not (-1 or 1) || index + direction < 0 || index + direction >= items.Length) return items;
        return items.RemoveAt(index).Insert(index + direction, item);
    });

    public void Delete(Guid id) => Change(items =>
    {
        if (current.Boards.Any(b => b.CollectionId == id)) throw new InvalidOperationException("Collection has boards.");
        return items.Remove(current.Get(id));
    });

    public void Edit(Guid id, CollectionSnapshot snapshot) => Change(items =>
    {
        snapshot.ValidateForSave();
        var item = current.Get(id);
        var original = item.Snapshot;
        var facts = original.Entries.ToDictionary(e => e.GameId, e => e.Observation);
        if (original.Year != snapshot.Year || original.GamesPlayed != snapshot.GamesPlayed ||
            original.IsManualCountOnly != snapshot.IsManualCountOnly || original.CountReviewed != snapshot.CountReviewed ||
            facts.Count != snapshot.Entries.Length || snapshot.Entries.Any(e => facts.GetValueOrDefault(e.GameId) != e.Observation))
            throw new InvalidDataException();
        return items.Replace(item, item with { Snapshot = snapshot });
    });

    private void Change(Func<ImmutableArray<CollectionItem>, ImmutableArray<CollectionItem>> change) =>
        ChangeState(state => state with { Collections = change(state.Collections) });

    private void ChangeState(Func<ProjectState, ProjectState> change)
    {
        lock (gate)
        {
            if (closing != null || failed || closed) throw new InvalidOperationException();
            var next = change(current);
            if (next == current) return;
            current = next with { Revision = checked(current.Revision + 1) };
            pending.Enqueue(current);
            if (pending.Count == 1) writer = DrainAsync();
        }
        Changed?.Invoke();
    }

    private async Task DrainAsync()
    {
        while (true)
        {
            ProjectState before, next;
            lock (gate)
            {
                before = committed;
                next = pending.Peek();
            }
            try
            {
                await Task.Run(() => database.Save(before, next, BeforeCommit));
            }
            catch (Exception)
            {
                // Leave the entire failed suffix intact. Never expose DB messages,
                // paths or data on the save-status surface.
                lock (gate) failed = true;
                Changed?.Invoke();
                return;
            }
            bool done;
            lock (gate)
            {
                committed = pending.Dequeue();
                done = pending.Count == 0;
            }
            Changed?.Invoke();
            if (done) return;
        }
    }

    public Task FlushAsync() { lock (gate) return writer; }

    public Task RetryAsync()
    {
        Task active;
        lock (gate)
        {
            if (!failed || closed || closing != null) throw new InvalidOperationException();
            failed = false;
            active = writer = DrainAsync();
        }
        Changed?.Invoke();
        return active;
    }

    public void Discard()
    {
        lock (gate)
        {
            if (!failed || closed || closing != null) throw new InvalidOperationException();
            current = committed;
            pending.Clear();
            history.Clear();
            failed = false;
        }
        Changed?.Invoke();
    }

    public Task<bool> TryCloseAsync()
    {
        lock (gate)
        {
            if (closed) return Task.FromResult(true);
            if (closing != null) return closing;
            if (failed) return Task.FromResult(false);
            var result = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            closing = result.Task;
            _ = FinishCloseAsync(writer, result);
            return result.Task;
        }
    }

    private async Task FinishCloseAsync(Task drain, TaskCompletionSource<bool> result)
    {
        await drain.ConfigureAwait(false);
        lock (gate)
        {
            if (!failed)
            {
                lease.Dispose();
                closed = true;
            }
            closing = null;
            result.SetResult(closed);
        }
    }
}
