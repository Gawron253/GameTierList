> **Archived GT-05 reference** at `e1f5a40`. For the converted application use the [current guide](../../README.md) and [active roadmap](../ROADMAP.md).

# GameTierList

Rank the games you played this year on your own tier boards. Import your [Steam Replay](https://store.steampowered.com/replay/) to see how many games you played, how many sessions you had and where your playtime went.

## Start a project

Give your project a name and choose **Create project**, or select a project and choose **Open project**. One project can hold multiple collections and several boards per collection.

![Open or create a local project](../images/projects.png)

GameTierList keeps projects under `data/projects` beside the app. **Choose data folder** switches the root for this run. Use it if the app folder is read-only. To try boards with an existing project, close the other app first, copy its **data** folder and choose the copy. **Saving the first board upgrades that project. Earlier builds can’t reopen it, even after deleting all boards.**

## Import your games

Choose **New collection** in a project.

1. Select **Open Steam Replay** in GameTierList. In your browser, open the year you want and choose **Share** to copy a public Replay link.
2. Paste the link into GameTierList. The app reads the year from the link and checks it against the page when you import.
3. Select **Import games**. The list shows your play sessions and each game’s share of your total playtime. Importing only opens a preview.

**Prefer to keep your Replay private?** Open it in your browser, press **Ctrl+S** and save the page as **HTML only**. In GameTierList, expand **Use a saved file**, check **File year** and select **Choose saved file**. You can leave the link blank.

## Save and reopen a collection

1. Checked games are included. Click a checkbox or press **Space** on a selected row. Regular games start checked. Show **Demos** or **Playtests** to add them. An amber dash needs a decision. Check it to include the entry or select **Skip**. **Show issue** reveals a hidden problem.
2. Replace any placeholder such as `Steam App 902` with a name you recognize. Include at least one entry. If the total differs from Steam or cannot be verified, check the list and tick the review box before saving.
3. Check the suggested name or type a unique one. Select **Create collection** to add it. **Cancel** leaves the project unchanged. A new import of the same year gets its own name.
4. Edit directly. **Saving…** means changes are pending. **Saved** means all queued changes are committed. If an edit is invalid, correct it or undo it. On **Save failed**, check free space and permissions, then **Retry save** or **Discard unsaved changes** to return to the last committed revision.
5. Open **Project** (**Ctrl+B**) to switch, rename, move or delete collections. Deletion requires confirmation. Choose **Close project** to return to the picker. Open it again offline without Steam, a link or the original HTML.

![Review the games and confirm the new collection](../images/import.png)

If the editor flags an incomplete character, retype it in the indicated row. Multilingual titles and emoji are supported.

**Older files** · Choose **Import collection** for a standalone `.gamerank` v1–v3 file. Review it and select **Create collection** to import without changing the source. Two copies can share game IDs safely because each collection has its own identity. If a database tool has it open, close that tool first. Files in SQLite WAL mode or with companion files are unsupported. Keep any companions with the original because they may contain pending changes.

### Find names and covers

In review or an open collection, choose **Find names & covers…**. GameTierList keeps names from the Replay, details already in the collection and your own edits. Importing and reopening never start a lookup.

![Choose a source and see how many Steam AppIDs will be sent](../images/lookup.png)

- **Steam** is selected by default. Choose **Start lookup** for Steam Store names and library portraits. No sign-in, API key or Steam installation is needed. This experimental option uses an undocumented endpoint. Some games may be missing, and live access is unverified.
- **SteamGridDB** is optional for gaps. To try it instead of an existing cover, remove that cover first. Choose **Open preferences**, sign in to [SteamGridDB](https://www.steamgriddb.com/profile/preferences) and generate your own API key under **API**. Paste it into the masked box. The app keeps the key until you close the project or window and sends it only to the SteamGridDB API.
- **Wikidata** finds names without a key. Community labels can differ from Steam’s names. Some games have no match.

Select **Start lookup** to send the displayed number of Steam AppIDs to that service. This includes hidden and skipped rows with missing details. GameTierList never sends the service your Replay link, account ID, play statistics or library files. Cover requests go to the selected service’s image server. Each lookup uses one provider.

**Cancel lookup** discards that attempt. If a service stops early, you can keep partial results and choose **Try again** for remaining gaps. **Undo** reverses one lookup. You can always edit a title, including a placeholder like `Steam App 902`.

**Offline options** · Choose **Use a local Steam folder offline…** for a folder containing `steamapps` or `appcache`. Click **+** or a cover to pick your own PNG or JPEG up to 8 MiB. Select the row and choose **Remove cover** to clear it. Hover for a larger preview and the SteamGridDB grid number when available.

**Saving** · A draft keeps results when you create the collection. Existing collections autosave results. Each collection holds up to 800 center-cropped 200 × 300 covers. Keep downloaded art private. Confirm rights before sharing or exporting. See [Steam’s API terms](https://steamcommunity.com/dev/apiterms), [SteamGridDB’s terms](https://www.steamgriddb.com/terms) and [access limits](REUSE.md#steam-store-browse). Missing details never block saving.

**Compatibility** · No API key is needed to import, save or reopen. Projects have their own format. Builds before GT-04A cannot open them. Keep your original standalone files.

### Switch views

Select **Posters** for covers or **Table** for rows. Choose Compact, Standard or Large cards. Use **Columns** in the poster view to sort or filter. Both views share the same selection, edits and manual order.

![Game covers and the details panel with synthetic examples](../images/posters.png)

Use arrow keys, Home and End to navigate cards, Space to include or skip and Enter to edit the title. **Details** shows the selected game's cover, Steam AppID, source position and available statistics. A dash means Steam didn’t supply the value. In a narrow table, close Details to see the last two columns again.

The **Theme** button in the project picker or sidebar cycles through Dark, Light and System for this run. Windows High Contrast takes precedence.

### Find and arrange games

![The collection sidebar with names, order and project controls](../images/curation.png)

- **Find** by current title or Steam AppID with **Ctrl+F**. Use **×** or **Esc** in the search box to clear the text. The **Show** checkboxes and column filters narrow the list together. For sessions and playtime share, try `>=10`, `<2.5%` or `?` for missing values. These controls also work after reopening a collection.
- **Include** and **Skip** apply to the displayed number of matching, editable classified entries, including rows beyond the screen. Hidden rows and unclassified entries keep their choices.
- **Games only** changes what you save across the entire list, including hidden rows. It skips non-games and keeps your regular game choices. Untick it before saving to restore previous non-game choices. Pending entries still need a decision. To include one, turn off **Games only** first.
- **Sort** by clicking a column name. Click again to reverse, then again to return to manual order. **Manual order** keeps the filters. **Reset view** also clears every filter and shows all types.
- **Move up** or **Move down** swaps the selected row with its nearest visible neighbor in manual order. You can also use **Ctrl+↑** or **Ctrl+↓**. Hidden rows stay in place. The **#** column shows manual positions, numbered consecutively for included games when reopened. Hover over the number for the original Replay position.
- **Undo** and **Redo** (**Ctrl+Z** and **Ctrl+Y**) cover selections, title edits, moves and group actions. Each bulk action takes one step. Search, filters and sorting stay separate from saved order and edit history. Each collection keeps its edit history while you switch between collections. Closing the project clears history.

## Rank your games

Open a collection and choose **+ New board**. Name it, then choose **Create board**. All included games start in **Unranked** in manual order, even when search, filters or a column sort are active. Each board keeps its own titles, covers and ranking. To rank an updated collection or use different criteria, create another board.

![A tier board with synthetic covers, title fallbacks and an Unranked tray](../images/board.png)

- **Place a game** by dragging it into a tier. The insertion line shows where it will land. You can also select a game and click the colored tier label. Scroll over the bottom tray to browse the remaining games.
- **Use the keyboard** to focus a game with Tab. Press **1–9** for a tier by position, **Ctrl+↑/↓** to change tiers or **Ctrl+←/→** to move within a tier. Press **0** or click **Unranked** to return the game to its original place in the tray.
- **Customize tiers** with **+ Add tier** or the **•••** button on a row. Pick a color or type a value like `#294CB9`. Moving a tier also applies its name and color. Removing one returns its games to Unranked.
- **Undo and redo** moves and tier edits with **Ctrl+Z** and **Ctrl+Y**. Each board has its own history until project close or discard. Changes autosave. Wait for **Saved** before copying the project folder.
- **Manage boards** from **Project** (**Ctrl+B**). Select a board to rename, move or delete it. Sidebar changes are outside undo history. Confirmed deletion is permanent and leaves the source collection intact. Remove its boards before deleting a collection.

PNG export is planned for GT-06.

### If the count looks wrong

Compare the game count with **Games Played** on the same year’s Replay. Demos and playtests are listed separately. If GameTierList can’t read the total, cancel the draft, choose **New collection**, expand **Compare the game count** and enter it yourself. A manual match stays marked as unverified.

### What gets saved?

Pasting a link sends nothing. **Import games** requests that Replay from Steam without signing you in. Saved files are read offline. Only **Create collection** adds a draft. Projects are stored in the folder you choose on your PC. There is no app-operated cloud storage or telemetry. The local project database contains your annual game history, including skipped rows, available statistics, count review, choices, imported names, title edits and cover thumbnails. It also keeps board names, pinned titles and thumbnails, tiers and game placements. Treat it as private. GameTierList leaves out the Replay link, profile, HTML, API key, original image files and source paths. Your browser may keep its own history and files.

## Run the preview

There’s no public release yet. To run from source on Windows x64, install the .NET 10 SDK listed in [the setup guide](WORKFLOW.md#local-setup). From the project folder, run these commands in PowerShell.

```powershell
dotnet restore GameTierList.slnx --locked-mode
dotnet run --project src/GameTierList.Desktop --no-restore
```

[What’s coming next](ROADMAP.md) · [Build and test](WORKFLOW.md) · [How Replay import works](REPLAY.md) · [Design notes](REUSE.md)
