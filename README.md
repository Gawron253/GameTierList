# GameTierList

Turn a Steam Replay into a collection of games, rank them on a tier board and export a PNG. The target is a portable Windows x64 app that keeps projects and artwork on your PC.

**Project status** — GT-02 previews public Steam Replay links and saved HTML on Windows. The desktop app shows AppIDs, sessions and playtime share. Project saving and tier boards are still planned. See the [verification commands](docs/WORKFLOW.md#build-and-test) and [roadmap](docs/ROADMAP.md).

## Try the preview

1. Follow the [SDK setup and build](docs/WORKFLOW.md), then run `dotnet run --project src/GameTierList.Desktop --no-build`.
2. Paste a public Steam Replay or `s.team` year link. Check the year and click **Import** once. Pasting sends nothing. Each import requests one Replay without signing in. Use **Cancel** to stop.
3. For a private Replay or if the request fails, select **Open in browser**. Leave the link blank for your own Replay. When the full year is visible, press **Ctrl+S** and save **HTML only**. Check the year and select **Choose HTML file**. You can also start with an existing saved page.
4. Review the counts and warnings. If the English Games Played headline cannot be verified, enter the displayed number and preview again. A manual comparison alone stays marked unverified. Turn demos and playtests on independently. The first column shows the original position, so hiding rows leaves gaps. A dash means the statistic is unavailable.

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

GameTierList runs without an AnimeTierlist installation. It does not save Replay links or pages. Keep browser history and saved HTML private. The [shared-link decision](docs/REPLAY.md#import-from-a-shared-link) covers the access limits and the uncertainty around Valve's automation terms. Steam library imports and optional data providers come later.
