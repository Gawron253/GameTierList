using GameTierList.Core;

namespace GameTierList.Application.Session;

public static class LibraryCommands
{
    public static void CheckName(ProjectState state, string name)
    {
        if (!CollectionSnapshot.IsValidTitle(name) ||
            state.Collections.Values.Any(c => c.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Choose a valid, unique collection name.");
    }

    public static ProjectState CreateManual(this ProjectState state, CollectionId id, string name)
    {
        CheckName(state, name);
        var source = new SourceSnapshot(SnapshotId.New(), new(Year: null), [], null, false, false);
        return state.WithSnapshot(source).WithCollection(CollectionOperations.Create(id, name, source));
    }

    public static ProjectState ImportLibrary(this ProjectState state, CollectionId id, string name, LibraryStore store,
        IEnumerable<SourceOccurrence> games)
    {
        CheckName(state, name);
        if (state.Collections.ContainsKey(id) || store == LibraryStore.None)
            throw new InvalidOperationException("Choose a new library.");
        var snapshot = new SourceSnapshot(SnapshotId.New(), new(null, Library: store), [.. games], null, false, false);
        return state.WithSnapshot(snapshot).WithCollection(CollectionOperations.Create(id, name, snapshot));
    }

    public static ProjectState AddManual(this ProjectState state, CollectionId id, GameId item, string? title)
    {
        var collection = state.Collection(id);
        if (!collection.Context.IsManual || collection.IndexOf(item) >= 0)
            throw new InvalidOperationException("This game cannot be added twice or inserted into a Replay.");
        // One immutable source per addition. Later edits and reordering never rewrite its initial title.
        var source = new SourceSnapshot(SnapshotId.New(), collection.Context,
            [new SourceOccurrence(item, 0, null, title, true)], null, false, false);
        var entry = new CollectionEntry(item, true, new(source.Id, 0), false, null, null);
        return state.WithSnapshot(source).WithCollection(collection.WithEntries(collection.Entries.Add(entry)));
    }
}
