# GameTierList

See your year on Steam in one list. Import your [Steam Replay](https://store.steampowered.com/replay/) to see how many games you played, how many sessions you had and where your playtime went.

**Windows preview** · Games appear by their Steam ID number. Names, cover art, saved collections and tier boards are planned. [Run the preview](#run-the-preview) if you’re starting from the source code.

![GameTierList with a single field for your public Steam Replay link, an Import games button and an option to use a saved file](docs/images/import.png)

## Import your games

1. Select **Open Steam Replay** in GameTierList. In your browser, open the year you want and choose **Share** to copy a public Replay link.
2. Paste the link into GameTierList. The app reads the year from the link and checks it against the page when you import.
3. Select **Import games**. The list shows your play sessions and each game’s share of your total playtime. Turn on **Show demos** or **Show playtests** to include them.

**Prefer to keep your Replay private?** Open it in your browser, press **Ctrl+S** and save the page as **HTML only**. In GameTierList, expand **Use a saved file**, check **File year** and select **Choose saved file**. You can leave the link blank.

### If the count looks wrong

Compare the game count with **Games Played** on the same year’s Replay. Demos and playtests are listed separately. If GameTierList can’t read the total, select **Back to import**, expand **Compare the game count** and enter it yourself. A manual match stays marked as unverified.

### What gets saved?

Pasting a link sends nothing. **Import games** requests that Replay from Steam without signing you in. Saved files are read offline. GameTierList doesn’t save the link, page or game list. Your browser may keep a history and any files you save.

## Run the preview

There’s no packaged download yet. To run from source on Windows x64, install the .NET 10 SDK listed in [the setup guide](docs/WORKFLOW.md#local-setup). From the project folder, run these commands in PowerShell.

```powershell
dotnet restore GameTierList.slnx --locked-mode
dotnet run --project src/GameTierList.Desktop --no-restore
```

[What’s coming next](docs/ROADMAP.md) · [Build and test](docs/WORKFLOW.md) · [How Replay import works](docs/REPLAY.md) · [Design notes](docs/REUSE.md)
