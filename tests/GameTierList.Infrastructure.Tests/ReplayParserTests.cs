using GameTierList.Core;
using Xunit;

namespace GameTierList.Infrastructure.Tests;

public sealed class ReplayParserTests
{
    private const string Example = """
        {
          "year": 2026,
          "games": [{"appid": 42}],
          "months": [{"game_summary": [{"appid": 314}]}],
          "game_summary": [
            {"appid": 902, "demo": false, "playtest": false, "total_playtime_percentagex100": 1250, "total_sessions": 3},
            {"appid": 45, "demo": true, "playtest": false},
            {"appid": 17, "demo": false, "playtest": false},
            {"appid": 68, "demo": false, "playtest": true}
          ]
        }
        """;

    [Fact]
    public void AnnualRowsRetainOrdinalsFlagsAndStatsWithoutStoreMetadata()
    {
        var preview = Assert.IsType<ReplayPreview>(ReplayParser.Parse(Example, gamesPlayed: 2));

        Assert.Equal(2026, preview.Year);
        Assert.Equal(2, preview.GamesPlayed);
        Assert.Equal(CountComparison.Match, preview.Comparison);
        Assert.True(preview.CanAcceptAutomatically);
        Assert.Equal<ReplayGame>([
            new(0, 902, false, false, 1250, 3),
            new(2, 17, false, false, null, null)
        ], preview.Regular);
        Assert.Equal(new ReplayGame(1, 45, true, false, null, null), Assert.Single(preview.Demos));
        Assert.Equal(new ReplayGame(3, 68, false, true, null, null), Assert.Single(preview.Playtests));
        Assert.Empty(preview.Unknown);
    }

    [Fact]
    public void OnlyAnnualArrayDeterminesMembershipAndOrderBeyondTopTen()
    {
        const string json = """
            {
              "games": [
                {"appid": 18}, {"appid": 4}, {"appid": 89}, {"appid": 77}, {"appid": 51},
                {"appid": 3}, {"appid": 11}, {"appid": 35}, {"appid": 6}, {"appid": 42}
              ],
              "months": [{"game_summary": [{"appid": 3}, {"appid": 314}]}],
              "game_summary": [
                {"playtest": false, "extra": {}, "demo": false, "appid": 89},
                {"appid": 66, "demo": true, "playtest": true},
                {"appid": 4, "demo": false, "playtest": false},
                {"appid": 18, "demo": false, "playtest": false},
                {"appid": 50, "demo": true, "playtest": false},
                {"appid": 3, "demo": false, "playtest": false},
                {"appid": 11, "demo": false, "playtest": false},
                {"appid": 6, "demo": false, "playtest": false},
                {"appid": 77, "demo": false, "playtest": false},
                {"appid": 35, "demo": false, "playtest": false},
                {"appid": 16, "demo": false, "playtest": true},
                {"appid": 51, "demo": false, "playtest": false},
                {"appid": 15, "demo": true, "playtest": false},
                {"appid": 7, "demo": false, "playtest": false},
                {"appid": 91, "demo": false, "playtest": false},
                {"appid": 2, "demo": false, "playtest": false}
              ],
              "year": 2025,
              "store": [{"appid": 99}],
              "achievements": [{"appid": 88}]
            }
            """;

        var preview = Assert.IsType<ReplayPreview>(ReplayParser.Parse(json, gamesPlayed: 12));

        Assert.Equal(2025, preview.Year);
        Assert.Equal<uint>([89, 4, 18, 3, 11, 6, 77, 35, 51, 7, 91, 2], preview.Regular.Select(g => g.AppId));
        Assert.Equal<uint>([50, 15], preview.Demos.Select(g => g.AppId));
        Assert.Equal<uint>([66, 16], preview.Playtests.Select(g => g.AppId));
        Assert.Equal(new ReplayGame(1, 66, true, true, null, null), preview.Playtests[0]);
        Assert.Empty(preview.Unknown);
        Assert.Equal(CountComparison.Match, preview.Comparison);
        Assert.True(preview.CanAcceptAutomatically);
    }

    [Fact]
    public void IncompleteFlagsRequireReviewEvenWithMatchingCount()
    {
        const string json = """
            {"year":2026,"game_summary":[
              {"appid":17,"demo":false,"playtest":false},
              {"appid":9,"demo":true},
              {"appid":2,"playtest":false},
              {"appid":88},
              {"appid":4,"demo":null,"playtest":null},
              {"appid":5,"playtest":true}
            ]}
            """;
        var preview = Assert.IsType<ReplayPreview>(ReplayParser.Parse(json, gamesPlayed: 1));

        Assert.Equal(CountComparison.Match, preview.Comparison);
        Assert.False(preview.CanAcceptAutomatically);
        Assert.Equal(17u, Assert.Single(preview.Regular).AppId);
        Assert.Empty(preview.Demos);
        Assert.Empty(preview.Playtests);
        Assert.Equal<ReplayGame>([
            new(1, 9, true, null, null, null),
            new(2, 2, null, false, null, null),
            new(3, 88, null, null, null, null),
            new(4, 4, null, null, null, null),
            new(5, 5, null, true, null, null)
        ], preview.Unknown);
    }

    [Theory]
    [InlineData(0, CountComparison.Mismatch)]
    [InlineData(4, CountComparison.Mismatch)]
    [InlineData(null, CountComparison.Unavailable)]
    public void UnverifiedCountKeepsPreviewForReview(int? gamesPlayed, CountComparison expected)
    {
        var preview = Assert.IsType<ReplayPreview>(ReplayParser.Parse(Example, gamesPlayed));

        Assert.Equal(gamesPlayed, preview.GamesPlayed);
        Assert.Equal(expected, preview.Comparison);
        Assert.False(preview.CanAcceptAutomatically);
        Assert.Equal<uint>([902, 17], preview.Regular.Select(g => g.AppId));
        Assert.Equal(45u, Assert.Single(preview.Demos).AppId);
        Assert.Equal(68u, Assert.Single(preview.Playtests).AppId);
    }

    [Fact]
    public void EmbeddedCountCannotVerifyTheAnnualRows()
    {
        const string json = """
            {"year":2026,"games_played":1,"game_summary":[{"appid":6,"demo":false,"playtest":false}]}
            """;
        var preview = Assert.IsType<ReplayPreview>(ReplayParser.Parse(json));

        Assert.Null(preview.GamesPlayed);
        Assert.Equal(CountComparison.Unavailable, preview.Comparison);
        Assert.False(preview.CanAcceptAutomatically);
        Assert.Equal(6u, Assert.Single(preview.Regular).AppId);
    }

    [Fact]
    public void EmptyAnnualSummaryIsRecognizedAndRequiresReview()
    {
        var preview = Assert.IsType<ReplayPreview>(ReplayParser.Parse(
            """{"year":2026,"game_summary":[],"games":[{"appid":22}]}""", gamesPlayed: 0));

        Assert.True(preview.IsEmpty);
        Assert.Empty(preview.Regular);
        Assert.Empty(preview.Demos);
        Assert.Empty(preview.Playtests);
        Assert.Empty(preview.Unknown);
        Assert.Equal(CountComparison.Match, preview.Comparison);
        Assert.False(preview.CanAcceptAutomatically);
    }

    [Fact]
    public void IntegerBoundsAndNullStatsArePreserved()
    {
        const string json = """
            {"year":2026,"game_summary":[
              {"appid":4294967295,"demo":false,"playtest":false,"total_playtime_percentagex100":10000,"total_sessions":0},
              {"appid":1,"demo":false,"playtest":false,"total_playtime_percentagex100":0,"total_sessions":2147483647},
              {"appid":3,"demo":false,"playtest":false,"total_playtime_percentagex100":null,"total_sessions":null}
            ]}
            """;
        var preview = Assert.IsType<ReplayPreview>(ReplayParser.Parse(json));
        Assert.Equal<ReplayGame>([
            new(0, uint.MaxValue, false, false, 10000, 0),
            new(1, 1, false, false, 0, int.MaxValue),
            new(2, 3, false, false, null, null)
        ], preview.Regular);
    }
}
