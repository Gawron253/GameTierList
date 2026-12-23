using GameTierList.Core;

namespace GameTierList.Infrastructure;

// One instance per window. Results are staged until the caller checks that
// the requesting editor is still active and applies one undoable change.
public sealed class OnlineDetails : IOnlineDetails
{
    private readonly Func<IProviderHttp, INameSource> createNames;
    private readonly Func<IProviderHttp, IGridSource> createGrids;
    private readonly Func<HttpMessageHandler> createHandler;
    private readonly ProviderPacing pacing;
    private readonly Func<byte[], Cover>? decodeSteam;
    private readonly string? region;
    private int running;
    private readonly Dictionary<DetailsProvider, uint> resumeAt = [];

    public OnlineDetails(Func<byte[], Cover> decode, Func<byte[], Cover> decodeSteam) : this(
        http => new WikidataNames(http), http => new SteamGridDb(http, decode),
        ReplayImporter.CreateHandler, new ProviderPacing(TimeProvider.System, TimeSpan.FromMilliseconds(500)), decodeSteam, SteamStore.HomeCountry()) { }

    internal OnlineDetails(Func<IProviderHttp, INameSource> names, Func<IProviderHttp, IGridSource> grids,
        Func<HttpMessageHandler> handler, ProviderPacing pacing, Func<byte[], Cover>? decodeSteam = null, string? region = null)
    {
        createNames = names;
        createGrids = grids;
        createHandler = handler;
        this.pacing = pacing;
        this.decodeSteam = decodeSteam;
        this.region = region;
    }

    public async Task<StoreOverview?> OverviewAsync(uint appId, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (appId == 0 || Interlocked.CompareExchange(ref running, 1, 0) != 0) return null;
        try
        {
            using var http = new ProviderHttp(createHandler(), pacing, TimeSpan.FromSeconds(15));
            var store = new SteamStore(http, _ => throw new InvalidOperationException(), region);
            var reply = await store.BrowseAsync([new(appId, false, false)], token, overview: true).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            return reply.Issue == LookupIssue.None ? reply.Items.GetValueOrDefault(appId)?.Overview : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException) { return null; }
        finally { Volatile.Write(ref running, 0); }
    }

    public async Task<PortraitResults> PortraitsAsync(uint appId, DetailsProvider provider, string? key, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (appId == 0) return new([], LookupIssue.Missing);
        if (provider == DetailsProvider.Steam)
        {
            var report = await FindAsync([new(appId, false, true)], provider, null, null, token).ConfigureAwait(false);
            return new(report.Results.Select(x => x.Cover).OfType<Cover>().ToArray(), report.Issue);
        }
        if (provider != DetailsProvider.SteamGridDb || !ProviderHttp.ValidKey(key)) return new([], LookupIssue.InvalidKey);
        if (Interlocked.CompareExchange(ref running, 1, 0) != 0) return new([], LookupIssue.Limit);
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(75));
            using var http = new ProviderHttp(createHandler(), pacing, TimeSpan.FromSeconds(15));
            if (createGrids(http) is not SteamGridDb grids) return new([], LookupIssue.InvalidResponse);
            return await grids.PortraitsAsync(appId,
                key!, true, timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { return new([], LookupIssue.Limit); }
        catch (Exception ex) when (ex is HttpRequestException or IOException) { return new([], LookupIssue.Network); }
        finally { Volatile.Write(ref running, 0); }
    }

    public async Task<LookupReport> FindAsync(IReadOnlyList<DetailRequest> requests, DetailsProvider provider,
        string? apiKey, IProgress<LookupProgress>? progress, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (provider is not (DetailsProvider.SteamGridDb or DetailsProvider.Wikidata or DetailsProvider.Steam))
            throw new ArgumentOutOfRangeException(nameof(provider));

        var pending = requests.Where(r => r.AppId != 0).GroupBy(r => r.AppId)
            .Select(g => new DetailRequest(g.Key, g.Any(r => r.NeedTitle),
                provider != DetailsProvider.Wikidata && g.Any(r => r.NeedCover)))
            .Where(r => r.NeedTitle || r.NeedCover).OrderBy(r => r.AppId).ToArray();
        if (pending.Length == 0) return new([], LookupIssue.None, 0);
        if (provider == DetailsProvider.SteamGridDb && !ProviderHttp.ValidKey(apiKey))
            return new([], LookupIssue.InvalidKey, pending.Length);
        if (Interlocked.CompareExchange(ref running, 1, 0) != 0)
            return new([], LookupIssue.Limit, pending.Length);
        try
        {
            // If a capped batch had many misses, start the next manual attempt
            // with the unfinished IDs. Otherwise the same prefix can starve the tail.
            if (resumeAt.TryGetValue(provider, out uint next))
            {
                int index = Array.FindIndex(pending, r => r.AppId == next);
                if (index > 0) pending = [.. pending[index..], .. pending[..index]];
            }
            using var http = new ProviderHttp(createHandler(), pacing, TimeSpan.FromSeconds(15));
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(TimeSpan.FromMinutes(8));
            var batch = new Batch(pending.Length, progress);
            uint current = pending[0].AppId;
            try
            {
                if (provider == DetailsProvider.Steam)
                {
                    var store = new SteamStore(http, decodeSteam ?? throw new InvalidOperationException(), region);
                    foreach (var chunk in pending.Chunk(SteamStore.BatchSize))
                    {
                        current = chunk[0].AppId;
                        var reply = await store.BrowseAsync(chunk, deadline.Token).ConfigureAwait(false);
                        if (!batch.Continue(reply.Issue) || (reply.Items.Count == 0 && reply.Issue == LookupIssue.InvalidResponse))
                            break;

                        // If image delivery stops, retain every unambiguous title
                        // already received in this batch without making another call.
                        bool proceed = true;
                        foreach (var row in chunk)
                        {
                            deadline.Token.ThrowIfCancellationRequested();
                            var item = reply.Items.GetValueOrDefault(row.AppId);
                            Cover? art = null;
                            if (proceed && row.NeedCover && item?.Portraits.Count > 0)
                            {
                                current = row.AppId;
                                var image = await store.DownloadAsync(item, deadline.Token).ConfigureAwait(false);
                                art = image.Cover;
                                proceed = batch.Continue(image.Issue);
                            }
                            batch.Add(row, item?.Name, art);
                        }
                        if (!proceed) break;
                    }
                }
                else if (provider == DetailsProvider.Wikidata)
                {
                    var names = createNames(http);
                    foreach (var chunk in pending.Chunk(WikidataNames.MaxBatch))
                    {
                        deadline.Token.ThrowIfCancellationRequested();
                        current = chunk[0].AppId;
                        var reply = await names.FindAsync([.. chunk.Select(r => r.AppId)], deadline.Token).ConfigureAwait(false);
                        deadline.Token.ThrowIfCancellationRequested();
                        foreach (var row in chunk)
                            batch.Add(row, reply.Titles.GetValueOrDefault(row.AppId), null);
                        if (!batch.Continue(reply.Issue)) break;
                    }
                }
                else
                {
                    var grids = createGrids(http);
                    foreach (var row in pending)
                    {
                        deadline.Token.ThrowIfCancellationRequested();
                        current = row.AppId;
                        var reply = await grids.FindAsync(row, apiKey!, deadline.Token).ConfigureAwait(false);
                        deadline.Token.ThrowIfCancellationRequested();
                        var credited = row.NeedCover && reply.GridId is > 0 && reply.Cover?.SteamGridId == reply.GridId
                            ? reply.Cover : null;
                        batch.Add(row, reply.Title, credited);
                        if (!batch.Continue(reply.Issue)) break;
                    }
                }
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested)
            {
                batch.Continue(LookupIssue.Limit);
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException)
            {
                batch.Continue(LookupIssue.Network);
            }
            token.ThrowIfCancellationRequested();
            var report = batch.Report();
            if (report.Issue is LookupIssue.Limit or LookupIssue.RateLimited or LookupIssue.Network)
                resumeAt[provider] = current;
            else resumeAt.Remove(provider);
            return report;
        }
        finally
        {
            Volatile.Write(ref running, 0);
        }
    }

    private sealed class Batch(int total, IProgress<LookupProgress>? progress)
    {
        private readonly List<GameDetails> found = [];
        private int processed;
        private int complete;
        private LookupIssue issue;

        internal void Add(DetailRequest row, string? title, Cover? cover)
        {
            title = title?.Trim();
            if (!row.NeedTitle || title == null || !CollectionSnapshot.IsValidTitle(title)) title = null;
            if (!row.NeedCover) cover = null;
            if (title != null || cover != null) found.Add(new(row.AppId, title, cover));
            if ((!row.NeedTitle || title != null) && (!row.NeedCover || cover != null)) complete++;
            processed++;
            progress?.Report(new(processed, total));
        }

        internal bool Continue(LookupIssue result)
        {
            if (result is LookupIssue.InvalidKey or LookupIssue.RateLimited or LookupIssue.Limit or LookupIssue.Network)
            {
                issue = result;
                return false;
            }
            if (result is LookupIssue.InvalidImage or LookupIssue.InvalidResponse) issue = result;
            return true;
        }

        internal LookupReport Report() => new(found,
            issue == LookupIssue.None && complete != total ? LookupIssue.Missing : issue, total - complete);
    }
}
