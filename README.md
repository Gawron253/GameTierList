# GameTierList

See your year on Steam in one list. Import your [Steam Replay](https://store.steampowered.com/replay/) to see how many games you played, how many sessions you had and where your playtime went.

**Windows preview** · Review your games, edit their titles and save a local collection you can reopen offline. Automatic names, artwork and tier boards are planned. [Run the preview](#run-the-preview) if you’re starting from the source code.

![GameTierList with a single field for your public Steam Replay link, an Import games button and an option to use a saved file](docs/images/import.png)

## Import your games

1. Select **Open Steam Replay** in GameTierList. In your browser, open the year you want and choose **Share** to copy a public Replay link.
2. Paste the link into GameTierList. The app reads the year from the link and checks it against the page when you import.
3. Select **Import games**. The list shows your play sessions and each game’s share of your total playtime. Importing only opens a preview.

**Prefer to keep your Replay private?** Open it in your browser, press **Ctrl+S** and save the page as **HTML only**. In GameTierList, expand **Use a saved file**, check **File year** and select **Choose saved file**. You can leave the link blank.

## Save and reopen a collection

1. Regular games start on **Include**. To add a demo or playtest, show that group and change **Skip** to **Include** on the row. Hiding a group keeps its choices. Decide whether to include or skip each unclassified entry.
2. Replace any placeholder such as `Steam App 902` with a name you recognize. Include at least one entry. If the total differs from Steam or cannot be verified, check the list and tick the review box before saving.
3. Select **Save collection** and choose a new `.gamerank` file. Wait for the saved message. If saving fails, retry with a different name or folder, or discard the changes.
4. On the opening screen select **Open collection**. You can reopen the file without Steam, a link or the original HTML. **Edit a copy** shows the skipped rows again. Save changes under a new name to keep the original intact.

If the editor flags an incomplete character, retype it in the indicated row. Multilingual titles and emoji are supported.

Open a standalone `.gamerank` file saved by GameTierList. If a database tool has it open, close that tool first. Files in SQLite WAL mode or with companion files are unsupported. Keep any companions with the original because they may contain pending changes.

### If the count looks wrong

Compare the game count with **Games Played** on the same year’s Replay. Demos and playtests are listed separately. If GameTierList can’t read the total, select **Back to import**, expand **Compare the game count** and enter it yourself. A manual match stays marked as unverified.

### What gets saved?

Pasting a link sends nothing. **Import games** requests that Replay from Steam without signing you in. Saved files are read offline. Only an explicit save creates a collection. The file contains your annual game history, including skipped rows, available statistics, count review, choices and edited titles. Treat it as private. GameTierList leaves out the Replay link, profile and HTML. Your browser may keep its own history and files.

## Run the preview

There’s no packaged download yet. To run from source on Windows x64, install the .NET 10 SDK listed in [the setup guide](docs/WORKFLOW.md#local-setup). From the project folder, run these commands in PowerShell.

```powershell
dotnet restore GameTierList.slnx --locked-mode
dotnet run --project src/GameTierList.Desktop --no-restore
```

[What’s coming next](docs/ROADMAP.md) · [Build and test](docs/WORKFLOW.md) · [How Replay import works](docs/REPLAY.md) · [Design notes](docs/REUSE.md)
