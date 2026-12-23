using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text.Json;
using System.Windows.Threading;
using GameTierList.Application.Session;
using GameTierList.Application.Storage;
using GameTierList.Core;
using GameTierList.Desktop.Services;
using GameTierList.Desktop.ViewModels;
using GameTierList.Infrastructure.Storage;
using Microsoft.Data.Sqlite;
using SkiaSharp;

namespace GameTierList.Desktop.Tests;

/// <summary>
/// Runs a test on a dedicated STA thread with a running WPF dispatcher, as the view models expect. Awaits inside the
/// test resume on that dispatcher.
/// </summary>
internal static class Ui
{
    public static Task RunAsync(Func<Task> test)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
            dispatcher.InvokeAsync(async () =>
            {
                try
                {
                    await test();
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
                finally
                {
                    dispatcher.BeginInvokeShutdown(DispatcherPriority.Background);
                }
            });
            Dispatcher.Run();
            if (failure is not null)
            {
                done.SetException(failure);
            }
            else
            {
                done.SetResult();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        return done.Task;
    }

    /// <summary>Lets queued dispatcher work (session refreshes, background checks) run until the condition holds.</summary>
    public static async Task UntilAsync(Func<bool> condition, string what, int timeoutMs = 15000)
    {
        var watch = Stopwatch.StartNew();
        while (!condition())
        {
            if (watch.ElapsedMilliseconds > timeoutMs)
            {
                throw new TimeoutException("Timed out waiting for: " + what);
            }

            await Task.Delay(20);
        }
    }
}

internal sealed class FakeDialogs : IDialogService
{
    public bool Answer { get; set; }

    public List<string> Questions { get; } = [];

    public bool ShowRefreshReview(RefreshReviewViewModel review) => Answer;

    /// <summary>Lets a test choose additions, removals, and presentation; returns <see cref="ApplyBoardUpdate"/>.</summary>
    public Action<BoardUpdateViewModel>? ReviewBoardUpdate { get; set; }

    public bool ApplyBoardUpdate { get; set; } = true;

    public bool ShowBoardUpdate(BoardUpdateViewModel review)
    {
        ReviewBoardUpdate?.Invoke(review);
        return ApplyBoardUpdate;
    }

    public bool Confirm(string title, string message)
    {
        Questions.Add(title);
        return Answer;
    }

    public List<(string Title, string Message)> Messages { get; } = [];

    public string? SaveFile { get; set; }

    public string? OpenFile { get; set; }

    public string? Folder { get; set; }

    public List<string> FileDialogTitles { get; } = [];

    /// <summary>Text returned by <see cref="PromptText"/> when non-null.</summary>
    public string? PromptResult { get; set; }

    /// <summary>Last details view model passed to <see cref="ShowBoardEntryDetails"/>.</summary>
    public BoardEntryDetailsViewModel? LastEntryDetails { get; private set; }

    /// <summary>Optional test hook executed when <see cref="ShowBoardEntryDetails"/> is called.</summary>
    public Action<BoardEntryDetailsViewModel>? InspectEntryDetails { get; set; }

    /// <summary>Adjusts the PNG export options as the dialog would. The default accepts them unchanged.</summary>
    public Action<PngExportPreviewViewModel>? ReviewPng { get; set; }

    public bool ShowPngExportOptions(PngExportPreviewViewModel preview)
    {
        ReviewPng?.Invoke(preview);
        return true;
    }

    public bool OpenGameLink(Uri destination) { OpenedUrls.Add(destination); return true; }
    public List<Uri> OpenedUrls { get; } = [];

    public bool CheckPromptOption { get; set; }
    public string? PromptText(string title, string description, string fieldLabel, string initialValue, string confirmButtonText,
        string? note = null, PromptOption? extraChoice = null)
    {
        Questions.Add(title);
        if (extraChoice != null) extraChoice.Checked = CheckPromptOption;
        return PromptResult;
    }

    public void ShowBoardEntryDetails(BoardEntryDetailsViewModel details)
    {
        LastEntryDetails = details;
        InspectEntryDetails?.Invoke(details);
    }


    public void Inform(string title, string message, IReadOnlyList<string>? details = null) =>
        Messages.Add((title, details is null ? message : message + "\n" + string.Join("\n", details)));

    /// <summary>Runs after the save dialog closes, for example to create the chosen file behind the user's back.</summary>
    public Action? AfterSaveChoice { get; set; }

    public SaveFileChoice? ChooseSaveFile(string title, string filter, string suggestedName)
    {
        FileDialogTitles.Add(title);
        var choice = SaveFile is null ? null : new SaveFileChoice(SaveFile, File.Exists(SaveFile));
        AfterSaveChoice?.Invoke();
        return choice;
    }

    public string? ChooseOpenFile(string title, string filter)
    {
        FileDialogTitles.Add(title);
        return OpenFile;
    }

    public string? ChooseFolder(string title)
    {
        FileDialogTitles.Add(title);
        return Folder;
    }
}

/// <summary>
/// One open project wired as the app wires it, except that HTTP goes to a scripted handler serving the frozen
/// Steam Replay fixture and generated cover images. Nothing reaches the network.
/// </summary>
internal sealed class DesktopHarness : IAsyncDisposable
{

    private readonly string _root = Path.Combine(Path.GetTempPath(), "gametierlist-tests", Guid.NewGuid().ToString("N"));

    private DesktopHarness()
    {
        App = new AppServices(_root) { Dialogs = Dialogs };
        ProjectDirectory = Path.Combine(App.ProjectsFolder, "Test");
    }

    public FakeDialogs Dialogs { get; } = new();

    public AppServices App { get; }

    public string ProjectDirectory { get; }

    /// <summary>An empty folder for export output, inside the harness root that is deleted afterwards.</summary>
    public string ExportFolder => Directory.CreateDirectory(Path.Combine(_root, "exports")).FullName;

    public ProjectSession Session { get; private set; } = null!;

    public ProjectViewModel Project { get; private set; } = null!;

    /// <summary>Cover bytes served per image URL; tests may change them between requests.</summary>
    public Dictionary<string, byte[]> CoverBytes { get; } = new(StringComparer.Ordinal);

    /// <param name="wrapStore">Optionally wraps the session's store, for example to hold commits.</param>
    public static async Task<DesktopHarness> CreateAsync(bool serveCovers = true, bool servePage = true, Func<IProjectStore, IProjectStore>? wrapStore = null)
    {
        var harness = new DesktopHarness();
        var store = await SqliteProjectStore.CreateAsync(harness.ProjectDirectory, CancellationToken.None);
        harness.Session = await ProjectSession.OpenAsync(wrapStore?.Invoke(store) ?? store, CancellationToken.None);
        harness.Project = new ProjectViewModel("Test", harness.Session, harness.App, AppServices.ForProject(harness.ProjectDirectory), store);
        return harness;
    }
    public static byte[] Jpeg(byte shade)
    {
        using var bitmap = new SKBitmap(175, 250);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(new SKColor(shade, (byte)(255 - shade), 0x80));
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, 90);
        return data.ToArray();
    }

    /// <summary>
    /// Creates a collection from synthetic saved HTML.
    /// </summary>
    public async Task<CollectionViewModel> CreateCollectionAsync(bool excludeAll = true)
    {
        var acquisition = Project.Acquisition;
        acquisition.YearText = "2026";
        string path = Path.Combine(_root, "sample.html");
        await File.WriteAllTextAsync(path, Page(12));
        await acquisition.ReadAsync(path, CancellationToken.None);
        Assert.True(acquisition.HasPreview, acquisition.Failure);
        acquisition.CreateCommand.Execute(null);
        var view = Assert.IsType<CollectionViewModel>(Project.Content);
        await Ui.UntilAsync(() => view.Entries.Count == 12, "collection entries");
        await Ui.UntilAsync(() => !view.IsCheckingCovers, "collection cover check");
        if (excludeAll)
        {
            view.ExcludeAllCommand.Execute(null);
            await Ui.UntilAsync(() => view.Entries.All(e => !e.Included) && Project.SaveText == "Saved", "Exclude all saved");
        }

        return view;
    }

    public CollectionState Collection(CollectionViewModel view) => Session.Current.Collection(view.Id);

    /// <summary>Closes the project as the app does and opens it again from disk (no undo history survives).</summary>
    public async Task ReopenAsync()
    {
        Assert.True(await Project.PrepareToCloseAsync());
        await Project.DisposeAsync();
        var store = await SqliteProjectStore.OpenAsync(ProjectDirectory, CancellationToken.None);
        Session = await ProjectSession.OpenAsync(store, CancellationToken.None);
        Project = new ProjectViewModel("Test", Session, App, AppServices.ForProject(ProjectDirectory), store);
    }

    public async ValueTask DisposeAsync()
    {
        await Project.DisposeAsync();
        App.Dispose();
        SqliteConnection.ClearAllPools();

        // Disposing the project cancels background cover checks and thumbnail loads without awaiting them, so one can
        // still hold a cover file open for a moment. Wait for it to let go instead of failing the test in cleanup.
        await Ui.UntilAsync(TryDeleteRoot, "test folder deleted");
    }

    private bool TryDeleteRoot()
    {
        try
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, recursive: true);
            }

            return true;
        }
        catch (IOException ex) when ((ex.HResult & 0xFFFF) == 32)
        {
            return false;
        }
    }

    public static string Page(int count, bool mixed = false)
    {
        var annual = new { game_summary = Enumerable.Range(0,count).Select(n => new
            { appid = 1001 + n, demo = mixed && n == 1, playtest = mixed && n == 3, total_sessions = n, total_playtime_percentagex100 = n * 10 }) };
        return AnnualPage(annual, count, mixed);
    }

    public static string AnnualPage(object annual, int count, bool mixed = false, int year = 2026)
    {
        var query = new { queryKey = new object[] { "YIR","Get","synthetic",year }, state =
            new { status = "success", data = new { eResult = 1, privacy_state = 3, stats = new { year, playtime_stats = annual } } } };
        var data = JsonSerializer.Serialize(new { queries = new[] { query } });
        if (mixed) data = data.Replace("\"appid\":1003,\"demo\":false,", "\"appid\":1003,", StringComparison.Ordinal);
        var payload = JsonSerializer.Serialize(new { route = "/replay/:steamid/:year", renderContext =
            new { queryData = data } });
        return $"<div><div>STEAM REPLAY <div>{year}</div></div><div><div>{count}</div><div>Games Played</div></div></div>" +
            $"<script type='application/json' id='valve-ssr-data'>{payload}</script>";
    }
}

/// <summary>Wraps the session's store so a test can hold commits until it releases them.</summary>
internal sealed class HeldCommitStore(IProjectStore inner) : IProjectStore
{
    private TaskCompletionSource _release = CompletedSource();
    private int _fail;
    public void FailOnce() => Interlocked.Exchange(ref _fail, 1);

    /// <summary>Holds every later commit until the returned action runs.</summary>
    public Action Hold()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Volatile.Write(ref _release, release);
        return () => release.TrySetResult();
    }

    public Task<ProjectData> LoadAsync(CancellationToken cancellationToken) => inner.LoadAsync(cancellationToken);

    public async Task CommitAsync(ProjectChange change, CancellationToken cancellationToken)
    {
        await Volatile.Read(ref _release).Task.WaitAsync(cancellationToken);
        if (Interlocked.Exchange(ref _fail, 0) != 0) throw new ProjectStoreException("Synthetic failure.");
        await inner.CommitAsync(change, cancellationToken);
    }

    public ValueTask DisposeAsync() => inner.DisposeAsync();

    private static TaskCompletionSource CompletedSource()
    {
        var source = new TaskCompletionSource();
        source.SetResult();
        return source;
    }
}
