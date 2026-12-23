using System.Net;
using GameTierList.Core;

namespace GameTierList.Infrastructure;

public sealed class ReplayImporter
{
    private const int MaxRedirects = 4;
    private readonly Func<HttpMessageHandler> createHandler;
    private readonly TimeSpan timeout;

    // Windows can hold the first connection of a newly extracted copy for several
    // seconds, so the deadline leaves room for that as well as the page.
    public ReplayImporter() : this(CreateHandler, TimeSpan.FromSeconds(60)) { }

    internal ReplayImporter(Func<HttpMessageHandler> createHandler, TimeSpan timeout)
    {
        this.createHandler = createHandler;
        this.timeout = timeout;
    }

    // One isolated transport per import. Do not reuse stale connections or drain
    // redirect/error bodies in the background when a response is disposed.
    internal static SocketsHttpHandler CreateHandler() => new()
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        UseProxy = false,
        Credentials = null,
        ActivityHeadersPropagator = null,
        PooledConnectionLifetime = TimeSpan.Zero,
        MaxResponseDrainSize = 0,
        MaxResponseHeadersLength = 64
    };

    public async Task<ReplayResult> ImportAsync(string link, int year, int? gamesPlayed, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (gamesPlayed < 0)
            return new ReplayFailure(ReplayError.InvalidGamesPlayed);
        if (ReplayLink.ImportYear(link) is not int linkYear)
            return new ReplayFailure(ReplayError.InvalidLink);
        if (linkYear != year)
            return new ReplayFailure(ReplayError.YearMismatch);

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(timeout);
        try
        {
            using var transport = new HttpMessageInvoker(createHandler());
            var result = await RetrieveAsync(transport, new Uri(link), year, gamesPlayed, deadline.Token).ConfigureAwait(false);
            deadline.Token.ThrowIfCancellationRequested();
            return result;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException)
        {
            // HTTP exceptions can contain the shared URL. Only expose fixed error categories.
            cancellationToken.ThrowIfCancellationRequested();
            return new ReplayFailure(deadline.IsCancellationRequested ? ReplayError.ImportTimedOut : ReplayError.NetworkFailure);
        }
    }

    private static async Task<ReplayResult> RetrieveAsync(HttpMessageInvoker transport, Uri current,
        int year, int? gamesPlayed, CancellationToken token)
    {
        var visited = new HashSet<Uri>();
        while (visited.Add(current))
        {
            token.ThrowIfCancellationRequested();
            using var request = new HttpRequestMessage(HttpMethod.Get, current) { VersionPolicy = HttpVersionPolicy.RequestVersionExact };
            request.Headers.ConnectionClose = true;
            using var response = await transport.SendAsync(request, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();

            switch (response.StatusCode)
            {
                case HttpStatusCode.MovedPermanently:
                case HttpStatusCode.Found:
                case HttpStatusCode.SeeOther:
                case HttpStatusCode.TemporaryRedirect:
                case HttpStatusCode.PermanentRedirect:
                    if (visited.Count > MaxRedirects ||
                        !response.Headers.NonValidated.TryGetValues("Location", out var locations) || locations.Count != 1 ||
                        ReplayLink.Redirect(current, locations.First(), year) is not Uri next)
                        return new ReplayFailure(ReplayError.RedirectRejected);
                    current = next;
                    continue;
                case HttpStatusCode.Unauthorized:
                case HttpStatusCode.Forbidden:
                    return new ReplayFailure(ReplayError.AccessRequired);
                case HttpStatusCode.TooManyRequests:
                    return new ReplayFailure(ReplayError.RateLimited);
                case HttpStatusCode.OK:
                    break;
                default:
                    return new ReplayFailure(response.IsSuccessStatusCode ? ReplayError.UnsupportedPage : ReplayError.NetworkFailure);
            }

            var headers = response.Content.Headers;
            if (headers.ContentLength > SavedReplayPage.MaxBytes)
                return new ReplayFailure(ReplayError.PageTooLarge);
            if (!string.Equals(headers.ContentType?.MediaType, "text/html", StringComparison.OrdinalIgnoreCase) ||
                headers.ContentRange != null || headers.ContentEncoding.Count != 0)
                return new ReplayFailure(ReplayError.UnsupportedPage);

            // HttpMessageInvoker leaves the response body unbuffered. The reader also
            // enforces its byte budget for chunked bodies and untrusted length headers.
            await using var body = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            return await SavedReplayPage.ReadAsync(body, year, gamesPlayed, token).ConfigureAwait(false);
        }

        return new ReplayFailure(ReplayError.RedirectRejected);
    }
}
