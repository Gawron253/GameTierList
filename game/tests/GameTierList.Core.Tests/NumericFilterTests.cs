namespace GameTierList.Core.Tests;

public sealed class NumericFilterTests
{
    [Theory]
    [InlineData("", null, true)]
    [InlineData("?", null, true)]
    [InlineData("?", 0, false)]
    [InlineData("=0", null, false)]
    [InlineData("0", 0, true)]
    [InlineData("2..10", 2, true)]
    [InlineData("2 - 10", 10, true)]
    [InlineData("2..10", 11, false)]
    [InlineData(">=10", 10, true)]
    [InlineData("<10", 10, false)]
    [InlineData("<=2", 2, true)]
    [InlineData(">2", 10, true)]
    public void WholeNumbersAndMissing(string text, int? number, bool matches)
    {
        var filter = NumericFilter.Parse(text);
        Assert.True(filter.Valid);
        Assert.Equal(matches, filter.Matches(number));
    }

    [Theory]
    [InlineData("2,01%..10.5%")]
    [InlineData("<=2,01")]
    [InlineData("2.01%")]
    public void PercentageUsesDisplayedUnits(string text) => Assert.True(NumericFilter.Parse(text, true).Matches(2.01m));

    [Theory]
    [InlineData("10..2")]
    [InlineData("2..")]
    [InlineData("2%")]
    [InlineData("1..2..3")]
    [InlineData("1.5")]
    [InlineData("xyz")]
    public void InvalidInputCannotExpandBulkScope(string text)
    {
        var filter = NumericFilter.Parse(text);
        Assert.False(filter.Valid);
        Assert.False(filter.Matches(2));
        Assert.False(filter.Matches(null));
    }
}
