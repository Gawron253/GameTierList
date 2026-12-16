using System.Collections.Immutable;
using System.Globalization;

namespace GameTierList.Core;

public sealed record CollectionFilter(string Query, bool ShowDemos, bool ShowPlaytests)
{
    public bool Matches(CollectionEntry entry) => Matches(entry.Observation, entry.Title);

    public bool Matches(ReplayGame game, string title)
    {
        if ((game.Kind == GameKind.Demo && !ShowDemos) || (game.Kind == GameKind.Playtest && !ShowPlaytests))
            return false;
        string text = Query.Trim();
        return text.Length == 0 || title.Contains(text, StringComparison.OrdinalIgnoreCase) ||
            game.AppId.ToString(CultureInfo.InvariantCulture).Contains(text, StringComparison.Ordinal);
    }
}

// One editor per review. History shares unchanged entries and never contains view
// filters or count acknowledgement. Saving freezes the current order, including skips.
public sealed class CollectionEditor(CollectionSnapshot original)
{
    private readonly Stack<ImmutableList<CollectionEntry>> undo = new();
    private readonly Stack<ImmutableList<CollectionEntry>> redo = new();
    private ImmutableList<CollectionEntry> entries = [.. original.Entries];
    private Guid? typing;

    public IReadOnlyList<CollectionEntry> Entries => entries;
    public bool CanUndo => undo.Count != 0;
    public bool CanRedo => redo.Count != 0;
    public bool HasChanges => !entries.SequenceEqual(original.Entries);

    public void Rename(Guid id, string title)
    {
        int index = entries.FindIndex(e => e.GameId == id);
        var entry = entries[index];
        if (entry.Title == title) return;

        if (typing != id)
        {
            undo.Push(entries);
            typing = id;
        }
        redo.Clear();
        var before = undo.Peek();
        if (title == before[index].Title)
        {
            entries = undo.Pop();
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
        if (entry.Included != included)
            Apply(entries.SetItem(index, entry with { Included = included }));
    }

    public void SetMatches(CollectionFilter filter, bool included)
    {
        var next = entries.ToBuilder();
        int i = 0;
        foreach (var entry in entries)
        {
            if (entry.Observation.Kind != GameKind.Unclassified && entry.Included != included && filter.Matches(entry))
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
        if (from < 0 || !filter.Matches(entries[from])) return;
        for (int to = from + direction; to >= 0 && to < entries.Count; to += direction)
        {
            if (!filter.Matches(entries[to])) continue;
            Apply(entries.SetItem(from, entries[to]).SetItem(to, entries[from]));
            return;
        }
    }

    private void Apply(ImmutableList<CollectionEntry> next)
    {
        EndTitleEdit();
        undo.Push(entries);
        entries = next;
        redo.Clear();
    }

    public void Undo() => Restore(undo, redo);
    public void Redo() => Restore(redo, undo);

    private void Restore(Stack<ImmutableList<CollectionEntry>> from, Stack<ImmutableList<CollectionEntry>> to)
    {
        EndTitleEdit();
        if (!from.TryPop(out var previous)) return;
        to.Push(entries);
        entries = previous;
    }

    public CollectionSnapshot Snapshot(bool countReviewed) => original with
    {
        CountReviewed = countReviewed,
        Entries = [.. entries.Select(entry =>
        {
            var title = entry.Title.Trim();
            return entry with { TitleOverride = title == entry.DefaultTitle ? null : title };
        })]
    };
}
