using Xunit;
using System.Text;
using System.Text.Json;
using GameTierList.Core;

namespace GameTierList.Infrastructure.Tests;

public sealed class LibraryFileTests
{
    private static LibraryFile Read(string json) => LibraryFile.Parse(Encoding.UTF8.GetBytes(json), CancellationToken.None);

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"response":{}}""")]
    [InlineData("""{"response":{"games":[]}}""")]
    [InlineData("""{"response":{"game_count":2,"games":[{"appid":99}]}}""")]
    [InlineData("""{"response":{"games":[{"appid":0}]}}""")]
    [InlineData("""{"response":{"games":[{"appid":11},{"appid":11}]}}""")]
    [InlineData("""{"response":{"games":[{"appid":"1"}]}}""")]
    [InlineData("""{"response":{"games":[{"appid":4294967296}]}}""")]
    public void RejectsUnusableLibrary(string input) => Assert.Throws<InvalidDataException>(() => Read(input));

    [Fact]
    public void RejectsAmbiguousIdentity() => Assert.Throws<JsonException>(() =>
        Read("""{"response":{"games":[{"appid":4,"appid":2}]}}"""));

    [Fact]
    public void DiscardsUsageAndUnusableTitles()
    {
        var file = Read("""
            {"response":{"games":[{"appid":7,"playtime_forever":524,"name":"Moonlight"},
            {"appid":2,"name":"https://invalid.example/"},{"appid":3,"name":"Moonlight"}]}}
            """);
        Assert.Equal(LibraryStore.Steam, file.Store);
        Assert.Equal([new LibraryGame(new(7), "Moonlight"), new(new(2), null), new(new(3), "Moonlight")], file.Games);
        Assert.DoesNotContain("524", JsonSerializer.Serialize(file), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"store":"GOG","games":[{"id":0,"title":"Sky"}]}""")]
    [InlineData("""{"store":"GOG","games":[{"id":7,"title":"Sky"},{"id":7,"title":"Sea"}]}""")]
    [InlineData("""{"store":"Epic","games":[{"catalogItemId":"north","title":"Snow"}]}""")]
    [InlineData("""{"store":"Epic","games":[{"namespace":"x","catalogItemId":"../y","title":"Snow"}]}""")]
    [InlineData("""{"store":"Epic","games":[{"namespace":"x","catalogItemId":"a","title":"Snow"},{"namespace":"x","catalogItemId":"A","title":"Sand"}]}""")]
    [InlineData("""{"store":"IGDB","games":[{"id":7,"title":"Cloud"}]}""")]
    [InlineData("""{"store":"GOG","games":[{"id":7,"title":"Sky"}],"response":{"games":[{"appid":22}]}}""")]
    public void RejectsUnsupportedOrAmbiguousProduct(string input) => Assert.Throws<InvalidDataException>(() => Read(input));

    [Fact]
    public void LargeLibraryIsBoundedAndCancellable()
    {
        var rows = Enumerable.Range(1, LibraryFile.MaxGames + 1).Select(appid => new { appid }).ToArray();
        string Payload(int n) => JsonSerializer.Serialize(new { response = new { games = rows.Take(n) } });
        var large = Payload(LibraryFile.MaxGames);
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        var input = Encoding.UTF8.GetBytes(large);
        Assert.Throws<OperationCanceledException>(() => LibraryFile.Parse(input, cancel.Token));
        Assert.Equal(LibraryFile.MaxGames, Read(large).Games.Count);
        Assert.Throws<InvalidDataException>(() => Read(Payload(rows.Length)));
        Assert.Throws<InvalidDataException>(() => LibraryFile.Parse(new byte[16 * 1024 * 1024 + 1], CancellationToken.None));
    }
}
