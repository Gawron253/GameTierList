using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using GameTierList.Infrastructure.Archives;
using GameTierList.Infrastructure.Storage;
using Microsoft.Data.Sqlite;

namespace GameTierList.Infrastructure.Tests;

public sealed class TransferFixture : IAsyncLifetime
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("gt-archive-");
    public string Original => Path.Combine(_root.FullName, "original");
    public string Archive => Path.Combine(_root.FullName, "seed.gamerankx");
    public async ValueTask InitializeAsync()
    {
        await Worker.RunAsync(["seed", Original, "6"]);
        await using var store = await SqliteProjectStore.OpenAsync(Original, TestContext.Current.CancellationToken);
        await ProjectArchiveExporter.ExportAsync(store, Archive, false, ArchiveLimits.Default, TestContext.Current.CancellationToken);
    }

    public ValueTask DisposeAsync()
    {
        _root.Delete(true);
        return ValueTask.CompletedTask;
    }
}

[Collection(typeof(IsolatedWorkerTestsGroup))]
public sealed class TransferTests(TransferFixture fixture) : IClassFixture<TransferFixture>, IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("gt-transfer-");
    private string Target => Path.Combine(_root.FullName, "copy");
    private string FileName => Path.Combine(_root.FullName, "transfer.gamerankx");
    public void Dispose() => _root.Delete(true);

    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    [Fact]
    public async Task RoundTripAndCollisionsPreserveAllRevisions()
    {
        var original = await Worker.VerifyAsync(fixture.Original);
        var archive = Hash(fixture.Archive);
        await ProjectArchiveImporter.ImportAsync(fixture.Archive, Target, ArchiveLimits.Default, Ct);
        Assert.Equal(original, await Worker.VerifyAsync(Target));
        await Assert.ThrowsAsync<ProjectArchiveException>(() => ProjectArchiveImporter.ImportAsync(fixture.Archive, Target, ArchiveLimits.Default, Ct));
        Assert.Equal(original, await Worker.VerifyAsync(Target));
        File.WriteAllText(FileName, "preserve");
        await using (var store = await SqliteProjectStore.OpenAsync(fixture.Original, Ct))
        {
            await Assert.ThrowsAsync<ProjectArchiveException>(() => ProjectArchiveExporter.ExportAsync(store, FileName, false, ArchiveLimits.Default, Ct));
            await Assert.ThrowsAsync<ProjectArchiveException>(() => ProjectArchiveExporter.ExportAsync(store, FileName, true,
                ArchiveLimits.Default with { MaxManifestBytes = 1 }, Ct));
            Assert.Equal("preserve", File.ReadAllText(FileName));
        }
        Assert.Equal(archive, Hash(fixture.Archive));
        Assert.Equal(original, await Worker.VerifyAsync(fixture.Original));
        Assert.Equal(2, _root.GetFileSystemInfos().Length);
    }

    [Fact]
    public async Task InterruptedTransferCannotPublishOrReplace()
    {
        string before = await Worker.VerifyAsync(fixture.Original);
        File.WriteAllText(FileName, "old");
        using var stop = new CancellationTokenSource();
        await using (var store = await SqliteProjectStore.OpenAsync(fixture.Original, Ct))
        {
            // Hold the real store queue to cancel after staging begins, independent of IO speed.
            var gate = (SemaphoreSlim)typeof(SqliteProjectStore).GetField("_writeGate",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(store)!;
            await gate.WaitAsync(Ct);
            try
            {
                var task = ProjectArchiveExporter.ExportAsync(store, FileName, true, ArchiveLimits.Default, stop.Token);
                Assert.Single(_root.GetDirectories(".gamerankx-export-*"));
                await stop.CancelAsync();
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
            }
            finally { gate.Release(); }
        }
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            ProjectArchiveImporter.ImportAsync(fixture.Archive, Target, ArchiveLimits.Default, stop.Token));
        Assert.Equal("old", File.ReadAllText(Assert.Single(_root.GetFileSystemInfos()).FullName));
        Assert.Equal(before, await Worker.VerifyAsync(fixture.Original));
    }

    [Theory]
    [InlineData("null member")]
    [InlineData("missing original")]
    [InlineData("corrupt original")]
    [InlineData("wrong schema")]
    [InlineData("wrong database")]
    [InlineData("truncated")]
    [InlineData("duplicate")]
    [InlineData("path")]
    [InlineData("reparse point")]
    [InlineData("WAL")]
    [InlineData("entry count")]
    [InlineData("manifest size")]
    [InlineData("database size")]
    [InlineData("expanded size")]
    [InlineData("oversized value")]
    [InlineData("empty year records")]
    public async Task RejectsDamagedOrOversizedTransferWithoutInstallation(string variant)
    {
        var limits = ArchiveLimits.Default;
        File.Copy(fixture.Archive, FileName);
        using (var zip = ZipFile.Open(FileName, ZipArchiveMode.Update))
        {
            var art = zip.Entries.First(x => x.FullName.StartsWith("assets/", StringComparison.Ordinal));
            var manifest = zip.GetEntry("manifest.json")!;
            var db = zip.GetEntry("project.sqlite")!;
            switch (variant)
            {
                case "null member":
                case "wrong schema":
                    using (var stream = manifest.Open())
                    {
                        var obj = JsonNode.Parse(stream)!;
                        if (variant == "null member") obj["assets"]![0] = null;
                        else obj["schemaVersion"] = 3;
                        stream.SetLength(0);
                        stream.Write(Encoding.UTF8.GetBytes(obj.ToJsonString()));
                    }
                    break;
                case "missing original": art.Delete(); break;
                case "corrupt original":
                    using (var stream = art.Open()) stream.Write("bad"u8);
                    break;
                case "wrong database":
                    using (var stream = db.Open()) stream.Write("wrong"u8);
                    break;
                case "WAL":
                    using (var stream = db.Open()) { stream.Position = 18; stream.WriteByte(2); }
                    break;
                case "duplicate": zip.CreateEntry("manifest.json"); break;
                case "path": zip.CreateEntry("../escape"); break;
                case "reparse point": art.ExternalAttributes |= 0x400; break;
                case "entry count": limits = limits with { MaxEntries = zip.Entries.Count - 1 }; break;
                case "manifest size": limits = limits with { MaxManifestBytes = manifest.Length - 1 }; break;
                case "database size": limits = limits with { MaxDatabaseBytes = db.Length - 1 }; break;
                case "expanded size": limits = limits with { MaxTotalBytes = zip.Entries.Sum(x => x.Length) - 1 }; break;
                case "oversized value":
                    EditDatabase(db, $"UPDATE occurrences SET annual_records=zeroblob({ProjectArchiveImporter.MaxValueBytes + 1}) WHERE ordinal=0");
                    break;
                case "empty year records":
                    EditDatabase(db, "UPDATE occurrences SET annual_records=CAST('[{},{}]' AS BLOB) WHERE ordinal=0");
                    break;
                case "truncated": break;
                default: throw new ArgumentOutOfRangeException(nameof(variant));
            }
        }
        if (variant == "truncated")
        {
            using var stream = File.OpenWrite(FileName);
            stream.SetLength(stream.Length / 2);
        }
        string before = Hash(FileName);
        var error = await Assert.ThrowsAsync<ProjectArchiveException>(() => ProjectArchiveImporter.ImportAsync(FileName, Target, limits, Ct));
        if (variant == "oversized value") Assert.Contains("too big", error.Message, StringComparison.Ordinal);
        if (variant == "empty year records") Assert.Contains("annual record", error.Message, StringComparison.Ordinal);
        Assert.Equal(FileName, Assert.Single(_root.GetFileSystemInfos()).FullName);
        Assert.Equal(before, Hash(FileName));
    }

    [Theory]
    [InlineData(false, "entries")]
    [InlineData(true, "directory")]
    public async Task ZipDirectoryIsBoundedBeforeItIsLoadedEvenWhenItsCountLies(bool lie, string reason)
    {
        using (var zip = ZipFile.Open(FileName, ZipArchiveMode.Create))
            for (int i = 0; i < 2000; i++) zip.CreateEntry($"assets/{i:D64}.png");
        if (lie)
        {
            using var stream = File.OpenWrite(FileName);
            stream.Position = stream.Length - 14;
            stream.Write([2, 0, 2, 0]);
        }
        var error = await Assert.ThrowsAsync<ProjectArchiveException>(() =>
            ProjectArchiveImporter.ImportAsync(FileName, Target, ArchiveLimits.Default with { MaxEntries = 100 }, Ct));
        Assert.Contains(reason, error.Message, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Target));
    }

    private void EditDatabase(ZipArchiveEntry entry, string sql)
    {
        var path = Path.Combine(_root.FullName, "edit.sqlite");
        using (var file = File.Create(path)) using (var source = entry.Open()) source.CopyTo(file);
        using (var connection = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            Assert.Equal(1, command.ExecuteNonQuery());
        }
        using (var target = entry.Open())
        {
            target.SetLength(0);
            using var file = File.OpenRead(path);
            file.CopyTo(target);
        }
        File.Delete(path);
    }
}
