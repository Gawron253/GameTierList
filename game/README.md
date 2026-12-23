# GameTierList for Windows

Extract the entire ZIP into a new writable folder and run **GameTierList.exe**. The Windows x64 runtime is included. To keep projects from an earlier build, close it and copy its `GameTierListDataV4` folder here. The source and latest version are at https://github.com/Gawron253/GameTierList.

1. Name a project and choose **Create**. Choose **Manual collection** to add titles without Steam, or confirm a Steam AppID. For a yearly collection use Replay. Paste a public Steam Replay link, then click **Import games**. The link supplies the year. For a saved page, set **File year** and choose **Saved HTML** to work offline.
2. Leave **Games Played** blank unless you want to compare a number from the original page. **Skip demos & playtests** hides and unchecks both types. Turning it off restores those checks. Resolve undecided games and review count warnings. Name the collection and choose **Create collection**. Only checked games are saved, including checked rows hidden by search or type.
3. Select a game to set progress, Replaying or 100% in the inspector. Use **Filters** to find them. Choose **Find names & covers** and **Start lookup** if you want online details. Steam Store is experimental and needs no key or Steam installation. Wikidata supplies names. SteamGridDB takes your own API key. Missing details are normal. Use the inspector for your own titles and images.
4. Choose **Sort** in grid or list view. Choose the same key again to reverse, then once more to clear. Combine **Filters** with search. Try sessions `2..10` or `?` for missing statistics. Clear sorting and filters to drag manually. Unchecking a saved game leaves it in the collection and excludes it from new boards.
5. **Create board** starts Unranked with visible, included games in the order shown. You can append the other included games after the matches. On an existing board, **Use collection order** moves matching cards to the front of Unranked without changing tiers or membership. Drag games or press a tier number to rank them. **0** returns a game to Unranked. **F1** shows shortcuts.
6. Wait for **Saved** before closing. Reopen this copy of the app to continue offline. Use **Update from Replay** for a newer copy of the same year. Update each board separately.

Use **Undecided** (Alt+D) in Replay review to find all remaining decisions across filters. Acknowledging a count warning remains separate.

## Libraries and game details

**New collection → Import library** reads one UTF-8 JSON file offline. Use **File examples** to copy a sample. Steam accepts a saved GetOwnedGames response. GOG and Epic use GameTierList's own interchange format. The app does not connect to your accounts or read launcher caches. A file can only show the games listed in it. Maximum 20,000 games and 16 MiB.

Search by name or ID. Clear a checkbox to leave a game out. Hidden checked games still count. **Create collection** imports the selected games in file order with no play history. GOG and Epic games default to **Keep separate**. For an identical title already in your project, choose a Steam AppID only after checking the edition. This enables Steam lookups. The original collection stays unchanged.

In the inspector choose **Game details & links**. **Look up Steam details** sends one AppID to Steam for a missing overview. Choose **Apply** to keep it offline. Steam release and year played are different. Retry incomplete Steam details to fill gaps. Add genres, engine, HDR and ultrawide yourself. Combined collections copy the newest notes and prefer a dated Steam release when available. The three website buttons open in your browser and send the AppID to that site. Steam screenshots stay on the store page.

## Covers and years

In the inspector choose **Choose cover**. Add local images or start an explicit lookup for a missing Steam portrait. SteamGridDB can offer up to three options. **Use cover** confirms the selected portrait. To request online art for an already covered game, confirm **Keep backup and clear** first. **Restore original** is available offline. Boards keep their pins.

**New collection → Combine years** groups matching AppIDs from selected annual collections. The new copy keeps per-source facts and separate choices. **Year totals** and the inspector distinguish repeated years and missing statistics. Progress starts unset.

## Export and back up

- **Export PNG** saves a picture of your board. Tick **Show a title tile** if some games have no cover, or add the art in the collection and use **Update** on the board. You can omit Unranked from the picture.
- **Export covers** saves all included games' covers in order with a manifest recording source credit and the SteamGridDB grid ID when available. Filtering the list leaves this scope unchanged. Games without a cover can be left out after you confirm.
- **Export project** writes a portable `.gamerankx` backup with play records and artwork. **Import project** on the start screen creates a new project from it. Keep archives private. GT-05 and AnimeTierlist files are incompatible.

**Privacy**  Import games requests only the Replay and permitted Steam redirects. Lookup sends missing game IDs for the whole collection, including hidden and excluded games, to the selected service. Steam also receives your Windows region if a game is limited to certain countries. Image requests use its approved CDN. Only SteamGridDB's API receives its key. Local projects retain game details, annual facts and chosen images. Keep them private and only share artwork you have permission to use.

**Storage**  Projects and settings are in `GameTierListDataV4` beside the executable. If the folder is read-only, pick a writable parent for this session. Keep the entire data folder or export a project before changing builds. No compatibility with previous project formats is assumed.

Based on AnimeTierlist by Gawron253. See LICENSE, THIRD_PARTY_NOTICES.md and the packaged licenses folder.
