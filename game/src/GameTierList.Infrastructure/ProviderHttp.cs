using System.Buffers;
using System.Net;
using System.Net.Http.Headers;

namespace GameTierList.Infrastructure;

// One transport per explicit lookup. No redirects (including within a host),
// default credentials, cookies, automatic decompression or background retries.
internal sealed class ProviderHttp : IProviderHttp, IDisposable
{
    private readonly HttpMessageInvoker transport;
    private readonly ProviderPacing pacing;
    private readonly TimeSpan timeout;
    private const string UserAgent = "GameTierList (Windows desktop; interactive Steam AppID lookup)";
    private const int JsonLimit = 1024 * 1024;
    private const int ImageLimit = 8 * 1024 * 1024;
    private long remaining = 128L * 1024 * 1024;
    private int requests = 600;

    internal ProviderHttp(HttpMessageHandler handler, ProviderPacing pacing, TimeSpan timeout)
    {
        transport = new HttpMessageInvoker(handler);
        this.pacing = pacing;
        this.timeout = timeout;
    }

    private static ProviderReply Fail(LookupIssue issue) => new(issue, "", []);

    public async Task<ProviderReply> GetAsync(Uri uri, string accept, int maxBytes, string? bearer,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!uri.IsAbsoluteUri || uri.Scheme != Uri.UriSchemeHttps || !uri.IsDefaultPort ||
            uri.UserInfo.Length != 0 || uri.Fragment.Length != 0 || !uri.IsWellFormedOriginalString() ||
            uri.OriginalString.Length > 8192 || maxBytes <= 0)
            return Fail(LookupIssue.InvalidResponse);

        bool api = uri.Host == "www.steamgriddb.com" && uri.AbsolutePath.StartsWith("/api/v2/", StringComparison.Ordinal);
        bool image = uri.Host == "cdn2.steamgriddb.com" && uri.AbsolutePath.StartsWith("/grid/", StringComparison.Ordinal)
            && uri.Query.Length == 0;
        bool names = uri.Host == "query-next.wikidata.org" && uri.AbsolutePath == "/sparql";
        bool steam = uri.Host == "api.steampowered.com" && uri.AbsolutePath == "/IStoreBrowseService/GetItems/v1/" &&
            uri.Query.StartsWith("?input_json=", StringComparison.Ordinal) && !uri.Query.Contains('&');
        bool capsule = SteamStore.IsImage(uri);
        if (!api && !image && !names && !steam && !capsule) return Fail(LookupIssue.InvalidResponse);
        var provider = names ? DetailsProvider.Wikidata : steam || capsule ? DetailsProvider.Steam : DetailsProvider.SteamGridDb;
        image |= capsule;
        if (api ? !ValidKey(bearer) : bearer != null) return Fail(LookupIssue.InvalidKey);
        if (requests-- <= 0 || remaining <= 0) return Fail(LookupIssue.Limit);

        using var request = new HttpRequestMessage(HttpMethod.Get, uri) { VersionPolicy = HttpVersionPolicy.RequestVersionExact };
        request.Headers.ConnectionClose = true;
        request.Headers.UserAgent.ParseAdd(UserAgent);
        if (!request.Headers.Accept.TryParseAdd(accept)) return Fail(LookupIssue.InvalidResponse);
        if (api) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);

        if (!await pacing.ReserveAsync(provider, token).ConfigureAwait(false)) return Fail(LookupIssue.RateLimited);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(timeout);
        try
        {
            using var response = await transport.SendAsync(request, deadline.Token).ConfigureAwait(false);
            deadline.Token.ThrowIfCancellationRequested();
            switch (response.StatusCode)
            {
                case HttpStatusCode.TooManyRequests:
                    pacing.Limit(provider, response.Headers.RetryAfter);
                    return Fail(LookupIssue.RateLimited);
                case HttpStatusCode.NotFound: return Fail(LookupIssue.Missing);
                case HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden when api:
                    return Fail(LookupIssue.InvalidKey);
                case HttpStatusCode.OK: break;
                default:
                    return Fail((int)response.StatusCode >= 500 ? LookupIssue.Network : LookupIssue.InvalidResponse);
            }

            var headers = response.Content.Headers;
            string type = headers.ContentType?.MediaType?.ToLowerInvariant() ?? "";
            bool supported = image ? type is "image/png" or "image/jpeg"
                : type == "application/json" || (names && type == "application/sparql-results+json");
            int limit = Math.Min(maxBytes, image ? ImageLimit : JsonLimit);
            if (!supported || headers.ContentRange != null || headers.ContentEncoding.Count != 0 ||
                headers.ContentLength > limit) return Fail(image ? LookupIssue.InvalidImage : LookupIssue.InvalidResponse);
            if (headers.ContentLength > remaining) return Fail(LookupIssue.Limit);

            await using var body = await response.Content.ReadAsStreamAsync(deadline.Token).ConfigureAwait(false);
            using var memory = new MemoryStream();
            var buffer = ArrayPool<byte>.Shared.Rent(32768);
            try
            {
                while (true)
                {
                    int size = (int)Math.Min(buffer.Length, Math.Min(remaining, limit - memory.Length) + 1);
                    int n = await body.ReadAsync(buffer.AsMemory(0, size), deadline.Token).ConfigureAwait(false);
                    deadline.Token.ThrowIfCancellationRequested();
                    if (n == 0) break;
                    remaining -= n;
                    if (remaining < 0) return Fail(LookupIssue.Limit);
                    if (memory.Length + n > limit) return Fail(image ? LookupIssue.InvalidImage : LookupIssue.InvalidResponse);
                    memory.Write(buffer, 0, n);
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
            }
            if (memory.Length == 0 || (headers.ContentLength is long length && length != memory.Length))
                return Fail(LookupIssue.InvalidResponse);
            return new(LookupIssue.None, type, memory.ToArray());
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException)
        {
            token.ThrowIfCancellationRequested();
            return Fail(LookupIssue.Network);
        }
    }

    internal static bool ValidKey(string? key) => key is { Length: > 0 and <= 256 } &&
        key.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.');

    public void Dispose() => transport.Dispose();
}

// The coordinator serializes requests. Retain spacing and provider-specific
// cooldown across explicit retries, without keeping any keys or request data.
internal sealed class ProviderPacing(TimeProvider clock, TimeSpan spacing)
{
    private DateTimeOffset next;
    private readonly Dictionary<DetailsProvider, DateTimeOffset> resume = [];

    internal async Task<bool> ReserveAsync(DetailsProvider provider, CancellationToken token)
    {
        var now = clock.GetUtcNow();
        if (now < resume.GetValueOrDefault(provider)) return false;
        if (now < next) await Task.Delay(next - now, clock, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        next = clock.GetUtcNow() + spacing;
        return true;
    }

    internal void Limit(DetailsProvider provider, RetryConditionHeaderValue? header)
    {
        var now = clock.GetUtcNow();
        var wait = header?.Delta ?? (header?.Date - now) ?? TimeSpan.FromMinutes(1);
        var until = now + TimeSpan.FromSeconds(Math.Clamp(wait.TotalSeconds, 60, 86400));
        resume[provider] = until;
    }
}
