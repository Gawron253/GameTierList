using System.Collections.Immutable;
using GameTierList.Core;

namespace GameTierList.Application.Session;

public sealed record YearSummary(Guid SourceId, int Year, string Name, int Games, int Included, long? Sessions)
{
    public string Label => $"{Year} · {Name}";
    public string Totals => $"{Games} entries   ·   {Included} included   ·   " +
        (Sessions is long number ? $"{number:N0} sessions" : "sessions unknown");
}

public static class CombinedYears
{
    // One row per source even if two collections describe the same year.
    public static YearSummary[] Summaries(SourceSnapshot source) =>
        source.Rows.SelectMany(row => row.Years).GroupBy(y => (y.SourceId, y.Year, y.SourceName))
            .OrderByDescending(g => g.Key.Year)
            .Select(g => new YearSummary(g.Key.SourceId, g.Key.Year, g.Key.SourceName, g.Count(),
                g.Count(y => y.Included), g.All(y => y.Play.TotalSessions != null)
                    ? g.Sum(y => (long)y.Play.TotalSessions!.Value) : null)).ToArray();

    public static ProjectState Combine(this ProjectState state, CollectionId destination, string name, IReadOnlyList<CollectionId> ids)
    {
        LibraryCommands.CheckName(state, name);
        if (ids.Count < 2 || ids.Distinct().Count() != ids.Count || state.Collections.ContainsKey(destination))
            throw new InvalidOperationException("Choose at least two different Replay collections.");
        var selected = ids.Select(state.Collection).ToList();
        if (selected.Any(c => !c.Context.IsReplay))
            throw new InvalidOperationException("Only annual Replay collections can be combined.");

        var snapshotId = SnapshotId.New();
        var rows = ImmutableArray.CreateBuilder<SourceOccurrence>();
        var entries = ImmutableArray.CreateBuilder<CollectionEntry>();
        // LINQ grouping preserves first appearance across the chosen collections and their manual orders.
        foreach (var group in selected.SelectMany(c => c.Entries.Select(e =>
                     (Source: c, Entry: e, Row: state.Observation(e.AcceptedOccurrence)))).GroupBy(x => x.Entry.Item))
        {
            var years = group.Select(x => new YearRecord(x.Source.Id.Value, x.Source.Name, x.Source.Context.Year!.Value,
                x.Row.Annual!, x.Entry.Included, x.Entry.SourceMissing)).OrderByDescending(x => x.Year).ToImmutableArray();
            var title = group.Select(x => x.Entry.TitleOverride ?? x.Row.EmbeddedTitle ?? x.Entry.LookupTitle)
                .OfType<string>().FirstOrDefault();
            var observation = new OccurrenceRef(snapshotId, rows.Count);
            var art = group.Select(x => x.Entry.Cover).OfType<CoverProvenance>().FirstOrDefault();
            // Copy complete records, so a displayed date always belongs to its source.
            var store = group.Select(x => x.Entry.Info?.Store).OfType<StoreOverview>()
                .OrderByDescending(x => x.SteamRelease.HasValue).ThenByDescending(x => x.Retrieved).FirstOrDefault();
            var notes = group.Select(x => x.Entry.Info?.Notes).OfType<TechnicalNotes>()
                .OrderByDescending(x => x.Edited).FirstOrDefault();
            bool include = years.Any(y => y.Included);
            rows.Add(new(group.Key, rows.Count, null, title, include, years));
            entries.Add(new(group.Key, include, observation, false, art is null ? null : art with { Occurrence = observation }, null,
                Info: store == null && notes == null ? null : new(store, notes)));
        }
        var snapshot = new SourceSnapshot(snapshotId, new(null, true), rows.ToImmutable(), null, false, false);
        return state.WithSnapshot(snapshot).WithCollection(new CollectionState(destination, name, snapshot.Context,
            snapshotId, entries.ToImmutable()));
    }
}
