using Xunit;

namespace GameTierList.Infrastructure.Tests;

public sealed class ReplayLinkTests
{
    [Theory]
    [InlineData("https://store.steampowered.com/replay/")]
    [InlineData("https://store.steampowered.com/replay/my/2025")]
    [InlineData("https://store.steampowered.com/yearinreview/10000000000000000/2023/?l=english")]
    [InlineData("https://s.team/y26/example?")]
    [InlineData("https://s.team/y26/sample?l=english")]
    [InlineData("https://store.steampowered.com/yearinreview/example/2026/testshare?l=english")]
    public void AllowsBrowserRoutes(string url)
    {
        Assert.Equal(new Uri(url), ReplayLink.ForBrowser(url));
    }

    [Theory]
    [InlineData("http://s.team/y26/example")]
    [InlineData("https://s.team.evil.invalid/y26/example")]
    [InlineData("https://s.team@evil.invalid/y26/example")]
    [InlineData("https://s.team:843/y26/example")]
    [InlineData("https://s.team/p/example")]
    [InlineData("https://s.team/y26/example/../other")]
    [InlineData("https://store.steampowered.com/replay/%2e%2e/login")]
    [InlineData("https://store.steampowered.com/replay/my/2026#anything")]
    [InlineData("https://store.steampowered.com/replay/my/2026\n")]
    [InlineData("file:///example.html")]
    public void RejectsOtherTargets(string url) => Assert.Null(ReplayLink.ForBrowser(url));
}
