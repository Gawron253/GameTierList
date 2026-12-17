using GameTierList.Core;

namespace GameTierList.Infrastructure;

public enum DetailsProvider { Wikidata, SteamGridDb, Steam }
public enum LookupIssue { None, Missing, InvalidKey, RateLimited, Network, InvalidResponse, InvalidImage, Limit }

public readonly record struct DetailRequest(uint AppId, bool NeedTitle, bool NeedCover)
{
    // Do not hand providers the annual records, manual titles or collection order.
    public static DetailRequest[] Missing(IEnumerable<ReviewEntry> entries, DetailsProvider provider)
    {
        var rows = entries.ToArray();
        int room = Cover.MaxPerCollection - rows.Count(entry => entry.Cover != null);
        var needed = new List<DetailRequest>();
        foreach (var row in rows.OrderBy(e => e.Observation.AppId))
        {
            bool title = row.TitleOverride == null && row.SourceTitle == null;
            bool cover = provider != DetailsProvider.Wikidata && row.Cover == null && room > 0;
            if (cover) room--;
            if (title || cover) needed.Add(new(row.Observation.AppId, title, cover));
        }
        return [.. needed];
    }
}
public readonly record struct LookupProgress(int Completed, int Total);
public sealed record LookupReport(IReadOnlyList<GameDetails> Results, LookupIssue Issue, int Unresolved);

public sealed record PortraitResults(IReadOnlyList<Cover> Options, LookupIssue Issue);

public interface IOnlineDetails
{
    Task<StoreOverview?> OverviewAsync(uint appId, CancellationToken token) => Task.FromResult<StoreOverview?>(null);

    Task<PortraitResults> PortraitsAsync(uint appId, DetailsProvider provider, string? key, CancellationToken token);

    Task<LookupReport> FindAsync(IReadOnlyList<DetailRequest> requests, DetailsProvider provider,
        string? apiKey, IProgress<LookupProgress>? progress, CancellationToken token);
}

internal interface IProviderHttp
{
    // Bounded GET. Errors are fixed categories. Never forward a bearer to the image host.
    Task<ProviderReply> GetAsync(Uri uri, string accept, int maxBytes, string? bearer, CancellationToken token);
}

internal sealed record ProviderReply(LookupIssue Issue, string MediaType, byte[] Body);
internal sealed record NameBatch(IReadOnlyDictionary<uint, string> Titles, LookupIssue Issue);
internal sealed record GridResult(string? Title, Cover? Cover, long? GridId, LookupIssue Issue);

internal interface INameSource
{
    Task<NameBatch> FindAsync(IReadOnlyList<uint> appIds, CancellationToken token);
}

internal interface IGridSource
{
    Task<GridResult> FindAsync(DetailRequest request, string apiKey, CancellationToken token);
}
