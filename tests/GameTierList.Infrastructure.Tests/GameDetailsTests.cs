using System.Text;
using System.Text.Json;
using GameTierList.Core;
using GameTierList.Infrastructure.Data;
using Microsoft.Data.Sqlite;
using Xunit;

namespace GameTierList.Infrastructure.Tests;

public sealed class GameDetailsTests : IDisposable
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("gtl-art-");
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static CollectionSnapshot Draft() => CollectionSnapshot.FromPreview(new ReplayPreview(2026, [
        new(0, 17, false, false, 150, 3),
        new(1, 2, true, false, 0, null),
        new(2, 44, false, false, null, 0)
    ], 2));

    [Fact]
    public async Task StoreItemsAreJoinedOnlyToAnnualAppsWithIndependentConflictHandling()
    {
        const string queryData = """
            {"queries":[
                {"queryKey":["StoreItem","app_44"],"state":{"status":"success","data":
                  {"item_type":0,"id":44,"appid":44,"name":"Echo","assets":{"library_capsule":"library_600x900.jpg"}}}},
                {"queryKey":["YIR","Get","sample",2026],"state":{"status":"success","data":
                  {"eResult":1,"stats":{"year":2026,"playtime_stats":{"game_summary":[
                      {"appid":17,"demo":false,"playtest":false},{"appid":2,"demo":true,"playtest":false},
                      {"appid":44,"demo":false,"playtest":false},{"appid":5,"demo":false,"playtest":false}]}}}}},
                {"queryKey":["StoreBrowse","GetItems"],"state":{"status":"success","data":{"store_items":[
                  {"item_type":0,"id":17,"appid":17,"name":"Echo","assets":{"library_capsule":"../unsafe.jpg"}},
                  {"item_type":0,"id":44,"appid":44,"name":"Echo","assets":{"library_capsule":"library_600x900.jpg"}},
                  {"item_type":0,"id":2,"appid":2,"name":"First","assets":{"library_capsule":"library_600x900.jpg"}},
                  {"item_type":0,"id":2,"appid":2,"name":"Other","assets":{"library_capsule":"library_600x900.jpg"}},
                  {"item_type":0,"id":5,"appid":5,"name":"\uD800"},
                  {"item_type":0,"id":5,"appid":5,"name":"https://example.invalid/"},
                  {"item_type":0,"id":6,"appid":5,"name":"Wrong ID"},
                  {"item_type":1,"id":5,"appid":5,"name":"Package"},
                  {"item_type":0,"id":55,"appid":55,"name":"Not in annual list"}
                ]}}},
                {"queryKey":["StoreItem","app_5"],"state":{"status":"error","data":
                  {"item_type":0,"id":5,"appid":5,"name":"Failed"}}}
            ]}
            """;
        var body = JsonSerializer.Serialize(new { route = "/replay/:steamid/:year", renderContext = new { queryData } });
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes($"<script type='application/json' id='valve-ssr-data'>{body}</script>"));
        var result = Assert.IsType<ReplayPreview>(await SavedReplayPage.ReadAsync(stream, 2026, null, Token));
        var entries = CollectionSnapshot.FromPreview(result).Entries;
        Assert.Equal<uint>([17, 2, 44, 5], entries.Select(e => e.Observation.AppId));
        Assert.Equal(["Echo", "Steam App 2", "Echo", "Steam App 5"], entries.Select(e => e.Title));
        Assert.Equal<bool?>([true, false, true, true], entries.Select(e => e.Included));
        Assert.Equal<uint>([2, 44], result.PortraitNames.Keys.Order());
        Assert.All(entries, e => Assert.Null(e.TitleOverride));
    }

    [Fact]
    public void ReverseResultsPreserveIdentityAndOverridesAcrossHistoryAndOfflineReopen()
    {
        string old = Path.Combine(folder.FullName, "old.gamerank");
        string copy = Path.Combine(folder.FullName, "copy.gamerank");
        var store = new CollectionStore();
        store.SaveNew(old, Draft(), Token);
        var original = File.ReadAllBytes(old);
        var before = CollectionStore.Open(old, Token);
        var editor = new CollectionEditor(before);
        editor.Rename(before.Entries[0].GameId, "Mine");
        var art = new Cover(new byte[Cover.ByteCount]);
        editor.SetCover(before.Entries[0].GameId, art);
        var other = new Cover(Enumerable.Repeat((byte)64, Cover.ByteCount).ToArray());
        editor.FillMissing([new(44, "Echo", other), new(2, "Demo", null), new(17, "Echo", other), new(999, "Extra", art)]);
        Assert.Equal(["Mine", "Demo", "Echo"], editor.Entries.Select(e => e.Title));
        Assert.Same(art, editor.Entries[0].Cover);
        editor.Undo();
        Assert.Null(editor.Entries[2].Cover);
        Assert.Equal("Steam App 44", editor.Entries[2].Title);
        editor.Redo();
        editor.Move(before.Entries[0].GameId, new("", true, true), 1);
        var saved = editor.Snapshot(false);
        store.SaveNew(copy, saved, Token);
        var opened = CollectionStore.Open(copy, Token);
        Assert.Equal<CollectionEntry>(saved.Entries, opened.Entries);
        Assert.Equal<uint>([2, 17, 44], opened.Entries.Select(e => e.Observation.AppId));
        Assert.Equal<bool?>([false, true, true], opened.Entries.Select(e => e.Included));
        Assert.Equal("Mine", opened.Entries[1].TitleOverride);
        Assert.Equal("Echo", opened.Entries[1].SourceTitle);
        Assert.Equal(art.Pixels.ToArray(), opened.Entries[1].Cover!.Pixels.ToArray());
        Assert.Equal(other.Pixels.ToArray(), opened.Entries[2].Cover!.Pixels.ToArray());
        Assert.Equal(original, File.ReadAllBytes(old));
    }

    [Fact]
    public void DamagedThumbnailIsReplaceableAndDoesNotLoseTheGame()
    {
        string path = Path.Combine(folder.FullName, "art.gamerank");
        var draft = Draft();
        var editor = new CollectionEditor(draft);
        editor.SetCover(draft.Entries[0].GameId, new Cover(new byte[Cover.ByteCount]));
        new CollectionStore().SaveNew(path, editor.Snapshot(false), Token);
        using (var db = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = "UPDATE details SET checksum=zeroblob(32)";
            Assert.Equal(1, command.ExecuteNonQuery());
        }
        var reopened = CollectionStore.Open(path, Token);
        Assert.Equal<CollectionEntry>(draft.Entries, reopened.Entries);
    }

    [Fact]
    public void LibraryUsesTheAnnualAppIdAndIgnoresNestedOrAmbiguousManifestValues()
    {
        var manifests = folder.CreateSubdirectory("steamapps");
        var cache = folder.CreateSubdirectory("appcache/librarycache");
        var app = cache.CreateSubdirectory("17");
        var hash = new string('a', 40) + ".jpg";
        File.WriteAllText(Path.Combine(manifests.FullName, "appmanifest_17.acf"), """
            "AppState"
            {
                "AppID" "17"
                "UserConfig" { "name" "Unrelated" }
                "Name" "Snow \"夏\""
            }
            """);
        File.WriteAllText(Path.Combine(manifests.FullName, "appmanifest_2.acf"),
            """ "AppState" { "appid" "17" "name" "Wrong" } """);
        File.WriteAllText(Path.Combine(manifests.FullName, "appmanifest_44.acf"),
            """ "AppState" { "appid" "44" "name" "A" "name" "B" } """);
        File.WriteAllBytes(Path.Combine(app.FullName, hash), [17]);
        File.WriteAllBytes(Path.Combine(cache.FullName, "2_library_600x900.jpg"), [2]);
        File.WriteAllBytes(Path.Combine(cache.FullName, "outside.jpg"), [99]);
        File.WriteAllBytes(Path.Combine(cache.FullName, "123_library_600x900.jpg"), [123]);
        List<byte> decoded = [];
        var results = SteamLibrary.Read(folder.FullName, Draft().Entries, new Dictionary<uint, string>
        {
            [17] = hash, [44] = "../outside.jpg"
        }, bytes =>
        {
            decoded.Add(bytes[0]);
            return new Cover(new byte[Cover.ByteCount]);
        }, Token);
        Assert.Equal<byte>([17, 2], decoded);
        Assert.Equal<uint>([17, 2], results.Select(r => r.AppId));
        Assert.Equal("Snow \"夏\"", results[0].Title);
        Assert.Null(results[1].Title);
        Assert.All(results, r => Assert.NotNull(r.Cover));
    }

    [Fact]
    public void CancelAfterDecodeDiscardsResultsAndOversizeInputIsRejected()
    {
        var cache = folder.CreateSubdirectory("appcache/librarycache");
        string path = Path.Combine(cache.FullName, "17_library_600x900.jpg");
        File.WriteAllBytes(path, [17]);
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var draft = Draft();
        var editor = new CollectionEditor(draft);
        Assert.Throws<OperationCanceledException>(() =>
            editor.FillMissing(SteamLibrary.Read(folder.FullName, draft.Entries, new Dictionary<uint, string>(), _ =>
            {
                cancel.Cancel();
                return new Cover(new byte[Cover.ByteCount]);
            }, cancel.Token)));
        Assert.False(editor.HasChanges);
        Assert.False(editor.CanUndo);
        using (var file = File.OpenWrite(path)) file.SetLength(8 * 1024 * 1024 + 1);
        Assert.Throws<InvalidDataException>(() => SteamLibrary.ReadImage(path, Token));
    }

    [Fact]
    public void FailedSaveWithCoversLeavesOriginalAndNoStagingFile()
    {
        var draft = Draft();
        var editor = new CollectionEditor(draft);
        editor.SetCover(draft.Entries[0].GameId, new Cover(new byte[Cover.ByteCount]));
        var original = Path.Combine(folder.FullName, "original.gamerank");
        string copy = Path.Combine(folder.FullName, "new.gamerank");
        new CollectionStore().SaveNew(original, draft, Token);
        var bytes = File.ReadAllBytes(original);
        var store = new CollectionStore(beforeCommit: (_, _) => throw new IOException("Synthetic failure"));
        Assert.Throws<IOException>(() => store.SaveNew(copy, editor.Snapshot(false), Token));
        Assert.Equal(original, Assert.Single(folder.GetFiles()).FullName);
        Assert.Equal(bytes, File.ReadAllBytes(original));
        new CollectionStore().SaveNew(copy, editor.Snapshot(false), Token);
        Assert.Equal<CollectionEntry>(editor.Entries, CollectionStore.Open(copy, Token).Entries);
    }

    [Fact]
    public void MatchingDiscoveredTitleRetainsTheManualChoice()
    {
        var draft = Draft();
        var editor = new CollectionEditor(draft);
        editor.Rename(draft.Entries[0].GameId, "Twin");
        editor.FillMissing([new(17, "Twin", null)]);
        var choice = editor.Snapshot(false).Entries[0];
        Assert.Equal("Twin", choice.SourceTitle);
        Assert.Equal("Twin", choice.TitleOverride);
    }

    [Fact]
    public void HashedPortraitFallbackRequiresOneUnambiguousMatchOrAnExactReference()
    {
        var cache = folder.CreateSubdirectory("appcache/librarycache/17");
        string first = new string('a', 40);
        string second = new string('b', 40);
        const string filename = "library_600x900.jpg";
        File.WriteAllBytes(Path.Combine(cache.CreateSubdirectory(first).FullName, filename), [42]);
        File.WriteAllBytes(Path.Combine(cache.CreateSubdirectory(second).FullName, "library_header.jpg"), [0]);
        var draft = Draft();
        List<byte> seen = [];
        IReadOnlyList<GameDetails> Lookup(string key) =>
            SteamLibrary.Read(folder.FullName, draft.Entries, new Dictionary<uint, string> { [17] = key }, bytes =>
            {
                seen.Add(bytes[0]);
                return new Cover(new byte[Cover.ByteCount]);
            }, Token);
        Assert.Equal(17u, Assert.Single(Lookup("")).AppId);
        File.WriteAllBytes(Path.Combine(cache.FullName, second, filename), [17]);
        Assert.Empty(Lookup("../" + filename));
        Assert.Equal(17u, Assert.Single(Lookup(second + "/" + filename)).AppId);
        Assert.Equal<byte>([42, 17], seen);
    }

    public void Dispose() => folder.Delete(true);
}
