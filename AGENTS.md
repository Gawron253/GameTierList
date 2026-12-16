# GameTierList

Portable Windows x64 tier boards for games imported from Steam Replay.
Target stack is C# on .NET 10 with WPF and local SQLite storage.

## Start here

Use [the roadmap](docs/ROADMAP.md) for order and status, [the workflow](docs/WORKFLOW.md) for setup and verification, [Replay](docs/REPLAY.md) for GT-01 and [the reuse review](docs/REUSE.md) before porting code. Update the relevant milestone with evidence when behavior changes.

## Checks

At bootstrap the only SDK check is `dotnet --version` from the repository root, with the SDK path from the workflow. No solution exists yet. GT-01 should replace this paragraph with the verified focused and full checks. Use synthetic fixtures in the default suite. Keep real Replay pages, user identifiers, artwork, local projects and keys out of Git and test output.

## Boundaries

- Planned under `src/GameTierList.*` — Core owns identity and ranking rules. Application coordinates operations. Infrastructure handles external formats, assets and SQLite. Desktop owns WPF. Introduce each when needed.
- One local game ID can have a Steam AppID. Keep play statistics on the source year. Titles, cover URLs and the order in which downloads finish never identify or reorder games.
- Import the annual summary. Top games, monthly rows, achievements and store records can overlap it. Never silently accept a partial year.
- Keep source observations, collection choices and board placements independent. Preview refreshes. Record a save only after a successful commit.
- Use AnimeTierlist as a read-only reference. Keep this checkout independently buildable. No LiveChart dependencies or anime project migrations.
