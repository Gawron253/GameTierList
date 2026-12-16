using System.Net;
using System.Text;
using GameTierList.Core;
using GameTierList.Infrastructure.Data;
using Microsoft.Data.Sqlite;
using Xunit;

namespace GameTierList.Infrastructure.Tests;

public sealed class OnlineDetailsTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private const string Dummy = "fictional-example";
    private const string Api = "https://www.steamgriddb.com/api/v2/";
    private const string Png = "https://cdn2.steamgriddb.com/grid/portrait.png";

    private sealed class Progress : IProgress<LookupProgress>
    {
        internal readonly List<LookupProgress> Updates = [];
        public void Report(LookupProgress value) => Updates.Add(value);
    }

    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            send(request, token);
    }

    private static OnlineDetails Client(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) =>
        new(http => new WikidataNames(http), http => new SteamGridDb(http, _ => new Cover(new byte[Cover.ByteCount])),
            () => new Handler(send), new ProviderPacing(TimeProvider.System, TimeSpan.Zero));

    private static Task<HttpResponseMessage> Json(string text) => Task.FromResult(new HttpResponseMessage
    {
        Content = new StringContent(text, Encoding.UTF8, "application/json")
    });

    private static CollectionSnapshot Original() => CollectionSnapshot.FromPreview(new ReplayPreview(2026, [
        new(0, 40, false, false, 44, 13),
        new(1, 7, false, false, 0, 0),
        new(2, 2, true, false, null, null)
    ], 2));

    [Fact]
    public async Task KeyFreeLookupSendsOnlyMissingIdsAndNeverReplaysTheKey()
    {
        int calls = 0;
        var client = Client((request, _) =>
        {
            calls++;
            Assert.Null(request.Headers.Authorization);
            Assert.Equal("query-next.wikidata.org", request.RequestUri!.Host);
            string query = Uri.UnescapeDataString(request.RequestUri.Query);
            Assert.Contains("VALUES ?app { \"2\" }", query, StringComparison.Ordinal);
            Assert.DoesNotContain(Dummy, query, StringComparison.Ordinal);
            return Json("""
                {"results":{"bindings":[{"app":{"type":"literal","value":"2"},
                "item":{"type":"uri","value":"http://www.wikidata.org/entity/Q3"},
                "ids":{"type":"literal","value":"1"},
                "en":{"type":"literal","xml:lang":"en","value":"Echo"}}]}}
                """);
        });
        var snapshot = Original();
        var editor = new CollectionEditor(snapshot);
        editor.Rename(snapshot.Entries[0].GameId, "Hand edited");
        editor.FillMissing([new(7, "Existing", null)]);
        var mode = DetailsProvider.Wikidata;
        var requests = DetailRequest.Missing(editor.Entries, mode);
        Assert.Equal(new DetailRequest(2, true, false), Assert.Single(requests));
        var result = await client.FindAsync(requests, mode, Dummy, null, Token);
        Assert.Equal(LookupIssue.None, result.Issue);
        editor.FillMissing(result.Results);
        Assert.Equal(["Hand edited", "Existing", "Echo"], editor.Entries.Select(e => e.Title));
        Assert.False(editor.Entries[2].Included);
        await client.FindAsync(DetailRequest.Missing(editor.Entries, mode), mode, null, null, Token);
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task BatchesAreDeduplicatedAndStopOnRateLimit()
    {
        var calls = new List<string>();
        var progress = new Progress();
        var client = Client((request, _) =>
        {
            calls.Add(Uri.UnescapeDataString(request.RequestUri!.Query));
            return calls.Count == 1 ? Json("""{"results":{"bindings":[]}}""")
                : Task.FromResult(new HttpResponseMessage(HttpStatusCode.TooManyRequests));
        });
        DetailRequest[] requests = [.. Enumerable.Range(1, 62).Reverse().Select(i => new DetailRequest((uint)i, true, false)),
            new(2, true, false), new(4, false, true), new(0, true, false)];
        var report = await client.FindAsync(requests, DetailsProvider.Wikidata, null, progress, Token);
        Assert.Equal(LookupIssue.RateLimited, report.Issue);
        Assert.Equal(62, report.Unresolved);
        Assert.Equal(2, calls.Count);
        Assert.Contains("VALUES ?app { \"1\" \"2\"", calls[0], StringComparison.Ordinal);
        Assert.Contains("VALUES ?app { \"21\" \"22\"", calls[1], StringComparison.Ordinal);
        Assert.Equal(new LookupProgress(40, 62), progress.Updates[^1]);
    }

    [Fact]
    public async Task ExactSteamGridLookupAndPartialRetryPreserveChoicesAndCreditOffline()
    {
        var mode = DetailsProvider.SteamGridDb;
        var source = Original();
        var editor = new CollectionEditor(source);
        var chosen = new Cover(new byte[Cover.ByteCount]);
        editor.SetCover(source.Entries[0].GameId, chosen);
        editor.SetCover(source.Entries[2].GameId, chosen);
        editor.Rename(source.Entries[1].GameId, "Manual");
        editor.Rename(source.Entries[2].GameId, "Demo");
        var calls = new List<string>();
        int images = 0;
        var client = Client((request, _) =>
        {
            string url = request.RequestUri!.OriginalString;
            calls.Add(url);
            Assert.DoesNotContain(Dummy, url, StringComparison.Ordinal);
            if (url == Png)
            {
                Assert.Null(request.Headers.Authorization);
                images++;
                if (images == 1) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
                var pic = new ByteArrayContent([20]);
                pic.Headers.ContentType = new("image/png");
                return Task.FromResult(new HttpResponseMessage { Content = pic });
            }
            Assert.Equal(Dummy, request.Headers.Authorization?.Parameter);
            if (url == Api + "games/steam/40") return Json("""{"success":true,"data":{"id":17,"name":"Echo"}}""");
            Assert.StartsWith(Api + "grids/steam/7?", url, StringComparison.Ordinal);
            return Json($$"""{"success":true,"data":[{"id":312,"url":"{{Png}}"}]}""");
        });
        var first = await client.FindAsync(DetailRequest.Missing(editor.Entries, mode), mode, Dummy, null, Token);
        Assert.Equal(LookupIssue.Missing, first.Issue);
        Assert.Equal(1, first.Unresolved);
        editor.FillMissing(first.Results);
        var remaining = DetailRequest.Missing(editor.Entries, mode);
        Assert.Equal(new DetailRequest(7, false, true), Assert.Single(remaining));
        var second = await client.FindAsync(remaining, mode, Dummy, null, Token);
        editor.FillMissing(second.Results);
        Assert.Equal(0, second.Unresolved);
        Assert.Equal(5, calls.Count);
        Assert.Empty(DetailRequest.Missing(editor.Entries, mode));
        Assert.Equal(312L, editor.Entries[1].Cover!.SteamGridId);
        Assert.Equal(["Echo", "Manual", "Demo"], editor.Entries.Select(e => e.Title));
        Assert.Equal(source.Entries.Select(e => (e.GameId, e.Included, e.Observation)),
            editor.Entries.Select(e => (e.GameId, e.Included, e.Observation)));

        var folder = Directory.CreateTempSubdirectory("gtl-credit-");
        try
        {
            string path = Path.Combine(folder.FullName, "test.gamerank");
            new CollectionStore().SaveNew(path, editor.Snapshot(false), Token);
            Assert.DoesNotContain(Dummy, Encoding.UTF8.GetString(File.ReadAllBytes(path)), StringComparison.Ordinal);
            Assert.DoesNotContain("steamgriddb.com", Encoding.UTF8.GetString(File.ReadAllBytes(path)), StringComparison.Ordinal);
            using (var db = new SqliteConnection($"Data Source={path};Mode=ReadOnly;Pooling=False"))
            {
                db.Open();
                using var command = db.CreateCommand();
                command.CommandText = "PRAGMA user_version";
                Assert.Equal(3L, command.ExecuteScalar());
            }
            var reopened = CollectionStore.Open(path, Token);
            Assert.Equal<CollectionEntry>(editor.Entries, reopened.Entries);
            Assert.Equal(312L, reopened.Entries[1].Cover!.SteamGridId);
            Assert.Null(reopened.Entries[0].Cover!.SteamGridId);
            var copy = new CollectionEditor(reopened);
            copy.SetCover(reopened.Entries[1].GameId, chosen);
            Assert.Null(copy.Entries[1].Cover!.SteamGridId);
            copy.Undo();
            Assert.Equal(312L, copy.Entries[1].Cover!.SteamGridId);
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public async Task CancellationDiscardsPartialResultsAndBlocksSimultaneousLookup()
    {
        var signal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int calls = 0;
        var client = Client(async (_, token) =>
        {
            if (++calls == 1) return await Json("""{"success":true,"data":{"id":1,"name":"Partial"}}""");
            signal.SetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            throw new InvalidOperationException();
        });
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var mode = DetailsProvider.SteamGridDb;
        DetailRequest[] needed = [new(4, true, false), new(2, true, false)];
        var running = client.FindAsync(needed, mode, Dummy, null, cancel.Token);
        await signal.Task.WaitAsync(TimeSpan.FromSeconds(5), Token);
        var blocked = await client.FindAsync(needed, mode, Dummy, null, Token);
        Assert.Empty(blocked.Results);
        Assert.Equal(LookupIssue.Limit, blocked.Issue);
        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running);
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task NewAttemptCanReachIdsBeyondAnEntirePageOfMisses()
    {
        int calls = 0;
        var client = Client((request, _) =>
        {
            calls++;
            if (calls == 601)
            {
                Assert.Equal(Api + "games/steam/601", request.RequestUri!.OriginalString);
                return Json("""{"success":true,"data":{"id":77,"name":"Last game"}}""");
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        });
        var requests = Enumerable.Range(1, 601).Select(i => new DetailRequest((uint)i, true, false)).ToArray();
        var report = await client.FindAsync(requests, DetailsProvider.SteamGridDb, Dummy, null, Token);
        Assert.Equal(600, calls);
        Assert.Equal(LookupIssue.Limit, report.Issue);
        Assert.Empty(report.Results);
        var retry = await client.FindAsync(requests, DetailsProvider.SteamGridDb, Dummy, null, Token);
        Assert.Equal(601u, Assert.Single(retry.Results).AppId);
        Assert.Equal(600, retry.Unresolved);
    }

    [Fact]
    public async Task NoTransportForAbsentKeyOrCompleteCollection()
    {
        var client = Client((_, _) => throw new InvalidOperationException());
        var missing = await client.FindAsync([new(7, true, false)], DetailsProvider.SteamGridDb, " ", null, Token);
        Assert.Equal(LookupIssue.InvalidKey, missing.Issue);
        var complete = await client.FindAsync([], DetailsProvider.SteamGridDb, null, null, Token);
        Assert.Equal(LookupIssue.None, complete.Issue);
    }
}
