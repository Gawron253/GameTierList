# Development workflow

Start with [the active plan](ROADMAP.md) and [integration map](REUSE.md#integration-map). The application lives in `game/` on `main`. The [archived workflow](history/WORKFLOW.md) describes the frozen GT-05 solution, which has a different test suite and data format.

## Branch workflow

Use the project checkout for one development task at a time. Start a short-lived branch from current `main`. Keep related changes together through testing and the pull request. Coordinate with the developer already working on a change before editing it. Separate worktrees are useful for simultaneous work.

After an approved merge, fast-forward local `main` and verify that it contains the feature commits before removing merged branches. Check ignored files in any temporary checkout. Portable applications can store projects, settings and artwork next to the executable. Preserve and verify those files privately before removing old builds. Keep generated binaries and project backups out of Git.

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

Use the active [solution](../game/GameTierList.slnx) under `game/`. The root solution remains the GT-05 donor. Build the app independently and use temporary project roots with synthetic fixtures and fake HTTP.

```powershell
Set-Location game
dotnet restore GameTierList.slnx --locked-mode --disable-build-servers -m:1
dotnet build tests/GameTierList.Desktop.Tests --no-restore --disable-build-servers -m:1
dotnet test --project tests/GameTierList.Desktop.Tests --no-build --filter-class GameTierList.Desktop.Tests.GameFlowTests
dotnet build GameTierList.slnx --no-restore --disable-build-servers -m:1 --no-incremental
dotnet test --solution GameTierList.slnx --no-build
git diff --check
git diff --cached --check
```

For an offline restore with a populated NuGet cache, append `--source "$env:USERPROFILE\.nuget\packages"` to the restore command. All dotnet commands in this block run from `game/`. Check the output path if the expected tests are missing. A successful root build exercises the old app.

### Focused checks

Run the relevant classes after building the corresponding test project, then run the full suite. Use `dotnet test --project tests/GameTierList.Infrastructure.Tests --no-build --filter-class GameTierList.Infrastructure.Tests.SteamStoreTests` as an example. Check namespaces for classes in subfolders.

| Area | Start with | What else to verify |
| --- | --- | --- |
| Replay | [Parser and page cases](../game/tests/GameTierList.Infrastructure.Tests/), including failure, link and importer tests | Exact membership and count review, invalid input, no accidental second request. |
| Curation | [GameFlowTests](../game/tests/GameTierList.Desktop.Tests/GameFlowTests.cs) including [selection and board order](../game/tests/GameTierList.Desktop.Tests/SelectionOrderTests.cs), plus [NumericFilterTests](../game/tests/GameTierList.Core.Tests/NumericFilterTests.cs) | Compare saved AppIDs with checked Replay rows. Verify filtered order on new boards, confirmed Unranked changes, independent placements and manual collection order on reopen. |
| Details | ProviderHttpTests, OnlineDetailsTests, SteamStoreTests, SteamGridDbTests, WikidataNamesTests and [SteamLookupFlowTests](../game/tests/GameTierList.Desktop.Tests/SteamLookupFlowTests.cs) | Test delayed replies, cancellation, hidden rows, missing fields, wrong AppID, manual edits and offline reopening. |
| Ranking and refresh | [BoardTests](../game/tests/GameTierList.Core.Tests/BoardTests.cs), BoardViewKeyboardTests and GameFlowTests | Assert pins, copy numbers and placements across distinct boards after refresh, undo and restart. |
| Storage and export | [Session tests](../game/tests/GameTierList.Infrastructure.Tests/Session/ProjectSessionTests.cs), [exports](../game/tests/GameTierList.Infrastructure.Tests/Exports/ExportTests.cs) and GameFlowTests | Compare saved state, pixels and files. Add negative archive and interruption cases from the [test inventory](REUSE.md#tests-worth-recovering). |

### Offscreen preview

Set `$env:GTL_PREVIEW_IMAGES = Join-Path $PWD '../artifacts/game-preview'` before the focused test from `game/`. The runner measures and arranges the WPF window content on an STA dispatcher and writes PNGs without showing a desktop window. Use a fresh render folder when retaining earlier evidence. Do not capture real projects, URLs, credentials or profile information.

The game flow exercises a synthetic annual import, manual selection, lookup, filter, ranking, undo, redo, PNG export, archive import into a new folder and offline reopen at 904 × 530, 1044 × 666 and 1240 × 820. It compares pinned entries and tier placements. Other cases check unclassified rows and count review, declining and accepting updates, Games only with undo, cancellation and late results following a title edit.

GT-15 includes `sorting`, `filtering`, `review-selected`, `board-source` and `ordered-tray` renders at 904 × 530 and 1240 × 820. Run the full `GameFlowTests` class for both column and selection cases. For the Steam round trip run `dotnet test --project tests/GameTierList.Desktop.Tests --no-build --filter-class GameTierList.Desktop.Tests.SteamLookupFlowTests`. The latter uses a fake transport and generated image bytes.

### Storage and compatibility

Preview 7 keeps v4. Validate the complete Replay before [retaining the selection](../game/src/GameTierList.Core/Source.cs). For a partial import [ReplayStorage](../game/src/GameTierList.Infrastructure/Storage/ReplayStorage.cs) writes only the checked games and stores the original positions, full regular count and count acknowledgement alongside the first retained row. Earlier v4 readers see a reviewed subset with contiguous positions. Existing projects keep their existing rows. The [selection and board tests](../game/tests/GameTierList.Desktop.Tests/SelectionOrderTests.cs) check the database, independent board orders, undo, redo and restart. [GameFlowTests](../game/tests/GameTierList.Desktop.Tests/GameFlowTests.cs) checks archive transfer and lookup scope.

Use `GameTierListDataV4/game-projects` and portable settings beside the executable. If writing fails, the user can choose another parent folder for the session. Use the project session for all edits. It owns ordered autosave, project-wide history, recovery, flush and close. Boards pin included games by persistent game key with explicit copy numbers. Changing a collection never silently refreshes a board. Snapshots retain the original annual sequence and statistics. The project database identifies itself as `GameTierList.ReplayProject` v4. The separate `.gamerankx` archive imports to a new folder. Do not open or upgrade data from other applications or older branches.

Preview 2 used schema v1, Preview 3 used v2 and Preview 4 used v3. All stay isolated. Schema and archive v4 require the current build. A future upgrade would read a separately authorized copy, generate and validate a game key map, remap occurrences, collection entries and numbered board keys, retain hashes and write a new project in a fresh directory. Compare every ordered fact, placement and asset before accepting it. No such migration runs here.

The [manual](../game/tests/GameTierList.Desktop.Tests/ManualFlowTests.cs), [gallery](../game/tests/GameTierList.Desktop.Tests/GalleryTests.cs) and [year](../game/tests/GameTierList.Desktop.Tests/YearTests.cs) cases belong to GameFlowTests. Run the entire desktop test project to include the header and archive checks. Screenshots include manual-games, cover-choices, choose-years and year-stats at both 904 and 1240 DIPs. Rejected-version cases use generated SQLite headers only. Never point them at previous user projects.

### Preview 5 checks

Run these in game/ after the locked build, with the offscreen output variable set if images are wanted.

```powershell
dotnet test --project tests/GameTierList.Infrastructure.Tests --no-build --filter-class GameTierList.Infrastructure.Tests.LibraryFileTests
dotnet test --project tests/GameTierList.Desktop.Tests --no-build --filter-method 'GameTierList.Desktop.Tests.GameFlowTests.GameInformation*'
dotnet test --project tests/GameTierList.Desktop.Tests --no-build --filter-method 'GameTierList.Desktop.Tests.GameFlowTests.SteamLibrary*'
dotnet test --project tests/GameTierList.Desktop.Tests --no-build --filter-method 'GameTierList.Desktop.Tests.GameFlowTests.ProductLibrary*'
```

Check game-info, steam-library, GOG-matches and Epic-matches at both widths. Verify edition labels after hiding and restoring a row, source and UTC date, and access to Apply, Cancel and Create collection. The dialogs and network use fakes. Never use a real library, browser or account for these tests.

### Local package

Run `./tools/release/Build-Release.ps1` from the active solution in PowerShell 7. It creates a new self-contained x64 folder and ZIP, includes applicable notices, refuses collisions and uploads nothing. For a revision-stamped package run in a clean source archive of the commit and supply `-Revision` with the full SHA, `-OutputDirectory` with a fresh destination and optional `-PackageSource` with the populated cache path. The preview was built from an archive containing only `game/`. The self-contained desktop test runner used copies of the packaged DLLs in an isolated folder. Verify the executable version, unpacked file hashes, ZIP checksum and absence of project data or credentials before handing it over.

### Verify a committed preview

From the repository root in PowerShell 7.4 or newer, set the session SDK on PATH, use the cached dependencies and choose a fresh destination. [Test-Preview.ps1](../game/tools/release/Test-Preview.ps1) snapshots the committed game tree, calls the existing package builder, checks version, guide, notices, checksum and every ZIP member, then runs the self-contained desktop tests using copies of the packaged DLLs in a separate folder. Its RID-specific restore only touches the source snapshot. Run only on a trusted local revision. The script leaves all earlier packages alone.

```powershell
./game/tools/release/Test-Preview.ps1 -Revision (git rev-parse HEAD) -OutputDirectory (Join-Path $PWD 'artifacts')
```

With a built solution, run these from game/ for GT-16. The recovery tests start a local worker executable from the normal sibling bin directory. Allow test processes and redirected pipes. No existing app process is selected. Set GTL_PREVIEW_IMAGES to an isolated folder to record screenshots and library-timings.txt. Timings are observations, with no machine-specific pass threshold.

```powershell
dotnet test --project tests/GameTierList.Infrastructure.Tests --no-build --filter-class GameTierList.Infrastructure.Tests.RecoveryTests
dotnet test --project tests/GameTierList.Infrastructure.Tests --no-build --filter-class GameTierList.Infrastructure.Tests.TransferTests
dotnet test --project tests/GameTierList.Infrastructure.Tests --no-build --filter-class GameTierList.Infrastructure.Tests.Exports.ExportTests
dotnet test --project tests/GameTierList.Infrastructure.Tests --no-build --filter-class GameTierList.Infrastructure.Tests.Session.ProjectSessionTests
dotnet test --project tests/GameTierList.Desktop.Tests --no-build --filter-method 'GameTierList.Desktop.Tests.GameFlowTests.Release*'
dotnet test --project tests/GameTierList.Desktop.Tests --no-build --filter-method 'GameTierList.Desktop.Tests.GameFlowTests.DamagedProjects*'
dotnet test --project tests/GameTierList.Desktop.Tests --no-build --filter-method 'GameTierList.Desktop.Tests.GameFlowTests.SteamLibraryAtLimit'
```

## Release checks

Use a fresh build directory and synthetic projects. Record pass, failure or untested for each row in the [verification record](ROADMAP.md#verification-record). The preview has passed automated offline checks. The following list defines the remaining work before a wider release.

1. **End-to-end test.** On a clean Windows x64 profile without an SDK, launch the extracted package. Exercise the project picker, both import paths with test inputs or fakes, unresolved rows and manual count review. Enter a manual title and cover. Create two collections sharing an AppID and two boards with distinct rankings. Close, restart offline and compare the saved state.
2. **Desktop interaction.** Check actual keyboard focus, screen-reader names, drag insertion after scrolling and wrapping, the sidebar and inspector in narrow windows, native file dialogs and mixed monitor scaling. Check theme persistence and high contrast. Offscreen tests cannot settle these questions.
3. **Recovery.** Use disposable projects only. Check simultaneous access, failure during queued edits, retry, discard and close. Test forced interruption with the converted worker and verify the entire old or new revision after reopening. Do not target a running user's app.
4. **Transfer.** Compare a PNG with and without Unranked, the numbered cover files and manifest, and an archive imported as a new project. Check missing art, Unicode titles, damaged files and interruption. Confirm originals and unrelated projects are unchanged.
5. **Compatibility.** Keep automated tests offline with fake HTTP. Track real Replay and provider behavior separately, using only authorized non-identifying outcomes. Record unsupported formats, metadata coverage and open provider or artwork limits before distribution. Never check in user projects, artwork, pages, links, identifiers, credentials or logs containing them.
6. **Package evidence.** Record the source revision, app version, locked restore, build warnings, tests and skips. Compare ZIP entries and packaged files by hash. Verify the notices and guide, run the desktop suite against the packaged DLLs in an isolated folder and ensure older ZIPs remain untouched. Local packaging does not publish a release.
