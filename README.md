# GameTierList

Turn a Steam Replay into a collection of games, rank them on a tier board and export a PNG. The target is a portable Windows x64 app that keeps projects and artwork on your PC.

**Project status** — GT-02 previews a saved Steam Replay on Windows. The desktop app shows AppIDs, sessions and playtime share. Project saving and tier boards are still planned. See the [verification commands](docs/WORKFLOW.md#build-and-test) and [roadmap](docs/ROADMAP.md).

## Try the preview

1. Follow the [SDK setup and build](docs/WORKFLOW.md), then run `dotnet run --project src/GameTierList.Desktop --no-build`.
2. Paste a Steam Replay or `s.team` year link and select **Open in browser**. Leave it blank for your own Replay. Check that the full year is visible, then use **Ctrl+S** and save **HTML only**. Keep the saved page private.
3. Check the year and select **Choose HTML file**. The app checks Games Played beside the selected year's English Replay heading. If it cannot identify a unique count, enter the number from the original page and reopen the file. A manual comparison alone stays marked unverified.
4. Review the counts and warnings. Turn demos and playtests on independently. The first column shows the original position, so hiding rows leaves gaps. A dash means the statistic is unavailable.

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

GameTierList runs without an AnimeTierlist installation. The app opens links in the default browser and reads only the selected HTML file. Steam library imports and optional data providers come later.
