# GameTierList

Portable Windows x64 tier boards for games imported from Steam Replay.
Target stack is C# on .NET 10 with WPF and local SQLite storage.

## Start here

Use [the roadmap](docs/ROADMAP.md) for order and status, [the workflow](docs/WORKFLOW.md) for setup and verification, [Replay](docs/REPLAY.md) for the parser and preview and [the reuse review](docs/REUSE.md) before porting code. Update the relevant milestone with evidence when behavior changes.

## Active conversion

Work in [game/](game/) on this branch. See [conversion checks](docs/WORKFLOW.md#conversion-checks). Use the session-local SDK at the repository root, then run these commands from the converted solution. The root solution and GT-05 instructions below remain the historical donor. Keep their builds separate.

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

The conversion uses the original project's Application layer and project-wide history. Scope Steam AppIDs to their collection and annual snapshots. Boards pin games and allow explicit numbered copies. Updates require review. Use [isolated storage](docs/WORKFLOW.md#storage-and-compatibility). No migration or writes to previous data. Keep the network, privacy, source, image, explicit action and offline test boundaries below in force.

## Historical GT-05 checks

Use the [session-local SDK setup](docs/WORKFLOW.md#local-setup) at the repository root. Start a fresh checkout with `dotnet restore GameTierList.slnx --locked-mode`. Run the relevant focused tests, then the full checks.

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

dotnet restore GameTierList.slnx --locked-mode
dotnet build GameTierList.slnx --no-restore --disable-build-servers -m:1 --no-incremental
dotnet test --solution GameTierList.slnx --no-build
git diff --check
git diff --cached --check
```

The GT-05 checks passed 504 offline cases with no skips. Use the [offscreen WPF checks](docs/WORKFLOW.md#offscreen-preview) for layout and preview behavior without taking over the desktop. Keep real Replay pages, share links, user identifiers, artwork, local projects and keys out of Git and test output.

## Boundaries

- Under `src/GameTierList.*`, Core owns Replay classification, identity and ranking rules. Infrastructure handles external formats, assets and SQLite. Desktop owns WPF. Introduce Application for coordination when needed.
- Follow the [shared-link decision](docs/REPLAY.md#import-from-a-shared-link). Only a click on **Import games** may request one public Replay, with bounded validated redirects. No cookies, credentials, retries, crawling or automatic browser launch. Keep the shared HTML reader inert and offline. Import uses embedded data only.
- [Online details](docs/REPLAY.md#optional-online-details) require a separate explicit lookup. Send only missing AppIDs to the selected service, and a user-supplied key only to the SteamGridDB API. Steam Store is experimental and key-free. Restrict image requests to validated returned library capsules or grids on each provider’s approved CDN. Never infer asset paths. No redirects, silent enrichment, service switching or automatic retries. Preserve edits and offline folder and image choices. Use synthetic data and fake HTTP only.
- One local game ID can have a Steam AppID. Keep play statistics on the source year. Titles, cover URLs and the order in which downloads finish never identify or reorder games.
- Import the annual summary. Top games, monthly rows, achievements and store records can overlap it. Only a verified headline for the selected year can certify a saved-page count. Manual comparisons alone require review.
- Keep source observations, collection choices and board placements independent. Read [standalone v1–v3 files](docs/WORKFLOW.md#sqlite-v1) without modification. Confirm a new collection once. Use [managed projects](docs/WORKFLOW.md#managed-projects) for ordered transactional autosave. Hold the lock through close and show Saved only after commit.
- [Boards](docs/WORKFLOW.md#gt-05-tier-boards) pin included games in manual order, titles and covers at creation. Key placements by local game ID within that board. Preserve separate histories and the first-board transactional project upgrade. Never refresh pins during a collection edit.
- Copy and adapt suitable code from the read-only AnimeTierlist reference following the reuse and license notes. Keep this checkout independently buildable. No LiveChart dependencies or anime project migrations.
