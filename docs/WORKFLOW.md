# Development workflow

## Local setup

Use Windows x64, Git and the .NET 10 SDK selected by [game/global.json](../game/global.json). Run PowerShell from the checkout root. A runtime-only system installation can mask a user-installed SDK. In that case, use this session-only adjustment.

```powershell
$localSdk = Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet'
if (Test-Path (Join-Path $localSdk 'sdk\10.0.404')) {
    $env:PATH = "$localSdk;$env:PATH"
}
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
dotnet --version
git status --short --branch
```

The setup check found SDK 10.0.404 in that location. No machine-wide PATH change is needed.

## Conversion checks

Use the active [solution](../game/GameTierList.slnx) under `game/`. The root solution remains the GT-05 donor. Stay on the conversion branch. Build the new app independently and use temporary project roots with synthetic fixtures and fake HTTP.

```powershell
Set-Location game
dotnet restore GameTierList.slnx --locked-mode
dotnet build tests/GameTierList.Desktop.Tests --no-restore --disable-build-servers -m:1
dotnet test --project tests/GameTierList.Desktop.Tests --no-build --filter-class GameTierList.Desktop.Tests.GameFlowTests
dotnet build GameTierList.slnx --no-restore --disable-build-servers -m:1 --no-incremental
dotnet test --solution GameTierList.slnx --no-build
git diff --check
git diff --cached --check
```

With a populated NuGet cache, append `--source "$env:USERPROFILE\.nuget\packages"` to locked restore for offline verification. The local verification used this cache.

### Offscreen preview

Set `$env:GTL_PREVIEW_IMAGES = Join-Path $PWD '../artifacts/game-preview'` before the focused test from `game/`. The runner measures and arranges the WPF window content on an STA dispatcher and writes PNGs without showing a desktop window. Use a fresh render folder when retaining earlier evidence. Do not capture real projects, URLs, credentials or profile information.

The game flow exercises a synthetic annual import, manual selection, lookup, filter, ranking, undo, redo, PNG export, archive import into a new folder and offline reopen at 904 × 530, 1044 × 666 and 1240 × 820. It compares pinned entries and tier placements. Other cases check unclassified rows and count review, declining and accepting updates, Games only with undo, cancellation and late results following a title edit.

### Storage and compatibility

Use `GameTierListData/game-projects` and portable settings beside the executable. If writing fails, the user can choose another parent folder for the session. Use the project session for all edits. It owns ordered autosave, project-wide history, recovery, flush and close. Boards pin included games by Steam AppID with explicit copy numbers. Changing a collection never silently refreshes a board. Snapshots retain the original annual sequence and statistics. The project database identifies itself as `GameTierList.ReplayProject` v1. The separate `.gamerankx` archive imports to a new folder. Do not open or upgrade data from other applications or older branches.

### Local package

Run `./tools/release/Build-Release.ps1` from the active solution in PowerShell 7. It creates a new self-contained x64 folder and ZIP, includes applicable notices, refuses collisions and uploads nothing. For a revision-stamped package run in a clean source archive of the commit and supply `-Revision` with the full SHA, `-OutputDirectory` with a fresh destination and optional `-PackageSource` with the populated cache path. The preview was built from an archive containing only `game/`. The self-contained desktop test runner used copies of the packaged DLLs in an isolated folder. Verify the executable version, unpacked file hashes, ZIP checksum and absence of project data or credentials before handing it over.

## Historical root solution

The following commands, branch conventions, milestones and schema versions are historical GT-05 notes. Use the conversion instructions above for active work.

## One task at a time

One T3 thread can handle consecutive milestones in the same worktree. A worktree is a separate folder with its own checked-out branch. Its original name does not limit the tasks you can do there. After a merge, bring the clean checkout up to date with `main` before starting the next branch. Use a second worktree for independent work that needs to happen at the same time.

1. Read the [roadmap](ROADMAP.md) and check the active branch and working tree. Start from the first ready task within the requested scope. Use a short branch such as `gt-01-replay-parser` from up-to-date `main`. A T3 worktree can supply that branch automatically.
2. Write the expected result before implementing. For a parser, compare exact ordered IDs. For a saved edit, close and reopen a real temporary database. For UI work, exercise the visible result with keyboard and mouse.
3. Build the smallest working change. Keep host-specific behavior inside the appropriate adapter. Keep tests offline, with hand-built fixtures and temporary storage. Separate opt-in live evidence from repeatable checks.
4. Run the focused tests first, then the solution checks below. Inspect the diff, tracked files and logs for personal information. Update the roadmap and report anything unverified.
5. Commit related code, tests, lock files and documentation together. A local handoff should identify the branch, commit, evidence and next step. When publishing a change is requested, open a focused PR against `main` with the task ID, user impact, verification and limitations. Keep release publication separate.

## Build and test

The solution targets .NET 10 with nullable reference types and warnings as errors. [Central package versions](../Directory.Packages.props) pin AngleSharp, Microsoft.Data.Sqlite and xUnit v3. Tests run on Microsoft.Testing.Platform. Each project has a tracked lock file. The tests use synthetic HTML and JSON, fake HTTP and temporary SQLite files. The Desktop projects require Windows and the .NET 10 Windows Desktop runtime.

For intentional dependency changes run `dotnet restore GameTierList.slnx --force-evaluate` once and inspect the lock files. A fresh checkout needs the locked restore below before using `--no-restore`. Package restore may need NuGet access.

Run the relevant focused group first. Build the corresponding test project before using `--no-build`. These checks cover annual previews, rejection categories, saved pages and browser links, public import, collection storage, providers with fake HTTP and the WPF window.

```powershell
dotnet build tests/GameTierList.Infrastructure.Tests --no-restore --disable-build-servers -m:1
dotnet test --project tests/GameTierList.Infrastructure.Tests --no-build --filter-class GameTierList.Infrastructure.Tests.ReplayParserTests
dotnet test --project tests/GameTierList.Infrastructure.Tests --no-build --filter-class GameTierList.Infrastructure.Tests.ReplayParserFailureTests
dotnet test --project tests/GameTierList.Infrastructure.Tests --no-build --filter-class GameTierList.Infrastructure.Tests.SavedReplayPageTests --filter-class GameTierList.Infrastructure.Tests.ReplayLinkTests
dotnet test --project tests/GameTierList.Infrastructure.Tests --no-build --filter-class GameTierList.Infrastructure.Tests.ReplayImporterTests
dotnet test --project tests/GameTierList.Infrastructure.Tests --no-build --filter-class GameTierList.Infrastructure.Tests.CollectionStoreTests --filter-class GameTierList.Infrastructure.Tests.CollectionEditorTests --filter-class GameTierList.Infrastructure.Tests.GameDetailsTests
dotnet test --project tests/GameTierList.Infrastructure.Tests --no-build --filter-class GameTierList.Infrastructure.Tests.ProviderHttpTests --filter-class GameTierList.Infrastructure.Tests.OnlineDetailsTests --filter-class GameTierList.Infrastructure.Tests.SteamGridDbTests --filter-class GameTierList.Infrastructure.Tests.WikidataNamesTests --filter-class GameTierList.Infrastructure.Tests.SteamStoreTests
dotnet test --project tests/GameTierList.Infrastructure.Tests --no-build --filter-class GameTierList.Infrastructure.Tests.ProjectTests --filter-class GameTierList.Infrastructure.Tests.BoardTests
dotnet build tests/GameTierList.Desktop.Tests --no-restore --disable-build-servers -m:1
dotnet test --project tests/GameTierList.Desktop.Tests --no-build --filter-method 'GameTierList.Desktop.Tests.ReplayWindowTests.Project*' --filter-method 'GameTierList.Desktop.Tests.ReplayWindowTests.Views*' --filter-method 'GameTierList.Desktop.Tests.ReplayWindowTests.Board*'
dotnet test --project tests/GameTierList.Desktop.Tests --no-build --filter-method 'GameTierList.Desktop.Tests.ReplayWindowTests.Online*'
dotnet test --project tests/GameTierList.Desktop.Tests --no-build
```

Run the full checks from the repository root, stopping on failure. Repeat the staged diff check after staging the change.

```powershell
dotnet restore GameTierList.slnx --locked-mode
dotnet build GameTierList.slnx --no-restore --disable-build-servers -m:1 --no-incremental
dotnet test --solution GameTierList.slnx --no-build
git diff --check
git diff --cached --check
```

On 2026-12-16, SDK 10.0.404 on Windows x64 passed 197 focused infrastructure cases (46 storage/editor/details, 27 HTTP, 6 coordination, 81 SteamGridDB, 37 Wikidata) and 36 desktop cases, including 10 online cases. Locked restore and the single-worker rebuild succeeded with zero warnings and errors. The full offline suite passed 433 of 433 with no skips, including the 200 parser and import cases.

The [public import tests](../tests/GameTierList.Infrastructure.Tests/ReplayImporterTests.cs) use an injected HTTP handler. Keep assertions on the exact sequence of GETs, including zero requests for invalid input and no requests after denial, cancellation or an invalid redirect. Check both declared and streaming body limits. Compare ordered rows by field against the saved reader. Do not put live links in test cases or logs.

Record the number of tests actually executed and any skips. When configuring Windows CI, mirror the locked commands with read-only repository permissions and no provider secrets. Add packaging after GT-06. No hosted jobs or release triggers are configured.

### GT-05 offscreen preview

The [desktop tests](../tests/GameTierList.Desktop.Tests/ReplayWindowTests.cs) build the actual window on a WPF dispatcher without showing it. They read a temporary synthetic page, check visible AppIDs and warnings, and verify layout at two sizes. A fake transport and browser action exercise paste, year detection, **Import games**, duplicate clicks, cancellation and explicit fallback. To inspect just the app content, run this after the desktop test project builds.

```powershell
$env:GTL_PREVIEW_IMAGES = Join-Path $PWD 'artifacts\gt04-preview'
dotnet test --project tests/GameTierList.Desktop.Tests --no-build
Remove-Item Env:GTL_PREVIEW_IMAGES
```

Inspect the initial screen (`empty.png`, `compact.png`), inputs (`link.png`, `file.png`, `options.png`), requests (`importing.png`, `denied.png`) and results (`preview.png`, `manual.png`, `mismatch.png`) in the ignored output directory. These older screens cover standalone compatibility.

Inspect the collection flow at both sizes in `review-904.png`, `choices-904.png`, `collection-904.png`, `edit-904.png`, `failed-904.png`, `copy-904.png` and their `1044` counterparts. These checks operate the grid controls and buttons and inject file paths and discard responses. They use WPF rendering without screen capture or desktop input. They do not exercise live Steam access, browser launch, browser save behavior, native dialogs, physical keyboard or mouse input. For an interactive run after building, use `dotnet run --project src/GameTierList.Desktop --no-build`.

For curation alone run `dotnet test --project tests/GameTierList.Desktop.Tests --no-build --filter-method 'GameTierList.Desktop.Tests.ReplayWindowTests.Curation*'`. The 11 cases in [curation](../tests/GameTierList.Desktop.Tests/CollectionCurationTests.cs) and [table controls](../tests/GameTierList.Desktop.Tests/CollectionTableTests.cs) exercise a virtualized 130-row list, manual and sorted views, filtered moves, pending decisions, Games only, keyboard commands, failure recovery and ordered SQLite comparisons. Inspect `filtered-904.png`, `pending-904.png`, `sorted-904.png` and their `1044` counterparts. Header tests hit-test the rendered WPF visuals offscreen. They do not simulate OS-level keyboard or pointer input.

For the [GT-04 desktop checks](../tests/GameTierList.Desktop.Tests/CoverTests.cs), use `dotnet test --project tests/GameTierList.Desktop.Tests --no-build --filter-method 'GameTierList.Desktop.Tests.ReplayWindowTests.Covers*'`. Check `details-904.png`, `covers-904.png`, `offline-covers-904.png` and their larger counterparts. The tests generate temporary geometric pixels without reading any personal library. The [infrastructure tests](../tests/GameTierList.Infrastructure.Tests/GameDetailsTests.cs) use synthetic manifests, cache directories, StoreItem records and real temporary SQLite files.

For the setup and retry flow use the `Online*` method filter above. Check `online-key-904.png`, `online-names-904.png`, `online-partial-904.png` and their larger counterparts. Refresh the [lookup screenshot](images/lookup.png) from the empty key form. Never use a real key. [The integration check](../tests/GameTierList.Desktop.Tests/OnlineIntegrationTests.cs) sends a synthetic Replay and a generated portrait through separate fake HTTP handlers, the production decoder, WPF and a new temporary SQLite file. No OS input or real provider calls are required.

### Managed projects

The app starts in the project picker. Use [ProjectTests](../tests/GameTierList.Infrastructure.Tests/ProjectTests.cs) and [ProjectWindowTests](../tests/GameTierList.Desktop.Tests/ProjectWindowTests.cs) with temporary roots. Inspect `picker-1044.png`, `project-review-904.png`, `project-sidebar-904.png`, `reopened-1044.png` and the recovery renders. The older standalone flow remains an internal test harness. Refresh the README from the project renders only.

[Projects](../src/GameTierList.Infrastructure/Data/Projects.cs) probes the chosen data root, stages new databases and publishes each as `projects/<name>/project.sqlite`. A separate application ID identifies projects. Newly created projects start at schema 1. The ordered collection rows store explicit annual DTOs with all choices. Covers are checksummed, stored separately and scoped to collection ID plus game ID. Two imports of an edited copy can reuse local IDs without collision. Each remains independent. The exclusive handle on `project.lock` protects the session. A leftover lock filename alone has no effect.

[ProjectSession](../src/GameTierList.Infrastructure/Data/ProjectSession.cs) serializes immutable revisions using SQLite transactions with full synchronization. A failed commit rolls back and suspends the queue. Retry keeps its order. Discard restores the last committed revision and clears histories. Close waits for the writer and keeps the lock if saving failed. Direct edits require a valid title and one included game. The editor keeps invalid changes in memory for correction. The picker initially uses `data` beside the executable and remembers a different root for the current run only.

GT-04A passed all 8 storage and 6 project desktop cases, then locked restore, a single-worker rebuild with zero warnings and errors, and 447 offline tests without skips. The rollback test injects an exception inside the transaction. Real power loss, native folder dialogs and physical input remain untested.

### SQLite v1

The v1–v3 sections describe the standalone `.gamerank` files used through GT-04. [GT-04A](ROADMAP.md#gt-04a-projects-and-autosave) introduces a separate, app-managed project database. Keep the existing read-only and new-file rules for standalone files. Inside a project, confirm collection creation once and autosave subsequent edits through the project session.

The [review](../src/GameTierList.Desktop/MainWindow.Collection.cs) holds changes in memory. Regular games start included. Demos and playtests start skipped. Every unknown row needs an explicit choice. Manual-only, missing and mismatched totals require acknowledgement. At least one row must be included. Titles default to `Steam App <AppID>`. Only overrides are stored.

[CollectionEditor](../src/GameTierList.Core/CollectionEditor.cs) keeps manual order, choices and title overrides in memory. Its undo history includes IDs of previously included non-games while Games only is active. The checkbox changes choices globally. Pending decisions and count acknowledgement remain separate. [View filters](../src/GameTierList.Core/CollectionFilter.cs) constrain bulk edits and moves. Sorting is confined to the desktop view. The v1 schema stores the resulting decisions and manual order, including skipped rows. View settings, the Games only restoration list and undo history end with the editing session.

[CollectionStore](../src/GameTierList.Infrastructure/Data/CollectionStore.cs) writes a new sibling file with pooling off and foreign keys enabled. All [v1 tables](../src/GameTierList.Infrastructure/Data/Schema.cs) and rows commit together. After closing the connection, a non-replacing rename publishes the file. Cancellation before publication and ordinary failures remove the staging file. A late cancellation after publication leaves a saved file. A hard process interruption may leave an unpublished `.gtl-tmp` file. No automatic cleanup of unrelated files is attempted.

Open holds a Windows read share through connection disposal. It checks the [SQLite header](https://www.sqlite.org/fileformat2.html#file_format_version_numbers) for rollback format in both version bytes before connecting. Even a [read-only WAL connection](https://www.sqlite.org/wal.html#read_only_databases) can create companion files. V1 rejects WAL mode and refuses to open a project with a `-wal`, `-shm` or `-journal` companion. It checks again after reading and never removes these files. Missing files now fail at the filesystem check before SQLite runs.

The read-only transaction checks the application ID, format version, row counts, positions and review rules. One standalone file holds one year. Local IDs link annual observations to ordered choices, including skipped rows. The original source ordinal stays independent of collection position. Importing creates a new project collection. Shared title validation rejects unpaired UTF-16 surrogates before staging. Failed saves freeze the draft until retry or discard. Discard restores the last saved collection or returns a new import to the welcome screen.

The [storage tests](../tests/GameTierList.Infrastructure.Tests/CollectionStoreTests.cs) use temporary files, close and reopen connections and compare ordered fields directly. They exercise failed inserts, cancellation on either side of commit, a competing writer and invalid projects. Run `git ls-files -- src/GameTierList.Infrastructure/Data` after staging to verify both storage sources are tracked. The root `/data/` folder stays ignored.

### SQLite v2 and local images

New files with source titles or covers use v2 unless a SteamGridDB cover requires v3. The extra strict `details` table stores a source title, normalized RGB24 thumbnail and SHA-256 checksum by local game ID. Manual titles stay in `choices` and take precedence. No source path, manifest, portrait hint, original image or Replay page is stored. Invalid thumbnail lengths or checksums leave the game available with a missing image. Opening remains read-only. V1-only builds reject v2. Edits always target a new file.

### SQLite v3 and grid credit

Saving at least one SteamGridDB portrait adds a nullable positive `steam_grid_id` to `details` and sets user_version to 3. Credit follows the cover through undo and reopen. A local replacement drops that credit. The app builds a tooltip from the number without opening a connection. Older readers reject v3. No stored URL, API key, original download, external cache or in-place migration is required.

[Local lookup](REPLAY.md#gt-04--game-details) and [image decoding](../src/GameTierList.Desktop/CoverImages.cs) run on a worker. PNG and JPEG files are capped at 8 MiB, 8,192 pixels per edge and 16 million pixels. Cancellation is checked between files and before applying the batch. A native decode already in progress may finish first. Center crops are cached as 200 × 300 pixels at 180,000 bytes each, with a limit of 800 covers per collection. Display bitmaps are reused by immutable cover identity. Original resolution, EXIF orientation and transparency are not preserved. Reopening requires neither the source folder nor an image codec for the saved pixels.

## Data flow and recovery

- **Import** — Decode an immutable source snapshot, then show a preview. On confirmation, resolve each Steam AppID to a stable local game ID. Persist the original year, source order and optional statistics with the snapshot. Repeat imports should present changes before applying them.
- **Curate** — Collection entries reference games and own selection, display order, chosen art and title overrides. Search and filters change the view. A board starts with included entries in Unranked and pins its own titles, art and placements. A game can appear once per board and on several boards.
- **Save** — Use one writer, SQLite transactions, foreign keys and explicit positions. Only a committed revision is saved. Suspend dependent edits on failure and let the user retry or restore the durable state. Undo and redo go through the same checks.
- **Enrich** — Preserve games without metadata. Use a title fallback such as `Steam App 902`. Validate images before caching and check the active request before applying a result. Optional providers must work independently. Keep credentials outside databases and archives.
- **Export** — Render from a saved revision, including entries outside the viewport. Validate temporary output before replacing an existing file. For project imports, verify size limits, relative paths, schema, domain invariants and images in staging before installation.

## Ready for a local release

From a clean writable folder on a Windows machine without a development SDK, launch the packaged app, import a test year, curate, rank, restart offline and export. Verify keyboard navigation, scaled display, a missing cover, interrupted save and a failed export over an existing file. Record results for that exact package and check redistributable notices.

### GT-04B views

The [view tests](../tests/GameTierList.Desktop.Tests/ViewTests.cs) share the real WPF window and a temporary project. Inspect `inspector-1044.png`, `poster-columns-904.png`, `light-cards.png` and `table-detail-904.png`. Include the upstream MIT notice in local builds. The project and view group passed all nine cases. Locked restore and rebuild succeeded with zero warnings and errors. The suite passed 450 cases without skips. Windows high contrast and system preferences were simulated. Test actual Windows preference changes, UI Automation and physical input separately.

### GT-04C Steam preview

[Store tests](../tests/GameTierList.Infrastructure.Tests/SteamStoreTests.cs) and [desktop integration](../tests/GameTierList.Desktop.Tests/SteamProjectTests.cs) use generated responses and pixels. Run the SteamStoreTests, ProviderHttpTests, OnlineDetailsTests, CollectionEditorTests and ProjectTests classes together, followed by the Online*, Project* and Views* desktop methods. Inspect `steam-start-904.png` and `steam-partial-1044.png`. Refresh the README lookup image from the first render. Keep live service checks separate.

The focused run passed 82 infrastructure cases and 23 offscreen cases. The full locked run passed all 487 tests with no skips and zero build warnings or errors. At both window sizes the real decoder, project writer and a fresh window retained a synthetic 300 × 450 portrait and title with no second lookup. The existing SteamGridDB decoder still requires 600 × 900. Imported overrides with surrounding spaces now survive untouched. See [access and caching limits](REUSE.md#steam-store-browse).

### GT-05 tier boards

[Board creation](../src/GameTierList.Core/Boards.cs) pins one card per included game in manual order. [Project board commands](../src/GameTierList.Infrastructure/Data/ProjectBoards.cs) protect the collection reference and card list. Undo and redo change tier layout and placements on one board. They survive navigation for the session. Sidebar operations have no undo. Confirm board deletion and block collection deletion while referenced.

[Board storage](../src/GameTierList.Infrastructure/Data/BoardStore.cs) upgrades managed schema 1 to 2 with the first board commit, in the same transaction. The new tables hold ordered boards with tier IDs, names, RGB colors and ordered game IDs, ordered pinned cards, and SHA-256 keyed RGB pixels shared across boards. Grid credit belongs to the card. The unranked tray is the unplaced subsequence of the original cards. Reordering or ranking never rewrites those pins. Deleting the last reference removes the board image row. The schema stays at 2. Earlier builds reject it. To test with an older project, close it and use a copy of the complete data folder. Standalone collection formats are separate.

Run the BoardTests and ProjectTests classes and Board*, Views* and Project* desktop methods above. [Storage tests](../tests/GameTierList.Infrastructure.Tests/BoardTests.cs) cover rollback of the upgrade, history isolation, corrupt pins and layouts, cover checksums and offline restart. [Window tests](../tests/GameTierList.Desktop.Tests/BoardWindowTests.cs) exercise a 130-entry source, duplicate titles, keyboard focus, clicks, insertion geometry at wrapped and scrolled targets, tier editing, switching, sidebar changes, failed save and recovery. Inspect `board-1044.png`, `board-904.png`, `board-tier-904.png`, `board-sidebar-904.png` and `solo-board.png` using [offscreen preview](#offscreen-preview).

The focused checks passed 17 infrastructure and 18 desktop cases. Locked restore and the single-worker rebuild succeeded with zero warnings and errors. All 504 offline tests passed with no skips. Routed events and control geometry were tested offscreen. Actual mouse capture, edge scrolling under a held pointer, physical keyboard input, display scaling and a clean Windows profile remain unverified.
