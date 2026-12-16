# GameTierList

Portable Windows x64 tier boards for games imported from Steam Replay.
Target stack is C# on .NET 10 with WPF and local SQLite storage.

## Start here

Use [the roadmap](docs/ROADMAP.md) for order and status, [the workflow](docs/WORKFLOW.md) for setup and verification, [Replay](docs/REPLAY.md) for GT-01 and [the reuse review](docs/REUSE.md) before porting code. Update the relevant milestone with evidence when behavior changes.

## Checks

Use the [session-local SDK setup](docs/WORKFLOW.md#local-setup) at the repository root. Start a fresh checkout with `dotnet restore GameTierList.slnx --locked-mode`. Run the relevant focused tests, then the full checks.

```powershell
dotnet test --project tests/GameTierList.Infrastructure.Tests --no-restore --filter-class GameTierList.Infrastructure.Tests.ReplayParserTests
dotnet test --project tests/GameTierList.Infrastructure.Tests --no-restore --filter-class GameTierList.Infrastructure.Tests.ReplayParserFailureTests

dotnet restore GameTierList.slnx --locked-mode
dotnet build GameTierList.slnx --no-restore
dotnet test --solution GameTierList.slnx --no-build
git diff --check
git diff --cached --check
```

GT-01 passed 9 preview cases and 41 rejection cases, 50 total with no skips. Use synthetic fixtures in the default suite. Keep real Replay pages, user identifiers, artwork, local projects and keys out of Git and test output.

## Boundaries

- Under `src/GameTierList.*`, Core owns Replay classification, identity and ranking rules. Infrastructure handles external formats, assets and SQLite. Introduce Application for coordination and Desktop for WPF when needed.
- One local game ID can have a Steam AppID. Keep play statistics on the source year. Titles, cover URLs and the order in which downloads finish never identify or reorder games.
- Import the annual summary. Top games, monthly rows, achievements and store records can overlap it. Never silently accept a partial year.
- Keep source observations, collection choices and board placements independent. Preview refreshes. Record a save only after a successful commit.
- Use AnimeTierlist as a read-only reference. Keep this checkout independently buildable. No LiveChart dependencies or anime project migrations.
