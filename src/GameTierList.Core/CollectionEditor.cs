using System.Collections.Immutable;

namespace GameTierList.Core;

// One editor per review. History shares unchanged entries and never contains view
// filters or count acknowledgement. Saving freezes the current order, including skips.
public sealed class CollectionEditor(CollectionSnapshot original)
{
    private sealed record Revision(ImmutableList<CollectionEntry> Rows, ImmutableHashSet<Guid>? Suppressed);
    private readonly Stack<Revision> undo = new();
    private readonly Stack<Revision> redo = new();
    private ImmutableList<CollectionEntry> entries = [.. original.Entries];
    private ImmutableHashSet<Guid>? suppressed;
    private readonly Dictionary<Guid, string?> originalTitles = original.Entries.ToDictionary(e => e.GameId, e => e.TitleOverride);
    private Guid? typing;

    public IReadOnlyList<CollectionEntry> Entries => entries;
    public bool CanUndo => undo.Count != 0;
    public bool CanRedo => redo.Count != 0;
    public bool HasChanges => !entries.SequenceEqual(original.Entries);
    public bool GamesOnly => suppressed != null;

    // Games only is a reversible change to the whole collection, independent of
    // the current view. IDs follow rows through moves. Pending decisions stay null.
    public void SetGamesOnly(bool enabled)
    {
        if (enabled == GamesOnly) return;
        var ids = suppressed ?? entries.Where(e => e.Observation.Kind != GameKind.Game && e.Included == true)
            .Select(e => e.GameId).ToImmutableHashSet();
        Apply(entries.ConvertAll(e => ids.Contains(e.GameId) ? e with { Included = !enabled } : e));
        suppressed = enabled ? ids : null;
    }

    public bool CanBulkEdit(GameKind kind) =>
        kind != GameKind.Unclassified && (!GamesOnly || kind == GameKind.Game);

    public void Rename(Guid id, string title)
    {
        int index = entries.FindIndex(e => e.GameId == id);
        var entry = entries[index];
        if (entry.Title == title) return;

        if (typing != id)
        {
            undo.Push(new(entries, suppressed));
            typing = id;
        }
        redo.Clear();
        var before = undo.Peek().Rows;
        if (title == before[index].Title)
        {
            entries = undo.Pop().Rows;
            EndTitleEdit();
            return;
        }
        entries = entries.SetItem(index, entry with { TitleOverride = title == entry.DefaultTitle ? null : title });
    }

    public void EndTitleEdit() => typing = null;

    public void Choose(Guid id, bool? included)
    {
        int index = entries.FindIndex(e => e.GameId == id);
        var entry = entries[index];
        if (GamesOnly && entry.Observation.Kind != GameKind.Game && included != false) return;
        if (entry.Included != included)
            Apply(entries.SetItem(index, entry with { Included = included }));
    }

    public void SetCover(Guid id, Cover? cover)
    {
        int index = entries.FindIndex(e => e.GameId == id);
        var entry = entries[index];
        if (Equals(entry.Cover, cover)) return;
        if (cover != null && entry.Cover == null && entries.Count(e => e.Cover != null) >= Cover.MaxPerCollection)
            throw new InvalidDataException();
        Apply(entries.SetItem(index, entry with { Cover = cover }));
    }

    // One undoable operation. Results may arrive in any order. Never let a
    // refresh replace an existing source title, manual override or chosen image.
    public void FillMissing(IEnumerable<GameDetails> details)
    {
        var byApp = details.ToDictionary(d => d.AppId);
        int room = Cover.MaxPerCollection - entries.Count(e => e.Cover != null);
        var next = entries.ToBuilder();
        for (int i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            if (!byApp.TryGetValue(entry.Observation.AppId, out var item)) continue;
            var title = entry.SourceTitle ?? (item.Title != null && CollectionSnapshot.IsValidTitle(item.Title) ? item.Title : null);
            var cover = entry.Cover;
            if (cover == null && item.Cover != null && room > 0)
            {
                cover = item.Cover;
                room--;
            }
            if (title != entry.SourceTitle || !Equals(cover, entry.Cover))
                next[i] = entry with { SourceTitle = title, Cover = cover };
        }
        var changed = next.ToImmutable();
        if (changed != entries) Apply(changed);
    }

    public void SetMatches(CollectionFilter filter, bool included)
    {
        var next = entries.ToBuilder();
        int i = 0;
        foreach (var entry in entries)
        {
            if (CanBulkEdit(entry.Observation.Kind) && entry.Included != included && filter.MatchesAt(entry, i))
                next[i] = entry with { Included = included };
            i++;
        }
        var changed = next.ToImmutable();
        if (changed != entries) Apply(changed);
    }

    // Swap only the two visible slots. Rows between them keep their exact positions.
    public void Move(Guid id, CollectionFilter filter, int direction)
    {
        if (direction is not (-1 or 1)) throw new ArgumentOutOfRangeException(nameof(direction));
        int from = entries.FindIndex(e => e.GameId == id);
        if (from < 0 || !filter.MatchesAt(entries[from], from)) return;
        for (int to = from + direction; to >= 0 && to < entries.Count; to += direction)
        {
            if (!filter.MatchesAt(entries[to], to)) continue;
            Apply(entries.SetItem(from, entries[to]).SetItem(to, entries[from]));
            return;
        }
    }

    private void Apply(ImmutableList<CollectionEntry> next)
    {
        EndTitleEdit();
        undo.Push(new(entries, suppressed));
        entries = next;
        redo.Clear();
    }

    public void Undo() => Restore(undo, redo);
    public void Redo() => Restore(redo, undo);

    private void Restore(Stack<Revision> from, Stack<Revision> to)
    {
        EndTitleEdit();
        if (!from.TryPop(out var previous)) return;
        to.Push(new(entries, suppressed));
        entries = previous.Rows;
        suppressed = previous.Suppressed;
    }

    public CollectionSnapshot Snapshot(bool countReviewed) => original with
    {
        CountReviewed = countReviewed,
        Entries = [.. entries.Select(entry =>
        {
            // An independently discovered source name can equal a prior manual edit.
            if (entry.TitleOverride == null || entry.TitleOverride == entry.DefaultTitle ||
                entry.TitleOverride == originalTitles[entry.GameId]) return entry;
            var title = entry.TitleOverride.Trim();
            return entry with { TitleOverride = title == entry.DefaultTitle ? null : title };
        })]
    };
}
