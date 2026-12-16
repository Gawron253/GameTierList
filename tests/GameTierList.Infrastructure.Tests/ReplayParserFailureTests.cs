using GameTierList.Core;
using Xunit;

namespace GameTierList.Infrastructure.Tests;

public sealed class ReplayParserFailureTests
{
    [Theory]
    [InlineData("", ReplayError.MalformedJson)]
    [InlineData("""{"year":2026,"game_summary":[""", ReplayError.MalformedJson)]
    [InlineData("""{"year":2026,"game_summary":[]} {}""", ReplayError.MalformedJson)]
    [InlineData("""{"year":2026,"game_summary":[],"\uD800":1}""", ReplayError.MalformedJson)]
    [InlineData("null", ReplayError.InvalidRoot)]
    [InlineData("[]", ReplayError.InvalidRoot)]
    [InlineData("""{"game_summary":[]}""", ReplayError.InvalidYear)]
    [InlineData("""{"year":null,"game_summary":[]}""", ReplayError.InvalidYear)]
    [InlineData("""{"year":"2026","game_summary":[]}""", ReplayError.InvalidYear)]
    [InlineData("""{"year":2026.5,"game_summary":[]}""", ReplayError.InvalidYear)]
    [InlineData("""{"year":0,"game_summary":[]}""", ReplayError.InvalidYear)]
    [InlineData("""{"year":10000,"game_summary":[]}""", ReplayError.InvalidYear)]
    [InlineData("""{"year":2025,"year":2026,"game_summary":[]}""", ReplayError.MalformedJson)]
    [InlineData("""{"year":2026,"game_summary":[],"game_summary":[]}""", ReplayError.MalformedJson)]
    [InlineData("""{"year":2026,"game_summary":[{"appid":1,"app\u0069d":2}]}""", ReplayError.MalformedJson)]
    [InlineData("""{"year":2026,"games":[],"months":[{"game_summary":[]}]}""", ReplayError.MissingSummary)]
    [InlineData("""{"year":2026,"game_summary":null}""", ReplayError.InvalidSummary)]
    [InlineData("""{"year":2026,"game_summary":{}}""", ReplayError.InvalidSummary)]
    public void InvalidDocumentReturnsSpecificFailure(string json, ReplayError expected)
    {
        Assert.Equal(new ReplayFailure(expected), ReplayParser.Parse(json));
    }

    [Theory]
    [InlineData("null", ReplayError.InvalidRow)]
    [InlineData("[]", ReplayError.InvalidRow)]
    [InlineData("{}", ReplayError.InvalidAppId)]
    [InlineData("""{"appid":null}""", ReplayError.InvalidAppId)]
    [InlineData("""{"appid":0}""", ReplayError.InvalidAppId)]
    [InlineData("""{"appid":-1}""", ReplayError.InvalidAppId)]
    [InlineData("""{"appid":1.5}""", ReplayError.InvalidAppId)]
    [InlineData("""{"appid":"1"}""", ReplayError.InvalidAppId)]
    [InlineData("""{"appid":4294967296}""", ReplayError.InvalidAppId)]
    [InlineData("""{"appid":7,"demo":false,"playtest":false}""", ReplayError.DuplicateAppId)]
    [InlineData("""{"appid":7,"demo":true,"playtest":false}""", ReplayError.DuplicateAppId)]
    [InlineData("""{"appid":8,"demo":0}""", ReplayError.InvalidFlag)]
    [InlineData("""{"appid":8,"playtest":"false"}""", ReplayError.InvalidFlag)]
    [InlineData("""{"appid":8,"total_sessions":-1}""", ReplayError.InvalidSessions)]
    [InlineData("""{"appid":8,"total_sessions":1.1}""", ReplayError.InvalidSessions)]
    [InlineData("""{"appid":8,"total_sessions":2147483648}""", ReplayError.InvalidSessions)]
    [InlineData("""{"appid":8,"total_sessions":"3"}""", ReplayError.InvalidSessions)]
    [InlineData("""{"appid":8,"total_playtime_percentagex100":-1}""", ReplayError.InvalidPlaytime)]
    [InlineData("""{"appid":8,"total_playtime_percentagex100":10001}""", ReplayError.InvalidPlaytime)]
    [InlineData("""{"appid":8,"total_playtime_percentagex100":12.5}""", ReplayError.InvalidPlaytime)]
    [InlineData("""{"appid":8,"total_playtime_percentagex100":true}""", ReplayError.InvalidPlaytime)]
    public void InvalidSecondRowRejectsWholeYearEvenIfFirstRowMatchesCount(string row, ReplayError expected)
    {
        string json = $$"""
            {"year":2026,"game_summary":[{"appid":7,"demo":false,"playtest":false},{{row}}]}
            """;

        Assert.Equal(new ReplayFailure(expected, SourceOrdinal: 1), ReplayParser.Parse(json, gamesPlayed: 1));
    }

    [Fact]
    public void UnpairedSurrogateInDecodedInputIsMalformed()
    {
        Assert.Equal(new ReplayFailure(ReplayError.MalformedJson), ReplayParser.Parse("\"\uD800\""));
    }

    [Fact]
    public void NegativeComparisonCountIsInvalid()
    {
        Assert.Equal(new ReplayFailure(ReplayError.InvalidGamesPlayed),
            ReplayParser.Parse("""{"year":2026,"game_summary":[]}""", gamesPlayed: -1));
    }
}
