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

    private static string Headline(string number, int year = 2026) =>
        $"<div><div>STEAM REPLAY <div>{year}</div></div><div><div>{number}</div><div>Games Played</div></div></div>";

    private const string Slot = """<section><!--$?--><template id="B:a"></template><!--/$--></section>""";
    private const string Completion = """<script>$RC("B:a","S:b")</script>""";

    private static string Streamed(string count) => Slot + $"""
        <div hidden id="S:b">
          <div><div><span>Player</span></div>STEAM REPLAY<!-- -->2026</div>
          <div>
            <div><span>Player</span>STEAM REPLAY<!-- -->2026</div>
            <div><div>{count}</div><div>Games Played</div><div>Other statistics</div></div>
          </div>
        </div>
        """ + Completion;

    private static async Task<ReplayResult> Read(string html, int? count = 2, int year = 2026)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(html));
        return await SavedReplayPage.ReadAsync(stream, year, count, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ReadsOnlyAnnualStatsAndPreservesAbsentMetadata()
    {
        var unrelated = Query().Replace("\"Get\"", "\"achievements\"", StringComparison.Ordinal);
        var html = $"""
            <!doctype html><meta charset="utf-8"><img src="https://invalid.invalid/no.png">
            <script>throw new Error('inert');</script>
            <script type="application/json">{Annual}</script>
            {Headline("2")}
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
        var html = Headline(number) + Script(Query());
        var preview = Assert.IsType<ReplayPreview>(await Read(html, null));
        Assert.Equal(expected, preview.Comparison);
        Assert.Equal(expected == CountComparison.Match, preview.CanAcceptAutomatically);
    }

    [Fact]
    public async Task ManualCountCannotHideVisibleMismatch()
    {
        var heading = Headline("1");
        var failure = Assert.IsType<ReplayFailure>(await Read(heading + Script(Query()), 2));
        Assert.Equal(ReplayError.CountConflict, failure.Error);
        Assert.Equal((1, 2, 2), failure.ConflictingCounts);
    }

    [Theory]
    [InlineData("2", CountComparison.Match)]
    [InlineData("3", CountComparison.Mismatch)]
    [InlineData("?", CountComparison.Unavailable)]
    public async Task StreamedAnnualHeadlineIgnoresBannerAndOtherYears(string number, CountComparison expected)
    {
        var html = Headline("9", 2025) + Streamed(number) + Script(Query());
        var preview = Assert.IsType<ReplayPreview>(await Read(html, null));
        Assert.Equal(expected, preview.Comparison);
        Assert.Equal(expected == CountComparison.Match, preview.CanAcceptAutomatically);
        Assert.False(preview.IsManualCountOnly);
        Assert.Equal<uint>([9, 4], preview.Regular.Select(row => row.AppId));
    }

    [Fact]
    public async Task StreamedMismatchCannotBeOverriddenByManualCount()
    {
        var failure = Assert.IsType<ReplayFailure>(await Read(Streamed("3") + Script(Query()), 2));
        Assert.Equal(ReplayError.CountConflict, failure.Error);
        Assert.Equal((3, 2, 2), failure.ConflictingCounts);
    }

    [Theory]
    [InlineData(Slot, "")]
    [InlineData(Slot, Slot + Slot)]
    [InlineData(Slot, "<aside>" + Slot + "</aside>")]
    [InlineData("<section>", "<section hidden>")]
    [InlineData("<!--$?-->", "<!--$!-->")]
    [InlineData("<!--/$-->", "")]
    [InlineData(Completion, "")]
    [InlineData(Completion, "<script>$RC(\"B:a\",\"S:c\")</script>")]
    [InlineData(Completion, "<script>$RC(\"B:f\",\"S:b\")</script>")]
    [InlineData(Completion, Completion + Completion)]
    [InlineData(Completion, Completion + "<div hidden id='S:c'></div><script>$RC(\"B:a\",\"S:c\")</script>")]
    [InlineData(Completion, Completion + "<div id='S:b'></div>")]
    [InlineData("<script>", "<script src='unused.js'>")]
    [InlineData("<script>", "<script type='application/json'>")]
    [InlineData("<script>", "<script>if(false) ")]
    [InlineData("<div hidden", "<div id='S:b'></div><div hidden")]
    [InlineData("<div hidden", "<div inert hidden")]
    [InlineData("<div hidden", "<div style='display:none' hidden")]
    [InlineData("<div><div>", "<div><div hidden>")]
    [InlineData("<div>Games Played", "<div aria-hidden='true'>Games Played")]
    [InlineData("2026", "2025")]
    [InlineData("<!-- -->", "<!-- unrelated -->")]
    public async Task UnverifiedStreamedHeadlineCannotMatchOrConflict(string before, string after)
    {
        string Alter(string count) => Streamed(count).Replace(before, after, StringComparison.Ordinal);
        Assert.NotEqual(Streamed("2"), Alter("2"));
        Assert.NotEqual(Streamed("3"), Alter("3"));
        var missing = Assert.IsType<ReplayPreview>(await Read(Alter("2") + Script(Query()), null));
        Assert.Equal(CountComparison.Unavailable, missing.Comparison);
        Assert.False(missing.CanAcceptAutomatically);
        var manual = Assert.IsType<ReplayPreview>(await Read(Alter("3") + Script(Query()), 2));
        Assert.True(manual.IsManualCountOnly);
        Assert.False(manual.CanAcceptAutomatically);
    }

    [Fact]
    public async Task AlreadyPlacedStatisticsWithSplitYearNeedNoStreamMarker()
    {
        const string placed = """
            <section><div><span>Player</span>STEAM REPLAY<!-- -->2026</div>
            <div><div>2</div><div>Games Played</div></div></section>
            """;
        var preview = Assert.IsType<ReplayPreview>(await Read(placed + Script(Query()), null));
        Assert.Equal(2, preview.GamesPlayed);
        Assert.True(preview.CanAcceptAutomatically);
    }

    [Fact]
    public async Task StreamedAndStaticHeadlinesTogetherRequireReview()
    {
        var preview = Assert.IsType<ReplayPreview>(await Read(Headline("2") + Streamed("3") + Script(Query()), null));
        Assert.Equal(CountComparison.Unavailable, preview.Comparison);
        Assert.False(preview.CanAcceptAutomatically);
    }

    [Fact]
    public async Task HiddenCountCannotCertifyAnUnreadableHeadline()
    {
        const string markup = "<div><span>2</span></div><div>Games Played</div><div hidden><div>1</div><div>Games Played</div></div>";
        const string one = """{"game_summary":[{"appid":9,"demo":false,"playtest":false}]}""";
        var preview = Assert.IsType<ReplayPreview>(await Read(markup + Script(Query(one)), null));
        Assert.Equal(CountComparison.Unavailable, preview.Comparison);
        Assert.False(preview.CanAcceptAutomatically);
    }

    [Theory]
    [InlineData("<div hidden>{0}</div>")]
    [InlineData("<div inert>{0}</div>")]
    [InlineData("<div aria-hidden='true'>{0}</div>")]
    [InlineData("<section style='DISPLAY: none !important'>{0}</section>")]
    [InlineData("<div style='visibility:hidden'>{0}</div>")]
    [InlineData("<noscript>{0}</noscript>")]
    [InlineData("<template>{0}</template>")]
    [InlineData("<aside>{0}</aside>")]
    public async Task InactiveCountsCannotMatchOrConflict(string wrapper)
    {
        string Wrap(string count) => wrapper.Replace("{0}", Headline(count), StringComparison.Ordinal);
        var only = Assert.IsType<ReplayPreview>(await Read(Wrap("2") + Script(Query()), null));
        Assert.Equal(CountComparison.Unavailable, only.Comparison);
        var valid = Assert.IsType<ReplayPreview>(await Read(Wrap("3") + Headline("2") + Script(Query()), 2));
        Assert.True(valid.CanAcceptAutomatically);
    }

    [Fact]
    public async Task UnrelatedAndEarlierYearCountsCannotMatchOrConflict()
    {
        var noise = Headline("2", 2025) + "<div>2</div><div>Games Played</div>";
        var missing = Assert.IsType<ReplayPreview>(await Read(noise + Script(Query()), null));
        Assert.Equal(CountComparison.Unavailable, missing.Comparison);
        var mismatch = Assert.IsType<ReplayPreview>(await Read(noise + Headline("3") + Script(Query()), 3));
        Assert.Equal(CountComparison.Mismatch, mismatch.Comparison);
        Assert.Equal(3, mismatch.GamesPlayed);
        Assert.False(mismatch.CanAcceptAutomatically);
    }

    [Fact]
    public async Task WrappedAnnualNumberCannotBeOverriddenByManualOrHiddenCount()
    {
        var html = Headline("<span>3</span>") + "<div hidden><div>2</div><div>Games Played</div></div>" + Script(Query());
        var preview = Assert.IsType<ReplayPreview>(await Read(html, null));
        Assert.Equal(CountComparison.Mismatch, preview.Comparison);
        Assert.Equal(3, preview.GamesPlayed);
        var failure = Assert.IsType<ReplayFailure>(await Read(html, 2));
        Assert.Equal(ReplayError.CountConflict, failure.Error);
        Assert.Equal((3, 2, 2), failure.ConflictingCounts);
    }

    [Theory]
    [InlineData("2")]
    [InlineData("3")]
    [InlineData("?")]
    public async Task MultipleHeadlinesRequireReviewEvenWhenCountsAgree(string other)
    {
        var html = Headline("2") + Headline(other) + Script(Query());
        var preview = Assert.IsType<ReplayPreview>(await Read(html, null));
        Assert.Equal(CountComparison.Unavailable, preview.Comparison);
        Assert.False(preview.CanAcceptAutomatically);
        var manual = Assert.IsType<ReplayPreview>(await Read(html, 2));
        Assert.False(manual.CanAcceptAutomatically);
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
    public async Task CachedYearsSelectOnlyOneMatchingQuery()
    {
        var older = Query("""{"game_summary":[{"appid":41,"demo":false,"playtest":false}]}""", 2025);
        var html = Headline("1", 2025) + Headline("2") + Script(older + "," + Query());
        var current = Assert.IsType<ReplayPreview>(await Read(html, null));
        Assert.Equal<uint>([9, 4], current.Regular.Select(row => row.AppId));
        Assert.Equal(2, current.GamesPlayed);
        Assert.True(current.CanAcceptAutomatically);
        var prior = Assert.IsType<ReplayPreview>(await Read(html, null, 2025));
        Assert.Equal(41u, Assert.Single(prior.Regular).AppId);
        Assert.Equal(1, prior.GamesPlayed);
        Assert.True(prior.CanAcceptAutomatically);
        Assert.Equal(new ReplayFailure(ReplayError.YearMismatch), await Read(html, null, 2024));
        Assert.Equal(new ReplayFailure(ReplayError.AmbiguousPage),
            await Read(Script(Query() + "," + older + "," + Query())));
    }

    [Theory]
    [InlineData("<form hidden><input type=password></form>")]
    [InlineData("<form><input type=password hidden></form>")]
    [InlineData("<form style='display: none'><input type=password></form>")]
    [InlineData("<noscript><form><input type=password></form></noscript>")]
    [InlineData("<input type=password>")]
    public async Task InactiveOrUnrelatedPasswordFieldDoesNotIndicateSignIn(string field)
    {
        var preview = Assert.IsType<ReplayPreview>(await Read(field + Headline("2") + Script(Query())));
        Assert.True(preview.CanAcceptAutomatically);
        Assert.Equal(new ReplayFailure(ReplayError.UnsupportedPage), await Read(field));
    }

    [Theory]
    [InlineData("\"sample\",2026", "\"sample\"")]
    [InlineData("\"sample\",2026", "\"sample\",\"2026\"")]
    [InlineData("\"sample\",2026", "null,2026")]
    [InlineData("\"sample\",2026", "\"sample\",0")]
    [InlineData("\"year\":2026", "\"year\":\"2026\"")]
    [InlineData("\"status\":\"success\"", "\"status\":\"error\"")]
    [InlineData("\"eResult\":1", "\"eResult\":2")]
    public async Task UnsupportedSchemaOrServiceErrorIsNotEvidenceOfAccessDenialOrWrongYear(string before, string after)
    {
        var invalid = Query().Replace(before, after, StringComparison.Ordinal);
        Assert.NotEqual(Query(), invalid);
        Assert.Equal(new ReplayFailure(ReplayError.UnsupportedPage), await Read(Script(invalid)));
    }

    [Fact]
    public async Task InvalidInputPrecedesPageInspection()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(Headline("2") + Script(Query())));
        var token = TestContext.Current.CancellationToken;
        Assert.Equal(new ReplayFailure(ReplayError.InvalidGamesPlayed), await SavedReplayPage.ReadAsync(stream, 2026, -1, token));
        Assert.Equal(0, stream.Position);
        Assert.Equal(new ReplayFailure(ReplayError.InvalidYear), await SavedReplayPage.ReadAsync(stream, 0, null, token));
        Assert.Equal(0, stream.Position);
    }

    [Fact]
    public async Task LocalizedLabelDoesNotVerifyManualCountOrAssumeMissingFlags()
    {
        const string rows = """{"game_summary":[{"appid":9,"demo":false,"playtest":false},{"appid":5,"playtest":true},{"appid":6}]}""";
        var html = Headline("1").Replace("Games Played", "Gry rozegrane", StringComparison.Ordinal) + Script(Query(rows));
        var preview = Assert.IsType<ReplayPreview>(await Read(html, null));
        Assert.Equal(CountComparison.Unavailable, preview.Comparison);
        Assert.Equal<uint>([5, 6], preview.Unknown.Select(row => row.AppId));
        var manual = Assert.IsType<ReplayPreview>(await Read(html, 1));
        Assert.Equal(1, manual.GamesPlayed);
        Assert.False(manual.CanAcceptAutomatically);
    }

    [Fact]
    public async Task EmbeddedDetailCoverageUsesDistinctAnnualIdsForEachField()
    {
        // Normalized, synthetic candidates only. Their shape is not a Steam schema claim.
        const string store = """
            {"queryKey":["YIR","storeitems"],"state":{"data":[
              {"appid":4,"title":"Echo","landscape":"wide"},
              {"appid":9,"title":"Echo","portrait":"tall"},
              {"appid":9,"title":"Echo","portrait":"tall"},
              {"appid":6,"title":" ","portrait":"tall"},
              {"appid":2,"title":"Sample demo","portrait":""},
              {"appid":99,"title":"Outside the year","portrait":"tall"}
            ]}}
            """;
        const string annual = """
            {"game_summary":[
              {"appid":9,"demo":false,"playtest":false},
              {"appid":2,"demo":true,"playtest":false},
              {"appid":6,"demo":false,"playtest":true},
              {"appid":4,"demo":false,"playtest":false},
              {"appid":8}
            ]}
            """;
        var preview = Assert.IsType<ReplayPreview>(await Read(Script(store + "," + Query(annual))));
        var ids = preview.Regular.Concat(preview.Demos).Concat(preview.Playtests).Concat(preview.Unknown)
            .OrderBy(row => row.SourceOrdinal).Select(row => row.AppId).ToArray();
        Assert.Equal<uint>([9, 2, 6, 4, 8], ids);

        using var details = JsonDocument.Parse(store);
        var records = details.RootElement.GetProperty("state").GetProperty("data").EnumerateArray()
            .ToLookup(item => item.GetProperty("appid").GetUInt32());
        uint[] Covered(string field) => ids.Where(id => records[id].Any(item =>
            item.TryGetProperty(field, out var value) && !string.IsNullOrWhiteSpace(value.GetString()))).ToArray();

        Assert.Equal<uint>([9, 2, 4], Covered("title"));
        Assert.Equal<uint>([9, 6], Covered("portrait"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("<link rel='stylesheet' href='page_files/styles.css'><img src='page_files/header.jpg'>")]
    public async Task OptionalCompanionResourcesDoNotDetermineAnnualMembership(string extra)
    {
        var page = "<!doctype html><html><body>" + extra + Headline("2") + Script(Query()) + "</body></html>";
        var preview = Assert.IsType<ReplayPreview>(await Read(page, null));
        Assert.Equal<uint>([9, 4], preview.Regular.Select(row => row.AppId));
        Assert.Equal(6u, Assert.Single(preview.Playtests).AppId);
        Assert.Equal(2, preview.GamesPlayed);
        Assert.True(preview.CanAcceptAutomatically);
    }

    [Fact]
    public async Task InactiveOrAmbiguousFieldsWithinOneHeadlineCannotCertifyCount()
    {
        var heading = Headline("2");
        foreach (var html in new[]
        {
            Headline("<span hidden>2</span>"),
            heading.Replace(">Games Played", " hidden>Games Played", StringComparison.Ordinal),
            heading.Replace(">2026", " hidden>2026", StringComparison.Ordinal),
            heading.Replace("Games Played</div>", "Games Played</div><div>3</div><div>Games Played</div>", StringComparison.Ordinal)
        })
        {
            var preview = Assert.IsType<ReplayPreview>(await Read(html + Script(Query()), null));
            Assert.Equal(CountComparison.Unavailable, preview.Comparison);
            Assert.False(preview.CanAcceptAutomatically);
        }
    }

    [Fact]
    public async Task ManualOnlyComparisonNeedsReview()
    {
        var manual = Assert.IsType<ReplayPreview>(await Read(Script(Query()), 2));
        Assert.Equal(2, manual.GamesPlayed);
        Assert.True(manual.IsManualCountOnly);
        Assert.False(manual.CanAcceptAutomatically);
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
            $"<!--{script}-->", $"<template>{script}</template>", $"<textarea>{script}</textarea>", $"<noscript>{script}</noscript>",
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
    public async Task TooManyShallowElementsRejectAnOtherwiseValidPage()
    {
        var html = Script(Query()) + string.Concat(Enumerable.Repeat("<br>", 150_001));
        Assert.Equal(new ReplayFailure(ReplayError.PageTooLarge), await Read(html));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task NonSeekableStreamsHonorExactByteBudget(int excess)
    {
        var bytes = new byte[SavedReplayPage.MaxBytes + excess];
        var start = Encoding.UTF8.GetBytes(Script(Query()) + "<!--");
        start.CopyTo(bytes, 0);
        Array.Fill(bytes, (byte)' ', start.Length, bytes.Length - start.Length);
        "-->"u8.CopyTo(bytes.AsSpan(bytes.Length - 3));
        using var stream = new ForwardOnly(bytes);
        var result = await SavedReplayPage.ReadAsync(stream, 2026, 2, TestContext.Current.CancellationToken);
        if (excess > 0)
            Assert.Equal(new ReplayFailure(ReplayError.PageTooLarge), result);
        else
            Assert.Equal<uint>([9, 4], Assert.IsType<ReplayPreview>(result).Regular.Select(row => row.AppId));
    }

    private sealed class ForwardOnly(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CancellationDuringReadOrAtEndCannotReturnAPreview(bool atEnd)
    {
        using var cancellation = new CancellationTokenSource();
        using var stream = new CancelOnRead(Encoding.UTF8.GetBytes(Script(Query())), cancellation, atEnd);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            SavedReplayPage.ReadAsync(stream, 2026, 2, cancellation.Token));
        Assert.True(cancellation.IsCancellationRequested);
    }

    private sealed class CancelOnRead(byte[] bytes, CancellationTokenSource cancellation, bool atEnd) : MemoryStream(bytes)
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            int read = Read(buffer.Span);
            if (!atEnd || read == 0)
                cancellation.Cancel();
            return ValueTask.FromResult(read);
        }
    }
}
