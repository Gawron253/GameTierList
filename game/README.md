# GameTierList · Windows preview

Extract the entire ZIP into a new writable folder and run **GameTierList.exe**. The Windows x64 runtime is included. This is a separate preview with its own local format. Start fresh. Leave existing GameTierList and AnimeTierlist folders in place.

1. Name a project and choose **Create**. Paste a public Steam Replay link, then click **Import games**. You can also set **File year** and choose **Saved HTML** to work offline.
2. Check Games Played, resolve any undecided entries, name the collection and choose **Create collection**. The review step saves nothing until you confirm.
3. Choose **Find names & covers** and **Start lookup** if you want online details. Steam Store is experimental and needs no key or Steam installation. Wikidata supplies names. SteamGridDB takes your own API key. Missing details are normal. Use the inspector for your own titles and images.
4. Search or filter games. Check the ones you want. **Games only** excludes all non-games across this collection. Undo restores those choices.
5. Choose **Create board**. Drag games or select one and press a tier number. **0** returns a game to Unranked. **F1** shows the shortcuts. Boards remember their own titles and covers until you review **Update**.
6. Wait for **Saved** before closing. Reopen this copy of the app to continue offline. **Export PNG** writes a ranking. **Export project** writes a portable `.gamerankx` archive. Importing an archive makes a new project.

**Privacy**  Import games requests only the Replay and permitted Steam redirects. Lookup sends missing game IDs for the whole collection, including hidden and excluded games, to the selected service. Image requests use its approved CDN. Only SteamGridDB's API receives its key. Local projects retain game details, annual facts and chosen images. Keep them private and only share artwork you have permission to use.

**Storage**  Projects and settings are in `GameTierListData` beside the executable. If the folder is read-only, pick a writable parent for this session. Keep the entire data folder or export a project before changing builds. No compatibility with previous project formats is assumed.

Based on AnimeTierlist by Gawron253. See LICENSE, THIRD_PARTY_NOTICES.md and the packaged licenses folder.
