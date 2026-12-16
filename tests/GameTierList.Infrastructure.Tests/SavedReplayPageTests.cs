using System.Text;
using System.Text.Json;
using GameTierList.Core;
using Xunit;

namespace GameTierList.Infrastructure.Tests;

public sealed class SavedReplayPageTests
{
    private const string Annual = """
        {"games":[{"appid":99}],"months":[{"game_summary":[{"appid":77}]}],
         "game_summary":[{"appid":9,"demo":false,"playtest":false,"total_sessions":2},
                         {"appid":2,"demo":true,"playtest":false},
                         {"appid":6,"demo":false,"playtest":true},
                         {"appid":4,"demo":false,"playtest":false}]}
        """;

    private static string Query(string annual = Annual, int year = 2026) =>
        JsonSerializer.Serialize(new
        {
            queryKey = new object[] { "YIR", "Get", "sample", year },
            state = new
            {
                status = "success",
                data = new { eResult = 1, privacy_state = 3, stats = new { year, playtime_stats = JsonSerializer.Deserialize<JsonElement>(annual) } }
            }
        });

    private static string Script(string queries)
    {
        var payload = JsonSerializer.Serialize(new
        {
            route = "/replay/:steamid/:year",
            renderContext = new { queryData = "{\"queries\":[" + queries + "]}" }
        });
        return $"<script type='application/json' id='valve-ssr-data'>{payload}</script>";
    }

    private static async Task<ReplayResult> Read(string html, int? count = 2)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(html));
        return await SavedReplayPage.ReadAsync(stream, 2026, count, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ReadsOnlyAnnualStatsAndPreservesAbsentMetadata()
    {
        var unrelated = Query().Replace("\"Get\"", "\"achievements\"", StringComparison.Ordinal);
        var html = $"""
            <!doctype html><meta charset="utf-8"><img src="https://invalid.invalid/no.png">
            <script>throw new Error('inert');</script>
            <script type="application/json">{Annual}</script>
            {Script(unrelated + "," + Query())}
            """;

        var preview = Assert.IsType<ReplayPreview>(await Read(html));
        Assert.Equal(2026, preview.Year);
        Assert.Equal<ReplayGame>([new(0, 9, false, false, null, 2), new(3, 4, false, false, null, null)], preview.Regular);
        Assert.Equal(2u, Assert.Single(preview.Demos).AppId);
        Assert.Equal(6u, Assert.Single(preview.Playtests).AppId);
        Assert.True(preview.CanAcceptAutomatically);
    }

    [Theory]
    [InlineData("2", CountComparison.Match)]
    [InlineData("1", CountComparison.Mismatch)]
    [InlineData("?", CountComparison.Unavailable)]
    public async Task ComparesDisplayedEnglishCountWithoutGuessing(string number, CountComparison expected)
    {
        var html = $"<div><div>{number}</div><div>Games Played</div></div>" + Script(Query());
        var preview = Assert.IsType<ReplayPreview>(await Read(html, null));
        Assert.Equal(expected, preview.Comparison);
        Assert.Equal(expected == CountComparison.Match, preview.CanAcceptAutomatically);
    }

    [Fact]
    public async Task ManualCountCannotHideVisibleMismatch()
    {
        const string heading = "<div>1</div><div>Games Played</div>";
        Assert.Equal(new ReplayFailure(ReplayError.CountConflict), await Read(heading + Script(Query()), 2));
    }

    [Fact]
    public async Task RejectsWrongRouteOrConflictingYear()
    {
        var html = Script(Query()).Replace("/replay/", "/store/", StringComparison.Ordinal);
        Assert.Equal(new ReplayFailure(ReplayError.UnsupportedPage), await Read(html));
        var query = Query().Replace("\"year\":2026", "\"year\":2024", StringComparison.Ordinal);
        Assert.Equal(new ReplayFailure(ReplayError.YearMismatch), await Read(Script(query)));
    }

    [Fact]
    public async Task MoreThanTenGamesSurviveCountDrift()
    {
        uint[] expected = [17, 16, 23, 8, 41, 5, 1, 13, 30, 2, 6, 12];
        var annual = JsonSerializer.Serialize(new
        {
            games = expected.Take(10).Select(appid => new { appid }),
            game_summary = expected.Select(appid => new { appid, demo = false, playtest = false })
        });
        var preview = Assert.IsType<ReplayPreview>(await Read(Script(Query(annual)), 10));
        Assert.Equal(expected, preview.Regular.Select(row => row.AppId));
        Assert.Equal(CountComparison.Mismatch, preview.Comparison);
        Assert.False(preview.CanAcceptAutomatically);
    }

    [Fact]
    public async Task RejectsMissingAnnualArrayDespiteMonthlySummary()
    {
        var query = Query("""{"months":[{"game_summary":[{"appid":1}]}]}""");
        Assert.Equal(new ReplayFailure(ReplayError.MissingSummary), await Read(Script(query)));
    }

    [Fact]
    public async Task RejectsUnselectedYearAndAmbiguousPages()
    {
        Assert.Equal(new ReplayFailure(ReplayError.YearMismatch), await Read(Script(Query(year: 2025))));
        Assert.Equal(new ReplayFailure(ReplayError.AmbiguousPage), await Read(Script(Query() + "," + Query())));
        Assert.Equal(new ReplayFailure(ReplayError.AmbiguousPage), await Read(Script(Query()) + Script(Query())));
    }

    [Fact]
    public async Task DuplicateKeysCannotOverrideTheYear()
    {
        var query = Query().Replace("\"year\":2026", "\"year\":2025,\"year\":2026", StringComparison.Ordinal);
        Assert.Equal(new ReplayFailure(ReplayError.UnsupportedPage), await Read(Script(query)));
    }

    [Fact]
    public async Task AnnualFieldDriftCannotExposePartialRows()
    {
        var annual = """{"game_summary":[{"appid":1,"demo":false,"playtest":false},{"appid":1}]}""";
        Assert.Equal(new ReplayFailure(ReplayError.DuplicateAppId, 1), await Read(Script(Query(annual)), 1));
        var query = Query().Replace("\"eResult\"", "\"changed\"", StringComparison.Ordinal);
        Assert.Equal(new ReplayFailure(ReplayError.UnsupportedPage), await Read(Script(query)));
    }

    [Fact]
    public async Task InvalidUtf8CannotCorruptThePreview()
    {
        using var stream = new MemoryStream([0xff, 0x80, .. Encoding.UTF8.GetBytes(Script(Query()))]);
        Assert.Equal(new ReplayFailure(ReplayError.UnsupportedPage),
            await SavedReplayPage.ReadAsync(stream, 2026, 2, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task SignInAndDeniedResponsesDoNotExposeRows()
    {
        Assert.Equal(new ReplayFailure(ReplayError.AccessRequired), await Read("<form><input type=password></form>"));
        Assert.Equal(new ReplayFailure(ReplayError.AccessRequired),
            await Read(Script("""{"queryKey":["YIR","Get","sample",2026],"state":{"status":"success","data":{"eResult":15,"privacy_state":0}}}""")));
        Assert.Equal(new ReplayFailure(ReplayError.AccessRequired),
            await Read(Script(Query().Replace("\"eResult\":1", "\"eResult\":15", StringComparison.Ordinal))));
    }

    [Fact]
    public async Task RejectsLookalikeScriptsAndInactiveContent()
    {
        var script = Script(Query());
        foreach (var html in new[]
        {
            $"<!--{script}-->", $"<template>{script}</template>", $"<textarea>{script}</textarea>",
            script.Replace("<script ", "<script src='elsewhere.js' ", StringComparison.Ordinal),
            script.Replace("valve-ssr-data", "other-data", StringComparison.Ordinal),
            script.Replace("</script>", " + compute();</script>", StringComparison.Ordinal),
            $"<script>const text = '{script}';</script>"
        })
            Assert.Equal(new ReplayFailure(ReplayError.UnsupportedPage), await Read(html));
    }

    [Theory]
    [InlineData("<html></html>")]
    [InlineData("<script id='valve-ssr-data' type='application/json'>invalid</script>")]
    [InlineData("<script id='valve-ssr-data' type='application/json'>{}</script>")]
    public async Task MissingOrMalformedDataIsUnsupported(string html)
    {
        Assert.Equal(new ReplayFailure(ReplayError.UnsupportedPage), await Read(html));
    }

    [Fact]
    public async Task RejectsExcessiveDepthOrSize()
    {
        var deep = new string('[', 80) + new string(']', 80);
        Assert.Equal(new ReplayFailure(ReplayError.UnsupportedPage), await Read(Script(Query() + "," + deep)));
        Assert.Equal(new ReplayFailure(ReplayError.PageTooLarge), await Read(string.Concat(Enumerable.Repeat("<div>", 150)) + Script(Query())));
        using var stream = new MemoryStream(new byte[SavedReplayPage.MaxBytes + 1]);
        Assert.Equal(new ReplayFailure(ReplayError.PageTooLarge),
            await SavedReplayPage.ReadAsync(stream, 2026, 2, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task CancellationDuringReadCannotReturnAPreview()
    {
        using var cancellation = new CancellationTokenSource();
        using var stream = new CancelOnRead(Encoding.UTF8.GetBytes(Script(Query())), cancellation);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            SavedReplayPage.ReadAsync(stream, 2026, 2, cancellation.Token));
    }

    private sealed class CancelOnRead(byte[] bytes, CancellationTokenSource cancellation) : MemoryStream(bytes)
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var read = base.ReadAsync(buffer, cancellationToken);
            cancellation.Cancel();
            return read;
        }
    }
}
