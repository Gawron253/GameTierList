# GameTierList

This Windows preview converts AnimeTierlist's desktop application to games. Create a local project, review your annual Steam Replay, curate the collection, then rank games on independent boards. The app saves edits locally. Open it again without a network connection to keep working.

**Use a new folder for this preview.** The active solution is [game/GameTierList.slnx](game/GameTierList.slnx). The older root solution and GT-05 builds remain separate. Existing GT-05 and AnimeTierlist projects stay with their respective apps.

## Try it

Run **GameTierList.exe** from the extracted Windows x64 build. Enter a project name and choose **Create**.

![Project picker](docs/images/conversion-projects.png)

### Import your games

Paste a public Replay link and choose **Import games**, or choose a year and open saved HTML. Confirm missing or conflicting totals and decide what to do with unclassified games. **Create collection** commits the first selection.

![Annual review](docs/images/conversion-review.png)

### Find names and covers

**Find names & covers** opens a separate lookup. Only **Start lookup** sends missing AppIDs, including hidden and excluded rows, to the chosen provider. Steam Store is experimental and needs no Steam installation or key. Wikidata supplies names only. SteamGridDB requires your own key. You can also edit names and choose local cover images. See [privacy and limits](docs/REPLAY.md#optional-online-details).

![Game collection with inspector](docs/images/conversion-collection.png)

### Find and arrange games

Use **Games only** to exclude demos, playtests and unclassified entries in one undoable step. Search by name or AppID, filter, check games and drag to arrange them.

### Rank your games

**Create board** pins the included games. Drag into tiers or use the number keys. The collection's **Update from Replay** and each board's **Update** are separate reviews.

![Tier board](docs/images/conversion-board.png)

### Save and reopen a collection

Changes save inside the project. Wait for **Saved**, then choose **Close project**. Select the same project in this copy of GameTierList and choose **Open** to resume offline.

**Export PNG** writes a ranking. **Export project** creates a portable `.gamerankx` archive. Keep archives private. They can contain annual play records and artwork. See the [portable guide](game/README.md), [workflow](docs/WORKFLOW.md), [roadmap](docs/ROADMAP.md) and [source and license notes](docs/REUSE.md). Screenshots use synthetic games and images.
