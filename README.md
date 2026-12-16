# GameTierList

See your year on Steam in one list. Import your [Steam Replay](https://store.steampowered.com/replay/) to see how many games you played, how many sessions you had and where your playtime went.

**Windows preview** · Find, select and arrange games, then save a collection you can reopen offline. Look up missing names and covers even if Steam and your games aren’t installed. Tier boards are next. [Run the preview](#run-the-preview) if you’re starting from the source code.

![GameTierList with Steam Replay import and Open collection side by side](docs/images/import.png)

## Import your games

1. Select **Open Steam Replay** in GameTierList. In your browser, open the year you want and choose **Share** to copy a public Replay link.
2. Paste the link into GameTierList. The app reads the year from the link and checks it against the page when you import.
3. Select **Import games**. The list shows your play sessions and each game’s share of your total playtime. Importing only opens a preview.

**Prefer to keep your Replay private?** Open it in your browser, press **Ctrl+S** and save the page as **HTML only**. In GameTierList, expand **Use a saved file**, check **File year** and select **Choose saved file**. You can leave the link blank.

## Save and reopen a collection

1. Checked games are included. Click a checkbox or press **Space** on a selected row. Regular games start checked. Show **Demos** or **Playtests** to add them. An amber dash needs a decision. Check it to include the entry or select **Skip**. **Show issue** reveals a hidden problem.
2. Replace any placeholder such as `Steam App 902` with a name you recognize. Include at least one entry. If the total differs from Steam or cannot be verified, check the list and tick the review box before saving.
3. Select **Save collection** and choose a new `.gamerank` file. Wait for the saved message. If saving fails, retry with a different name or folder, or discard the changes.
4. On the opening screen select **Open collection**. You can reopen the file without Steam, a link or the original HTML. **Edit a copy** shows the skipped rows again. Save changes under a new name to keep the original intact.

If the editor flags an incomplete character, retype it in the indicated row. Multilingual titles and emoji are supported.

Open a standalone `.gamerank` file saved by GameTierList. If a database tool has it open, close that tool first. Files in SQLite WAL mode or with companion files are unsupported. Keep any companions with the original because they may contain pending changes.

### Find names and covers

In review or **Edit a copy**, choose **Find names & covers…**. GameTierList keeps names from the Replay, details already in the collection and your own edits. Importing and reopening never start a lookup.

![Choose a source and see how many Steam AppIDs will be sent](docs/images/lookup.png)

- **SteamGridDB** finds names and covers. Choose **Open preferences**, sign in to [SteamGridDB](https://www.steamgriddb.com/profile/preferences) and generate your own API key under **API**. Paste it into the masked box. The app keeps the key until you close the window and sends it only to the SteamGridDB API.
- **Wikidata** finds names without a key. Community labels can differ from Steam’s names. Some games have no match.

Select **Start lookup** to send the displayed number of Steam AppIDs to that service. This includes hidden and skipped rows with missing details. GameTierList never sends the service your Replay link, account ID, play statistics or library files. SteamGridDB covers come from its image server.

**Cancel lookup** discards that attempt. If a service stops early, you can keep partial results and choose **Try again** for remaining gaps. **Undo** reverses one lookup. You can always edit a title, including a placeholder like `Steam App 902`.

**Offline options** · Choose **Use a local Steam folder offline…** for a folder containing `steamapps` or `appcache`. Click **+** or a cover to pick your own PNG or JPEG up to 8 MiB. Select the row and choose **Remove cover** to clear it. Hover for a larger preview and the SteamGridDB grid number when available.

**Saving** · Save a new file to keep results offline. It holds up to 800 center-cropped 200 × 300 covers. Keep downloaded art private and check [SteamGridDB’s terms](https://www.steamgriddb.com/terms) before sharing. Missing details never block saving.

**Compatibility** · No API key is needed to import, save or reopen. This build reads v1 and v2 collections. A file with SteamGridDB artwork uses v3 and needs this build or newer. Keep your original for older versions.

### Find and arrange games

![A synthetic review with title search, active column filters and a sort by sessions](docs/images/curation.png)

- **Find** by current title or Steam AppID with **Ctrl+F**. Use **×** or **Esc** in the search box to clear the text. The **Show** checkboxes and column filters narrow the list together. For sessions and playtime share, try `>=10`, `<2.5%` or `?` for missing values. These controls also work after reopening a collection.
- **Include** and **Skip** apply to the displayed number of matching, editable classified entries, including rows beyond the screen. Hidden rows and unclassified entries keep their choices.
- **Games only** changes what you save across the entire list, including hidden rows. It skips non-games and keeps your regular game choices. Untick it before saving to restore previous non-game choices. Pending entries still need a decision. To include one, turn off **Games only** first.
- **Sort** by clicking a column name. Click again to reverse, then again to return to manual order. **Manual order** keeps the filters. **Reset view** also clears every filter and shows all types.
- **Move up** or **Move down** swaps the selected row with its nearest visible neighbor in manual order. You can also use **Ctrl+↑** or **Ctrl+↓**. Hidden rows stay in place. The **#** column shows manual positions, numbered consecutively for included games when reopened. Hover over the number for the original Replay position.
- **Undo** and **Redo** (**Ctrl+Z** and **Ctrl+Y**) cover selections, title edits, moves and group actions. Each bulk action takes one step. Search, filters and sorting stay separate from saved order and edit history. Saving keeps your choices and resets the history.

### If the count looks wrong

Compare the game count with **Games Played** on the same year’s Replay. Demos and playtests are listed separately. If GameTierList can’t read the total, select **Back to import**, expand **Compare the game count** and enter it yourself. A manual match stays marked as unverified.

### What gets saved?

Pasting a link sends nothing. **Import games** requests that Replay from Steam without signing you in. Saved files are read offline. Only an explicit save creates a collection. The file contains your annual game history, including skipped rows, available statistics, count review, choices, imported names, title edits and cover thumbnails. Treat it as private. GameTierList leaves out the Replay link, profile, HTML, API key, original image files and source paths. Your browser may keep its own history and files.

## Run the preview

There’s no public release yet. To run from source on Windows x64, install the .NET 10 SDK listed in [the setup guide](docs/WORKFLOW.md#local-setup). From the project folder, run these commands in PowerShell.

```powershell
dotnet restore GameTierList.slnx --locked-mode
dotnet run --project src/GameTierList.Desktop --no-restore
```

[What’s coming next](docs/ROADMAP.md) · [Build and test](docs/WORKFLOW.md) · [How Replay import works](docs/REPLAY.md) · [Design notes](docs/REUSE.md)
