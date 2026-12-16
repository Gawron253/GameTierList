# GameTierList

Turn a Steam Replay into a collection of games, rank them on a tier board and export a PNG. The target is a portable Windows x64 app that keeps projects and artwork on your PC.

**Project status** — GT-01 parses decoded annual Replay JSON offline. All 50 synthetic tests passed. Saved pages, links and the desktop preview are still planned. See the [verification commands](docs/WORKFLOW.md#build-and-test) and [roadmap](docs/ROADMAP.md).

## The first complete workflow

1. Import a year from Steam Replay. Review the game count, demos, playtests and missing details before saving anything.
2. Choose games in a searchable cover grid. Fix a title or a missing cover, then put the collection in the order you want.
3. Create a board. Drag games out of Unranked or use the keyboard. Rename, recolor and reorder tiers. Undo a move or reopen the saved project offline.
4. Save the finished board as a PNG. Later, make independent boards for gameplay, story or visuals from the same collection.

## Where to start

| If you want to… | Read |
| --- | --- |
| See what ships first and what comes next | [Milestones and priorities](docs/ROADMAP.md) |
| Understand the parser or plan the page preview | [Replay data contract](docs/REPLAY.md) |
| Set up the SDK, work on a change and verify it | [Development workflow](docs/WORKFLOW.md) |
| Decide which parts of AnimeTierlist to port | [Source review and reuse plan](docs/REUSE.md) |

GameTierList has its own repository and file format. It will run without an AnimeTierlist installation. An import from a saved page is the fallback if direct Replay access is unavailable. Steam library imports and optional data providers come later.
