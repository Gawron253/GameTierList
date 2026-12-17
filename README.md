# GameTierList

Turn your Steam Replay into tier boards on Windows. The app uses AnimeTierlist's project picker, collections and ranking controls. Your changes save automatically and you can continue offline.

**Preview 7 for Windows x64** saves only the games you check and starts a board in your chosen collection order. Extract the whole app ZIP to a new writable folder. Create a project or import a copy of a v4 `.gamerankx` project. Leave older formats and AnimeTierlist projects in their original apps.

If you downloaded the repository source, follow the [Windows build instructions](docs/WORKFLOW.md#local-setup) and [create a portable app ZIP](docs/WORKFLOW.md#verify-a-committed-preview).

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

Regular games start checked. Demos and playtests start unchecked. Toggle **Skip demos & playtests** to hide both types and uncheck them together. Turning it off restores their previous checks. Decide each unclassified row separately.

**Create collection** saves only checked games, including checked rows hidden by search or the type filter. Unchecked games stay out of the project and lookup requests. You can add them later through **Update from Replay**. The count warning still checks the full year. If you typed a number that conflicts with the headline, check or clear it and import again.

![Replay review with one game unchecked](docs/images/preview7-review-1240.png)

[See how to resolve undecided games](docs/images/preview7-review-decisions-904.png)

### Find names and covers

**Find names & covers** opens a separate lookup. Only **Start lookup** sends missing AppIDs, including hidden and excluded rows, to the chosen provider. Steam Store is experimental and needs no Steam installation or key. Wikidata supplies names only. SteamGridDB requires your own key. You can also edit names and choose local cover images. See [privacy and limits](docs/REPLAY.md#optional-online-details).

![Game collection with inspector](docs/images/preview7-collection-1240.png)

In the inspector, **Choose cover** previews local images before **Use cover** saves your selection. For a missing portrait, choose Steam Store or SteamGridDB, then **Start lookup**. SteamGridDB can return three options. To try online alternatives when a cover already exists, confirm **Keep backup and clear**. **Restore original** works offline. A board keeps its pinned image until you review **Update**.

[Portrait choices](docs/images/preview4-cover-choices-904.png)

### Combine years

Choose **New collection → Combine years**, select at least two Replay collections and review the match counts. Steam AppID determines matches. The copy uses the first available name and cover in source order. Inclusion carries over if any source includes the game. Progress starts unset. Changes to a source do not update this copy.

Use **Year totals** to compare the sources and select a game to see each year's sessions, playtime share and devices. An em dash means unknown. Overlapping sources stay separate. Playtime percentages are never added across years.

[Select years](docs/images/preview4-choose-years-904.png) · [Inspect annual statistics](docs/images/preview4-year-stats-1240.png)

### Find and arrange games

Use **Sort** in either view for title, AppID, status or inclusion. Replay collections also offer type, sessions and playtime. Choose the same key again to reverse the order, then once more to clear it. List headers still work. **#** always shows manual position. Missing play values stay last.

Open **Filters** to combine title, AppID, inclusion, type, sessions, playtime and device filters with search. Try `2..10` for an inclusive range, `>=5` for a minimum or `?` for a missing name or statistic. Playtime uses percentages. **Include shown** and **Exclude shown** apply to every match, including games offscreen. **Games only** excludes demos, playtests and unclassified entries across the whole collection. Undo restores those choices.

Clear filters and sorting before dragging to change manual order. Unchecking a game **after** creation keeps it in the collection but leaves it off new boards. Collection cover exports still use manual order.

[Sorted list](docs/images/preview7-sorting-1240.png) · [Combined filters](docs/images/preview7-filtering-904.png) · [See which games will go on the board](docs/images/preview7-board-source-904.png)

### Rank your games

**Create board** puts the visible, included games into Unranked in the order shown. For example, filter to Completed and choose **Playtime** twice to rank your most-played finished games first. To keep the other included games too, check the option to append them in manual order.

On an existing board, choose **Use collection order** in Unranked and confirm. Matching games come first. The rest keep their relative order. No game is added or removed, and ranked cards stay in place. Undo reverses this change. Each board remembers its order after you clear the filters or restart the app.

Drag a game into a tier or select it and press a tier number. **0** returns it to Unranked. **F1** shows the shortcuts.

Each board keeps its own titles, covers and placements. Use **Update from Replay** on the collection to review a newer copy of the same year. Use **Update** on a board to bring in collection changes, including missing covers. A change to one board leaves the others alone.

![Tier board with Use collection order in Unranked](docs/images/preview7-board-1240.png)

### Save and reopen a collection

Changes save inside the project. Wait for **Saved**, then choose **Close project**. Select the same project in this copy of GameTierList and choose **Open** to resume offline.

## Export and back up

- **Export PNG** saves a picture of your board. Include Unranked if you want it in the picture. Every game in the picture needs a usable cover. If export is blocked, add the missing art in the collection, then choose **Update** on the board and fill missing covers.
- **Export covers** saves the included games' images in collection order with a manifest recording source credit and the SteamGridDB grid ID when available. Filters do not change the export. All included covers must be available.
- **Export project** creates a portable `.gamerankx` backup. Use **Import project** on the start screen to open a separate copy. Keep backups private. They can contain play records, excluded games and artwork.

The app stores projects under `GameTierListDataV4/game-projects` beside the executable by default. Keep the entire data folder or export a project before switching builds.

## Development

Start from `main` and build [game/GameTierList.slnx](game/GameTierList.slnx) using the [development workflow](docs/WORKFLOW.md#conversion-checks). The solution at the repository root belongs to [the archived GT-05 app](docs/history/README.md). See the [active roadmap](docs/ROADMAP.md), [integration map](docs/REUSE.md) and [portable guide](game/README.md). Guide images use synthetic games and artwork. The automated checks use simulated services. Live coverage is still unverified.
