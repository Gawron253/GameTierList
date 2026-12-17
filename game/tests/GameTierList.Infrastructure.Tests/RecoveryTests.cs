using System.Diagnostics;
using GameTierList.Application.Storage;
using GameTierList.Infrastructure.Storage;

namespace GameTierList.Infrastructure.Tests;

// Do not launch a redirected process while another test has a native decoder file
// open. A child inheriting an open handle can outlive that test's temporary folder.
[CollectionDefinition(DisableParallelization = true)]
public sealed class IsolatedWorkerTestsGroup;

[Collection(typeof(IsolatedWorkerTestsGroup))]
public sealed class RecoveryTests
{
    [Theory]
    [InlineData("writing")]
    [InlineData("committed")]
    public async Task AbruptExitKeepsExactlyTheExpectedRevision(string phase)
    {
        var root = Directory.CreateTempSubdirectory("gt-recovery-");
        try
        {
            string project = root.FullName;
            await Worker.RunAsync(["seed", project, "7"]);
            string before = await Worker.VerifyAsync(project);
            var events = await Worker.RunAsync(["checkpoint", project, phase], phase, project);
            string pending = Assert.Single(events, line => line.StartsWith("pending 1 ", StringComparison.Ordinal))[10..];
            Assert.NotEqual(before, pending);
            Assert.Contains("committing 1", events);
            Assert.Contains("writing", events);
            if (phase == "committed") Assert.Contains("committed 1 " + pending, events);
            else Assert.DoesNotContain(events, line => line.StartsWith("committed ", StringComparison.Ordinal));
            var expected = phase == "writing" ? before : pending;
            Assert.Equal(expected, await Worker.VerifyAsync(project));
            Assert.Equal(expected, await Worker.VerifyAsync(project));
        }
        finally { root.Delete(true); }
    }
}

internal static class Worker
{
    internal static async Task<string> VerifyAsync(string project)
    {
        var lines = await RunAsync(["verify", project]);
        var digest = Assert.Single(lines, line => line.StartsWith("digest ", StringComparison.Ordinal))[7..];
        Assert.Equal(64, digest.Length);
        return digest;
    }

    internal static async Task<List<string>> RunAsync(string[] args, string? stopAt = null, string? lockedProject = null)
    {
        var output = new DirectoryInfo(AppContext.BaseDirectory);
        var path = Path.GetFullPath(Path.Combine(output.FullName, "../../../../GameTierList.CrashWorker/bin",
            output.Parent!.Name, output.Name, "GameTierList.CrashWorker.exe"));
        var start = new ProcessStartInfo(path)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        start.Environment.Remove("GAMETIERLIST_WORKER_LINGER_MS");
        foreach (var arg in args) start.ArgumentList.Add(arg);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(45));
        var token = timeout.Token;
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Worker failed to start.");
        try
        {
            var errors = process.StandardError.ReadToEndAsync(token);
            var lines = new List<string>();
            while (await process.StandardOutput.ReadLineAsync(token) is { } line)
            {
                lines.Add(line);
                if (stopAt == null || line.Split(' ')[0] != stopAt) continue;
                // The worker is blocked in its own update hook or after Flush, holding the project lock.
                var locked = await Assert.ThrowsAsync<ProjectStoreException>(async () =>
                {
                    await using var unexpected = await SqliteProjectStore.OpenAsync(lockedProject!, token);
                });
                Assert.Contains("already open", locked.Message, StringComparison.Ordinal);
                process.Kill();
                await process.WaitForExitAsync(token);
                Assert.NotEqual(0, process.ExitCode);
                Assert.Empty(await errors);
                return lines;
            }
            await process.WaitForExitAsync(token);
            Assert.True(process.ExitCode == 0, await errors);
            Assert.Null(stopAt);
            Assert.Equal("done", lines[^1]);
            return lines;
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill();
                await process.WaitForExitAsync(CancellationToken.None);
            }
        }
    }
}
