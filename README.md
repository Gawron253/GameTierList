# GameTierList

Turn your Steam Replay into tier boards on Windows. The app uses AnimeTierlist's project picker, collections and ranking controls. Your changes save automatically and you can continue offline.

**Preview 0.1.0-preview.6.1 for Windows x64.** Extract the whole ZIP to a new writable folder and start a fresh project. Keep older GameTierList and AnimeTierlist projects in their original apps. This version cannot import them.

## Try it

Run **GameTierList.exe**. Enter a project name such as **My games** and choose **Create**. You can keep multiple years and boards in one project. You won't need to choose a file for each collection.

![Project picker](docs/images/conversion-projects.png)

### Start without Steam

Choose **Manual collection**, give it a name and add games by title. An optional Steam AppID lets you request details later. Confirm the ID yourself. Adding a game sends nothing to Steam. Repeated titles stay separate and duplicate AppIDs are blocked in the same collection.

Select a game and open the inspector with **F4**. Set Backlog, Playing, Completed or Dropped, or leave status unset. Replaying and 100% are independent. Use **Filters** to find those games. Progress is specific to the collection.

[Manual collection and progress](docs/images/preview4-manual-games-1240.png)

### Review a Replay

Search by title or AppID, or select a type. **Undecided** (Alt+D) clears those filters and shows every game waiting for a choice. After the last decision the full list returns. Only your choices affect inclusion. Count review remains separate.

### Import a library and inspect game details

**New collection → Import library** reads one UTF-8 JSON file offline. Use **File examples** to copy a sample. Steam accepts a saved GetOwnedGames response. GOG and Epic use GameTierList's own interchange format. The app does not connect to your accounts or read launcher caches. A file can only show the games listed in it. Maximum 20,000 games and 16 MiB.

Search by name or ID. Clear a checkbox to leave a game out. Hidden checked games still count. **Create collection** imports the selected games in file order with no play history. GOG and Epic games default to **Keep separate**. For an identical title already in your project, choose a Steam AppID only after checking the edition. This enables Steam lookups. The original collection stays unchanged.

In the inspector choose **Game details & links**. **Look up Steam details** sends one AppID to Steam for a missing overview. Choose **Apply** to keep it offline. Steam release and year played are different. Retry incomplete Steam details to fill gaps. Add genres, engine, HDR and ultrawide yourself. Combined collections copy the newest notes and prefer a dated Steam release when available. The three website buttons open in your browser and send the AppID to that site. Steam screenshots stay on the store page.

[Game details](docs/images/preview5-game-info-904.png) · [Steam library](docs/images/preview5-steam-library-904.png) · [GOG editions](docs/images/preview5-GOG-matches-1240.png) · [Epic editions](docs/images/preview5-Epic-matches-904.png)

### Import your games

Paste a public Steam Replay link and choose **Import games**. The link supplies the year. Leave **Games Played** blank unless you want to compare a number from the original page. To use a saved page offline, set **File year** and choose **Saved HTML**.

Regular games start checked. Demos and playtests start unchecked. Decide whether to include each unclassified game. Review any warning about totals. If the number you typed conflicts with the headline, check it or clear it and import again. Choose **Create collection**. You can fill in missing names and covers next.

![Annual review](docs/images/preview6-review-1240.png)

[See how to resolve undecided games](docs/images/preview6-review-decisions-904.png)

### Find names and covers

**Find names & covers** opens a separate lookup. Only **Start lookup** sends missing AppIDs, including hidden and excluded rows, to the chosen provider. Steam Store is experimental and needs no Steam installation or key. Wikidata supplies names only. SteamGridDB requires your own key. You can also edit names and choose local cover images. See [privacy and limits](docs/REPLAY.md#optional-online-details).

![Game collection with inspector](docs/images/conversion-collection.png)

In the inspector, **Choose cover** previews local images before **Use cover** saves your selection. For a missing portrait, choose Steam Store or SteamGridDB, then **Start lookup**. SteamGridDB can return three options. To try online alternatives when a cover already exists, confirm **Keep backup and clear**. **Restore original** works offline. A board keeps its pinned image until you review **Update**.

[Portrait choices](docs/images/preview4-cover-choices-904.png)

### Combine years

Choose **New collection → Combine years**, select at least two Replay collections and review the match counts. Steam AppID determines matches. The copy uses the first available name and cover in source order. Inclusion carries over if any source includes the game. Progress starts unset. Changes to a source do not update this copy.

Use **Year totals** to compare the sources and select a game to see each year's sessions, playtime share and devices. An em dash means unknown. Overlapping sources stay separate. Playtime percentages are never added across years.

[Select years](docs/images/preview4-choose-years-904.png) · [Inspect annual statistics](docs/images/preview4-year-stats-1240.png)

### Find and arrange games

Switch between posters and the list. Click **Title**, **AppID**, **Included**, **Type**, **Sessions** or **Playtime** to sort. Click again to reverse, then once more to return to manual order. **#** always shows manual position. Missing play values stay last.

Open **Filters** to combine title, AppID, inclusion, type, sessions, playtime and device filters with search. Try `2..10` for an inclusive range, `>=5` for a minimum or `?` for a missing name or statistic. Playtime uses percentages. **Include shown** and **Exclude shown** apply to every match, including games offscreen. **Games only** excludes demos, playtests and unclassified entries across the whole collection. Undo restores those choices.

Use **Clear filters** and **Clear sort** before dragging to change order. View changes are temporary. Board creation and exports always use the manual sequence.

[Sorted list](docs/images/preview2-sorting-1240.png) · [Combined filters](docs/images/preview2-filtering-1240.png) · [Narrow window](docs/images/preview2-filtering-904.png)

### Rank your games

Choose **Create board** to rank the included games. Drag a game into a tier or select it and press a tier number. **0** returns it to Unranked. **F1** shows the shortcuts. Make additional boards to try other rankings.

Each board keeps its own titles, covers and placements. Use **Update from Replay** on the collection to review a newer copy of the same year. Use **Update** on a board to bring in collection changes, including missing covers. A change to one board leaves the others alone.

![Tier board](docs/images/conversion-board.png)

### Save and reopen a collection

Changes save inside the project. Wait for **Saved**, then choose **Close project**. Select the same project in this copy of GameTierList and choose **Open** to resume offline.

## Export and back up

- **Export PNG** saves a picture of your board. Include Unranked if you want it in the picture. Every game in the picture needs a usable cover. If export is blocked, add the missing art in the collection, then choose **Update** on the board and fill missing covers.
- **Export covers** saves the included games' images in collection order with a manifest recording source credit and the SteamGridDB grid ID when available. Filters do not change the export. All included covers must be available.
- **Export project** creates a portable `.gamerankx` backup. Use **Import project** on the start screen to open a separate copy. Keep backups private. They can contain play records, excluded games and artwork.

The app stores projects under `GameTierListDataV4/game-projects` beside the executable by default. Keep the entire data folder or export a project before switching builds.

## Development

Build [game/GameTierList.slnx](game/GameTierList.slnx) using the [development workflow](docs/WORKFLOW.md#conversion-checks). The solution at the repository root belongs to [the archived GT-05 app](docs/history/README.md). See the [active roadmap](docs/ROADMAP.md), [integration map](docs/REUSE.md) and [portable guide](game/README.md). Guide images use synthetic games and artwork. The automated checks use simulated services. Live coverage is still unverified.
