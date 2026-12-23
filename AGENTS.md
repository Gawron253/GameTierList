# GameTierList

Portable Windows x64 tier boards for games imported from Steam Replay.
The active stack is C# on .NET 10 with WPF and local SQLite storage.

## Start here

The repository is public. Write [README.md](README.md) for new users and put details in [the user guide](docs/GUIDE.md). Use [the roadmap](docs/ROADMAP.md) for order and status, [the workflow](docs/WORKFLOW.md) for setup and verification, [Replay](docs/REPLAY.md) for the parser and preview and [the reuse review](docs/REUSE.md) before porting code. Update the relevant milestone with evidence when behavior changes.

## Active application

Start from `main` and work in [game/](game/). See [branch workflow](docs/WORKFLOW.md#branch-workflow) and [conversion checks](docs/WORKFLOW.md#conversion-checks). Use the [session-local SDK setup](docs/WORKFLOW.md#local-setup) at the repository root. Start the commands below there. The root solution and its [GT-05 instructions](docs/history/WORKFLOW.md#build-and-test) are historical. Keep their builds separate.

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

Run the relevant [focused checks](docs/WORKFLOW.md#focused-checks) before the full suite. Use the [offscreen WPF checks](docs/WORKFLOW.md#offscreen-preview) with synthetic data. Keep real Replay pages, share links, user identifiers, artwork, local projects and keys out of Git and test output.

## Boundaries

- Under `game/src/GameTierList.*`, Core owns Replay classification, identity and ranking. Application owns project commands, history and recovery. Infrastructure handles external formats, assets and SQLite. Desktop owns WPF. Follow the [integration map](docs/REUSE.md#integration-map).
- Follow the [shared-link decision](docs/REPLAY.md#import-from-a-shared-link). Only a click on **Import games** may request one public Replay, with bounded validated redirects. No cookies, credentials, retries, crawling or automatic browser launch. Keep the shared HTML reader inert and offline. Import uses embedded data only.
- [Online details](docs/REPLAY.md#optional-online-details) require a separate explicit lookup. Send only missing AppIDs to the selected service, and a user-supplied key only to the SteamGridDB API. Steam Store is experimental and key-free. It may repeat a batch once with the two-letter Windows region, only for AppIDs Steam marks as country-restricted. Restrict image requests to validated returned library capsules or grids on each provider’s approved CDN. Never infer asset paths. No redirects, silent enrichment, service switching or automatic retries. Preserve edits and offline folder and image choices. Use synthetic data and fake HTTP only.
- Scope Steam AppIDs to their collection and annual snapshots. Keep play statistics on the source year. Titles, cover URLs and the order in which downloads finish never identify or reorder games.
- Import the annual summary. Top games, monthly rows, achievements and store records can overlap it. Only a verified headline for the selected year can certify a saved-page count. Manual comparisons alone require review.
- Keep observations, collection choices and board placements independent. Use [isolated storage](docs/WORKFLOW.md#storage-and-compatibility). Confirm a new collection once. Use ordered transactional autosave, hold the lock through close and show Saved only after commit. Keep project-wide history. No migration or writes to previous data.
- Save only checked Replay games after full-year validation. A saved game's board inclusion is a separate choice. Boards pin visible included games in view order with their titles and covers. Optionally append hidden included games in manual order. Apply new ordering to existing boards only on confirmation. Preserve numbered copies and tier placements. Review [collection and board updates](docs/REPLAY.md#reviewed-updates) separately.
- Extend the converted AnimeTierlist application. Treat both original checkouts as read-only sources and preserve the license notices. Keep this checkout independently buildable. No LiveChart dependencies or anime project migrations.
