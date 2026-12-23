# Steam Replay and game details

Use [the converted Windows app](GUIDE.md) for this workflow. The [GT-05 reference](history/REPLAY.md) preserves the earlier schema investigation and observations. Its standalone files, setup screens and Steam folder scanner belong to the earlier build.

## Import from a shared link

The [acquisition view](../game/src/GameTierList.Desktop/ViewModels/AcquisitionViewModel.cs) reads a year from a [supported shared link](../game/src/GameTierList.Infrastructure/ReplayLink.cs). Paste a public `s.team` Replay link or the public Steam Store Replay URL with its year. **File year** applies only to saved HTML. **Games Played** is optional. Pasting and editing the fields send nothing.

- Only **Import games** requests a Replay. The [importer](../game/src/GameTierList.Infrastructure/ReplayImporter.cs) allows one anonymous retrieval with at most four validated HTTPS redirects, the same year throughout and a 60-second deadline. Windows can hold the first connection of a newly extracted copy for several seconds, so a shorter limit could fail on the first import. There are no cookies, sign-in, retries, crawling, background refreshes or follow-up image requests.
- **Open Steam Replay** explicitly opens a browser. A private profile, access denial, timeout or unsupported page can prevent link import. If you have access in your browser, save the Replay as HTML and try the offline route. The browser may keep history.
- The [owner's decision](history/REPLAY.md#import-from-a-shared-link) covers this single action. The scope of permitted service use and artwork retention for distribution remains an open verification item.

## Saved HTML and preview checks

Set **File year** to the year of the saved page, select **Saved HTML** and choose a UTF-8 `.html` or `.htm` file. The [same reader](../game/src/GameTierList.Infrastructure/SavedReplayPage.cs) processes both inputs offline. Maximum size is 16 MiB. It neither executes scripts nor downloads assets. A screenshot or a browser archive such as MHTML is outside the supported input format.

1. Match one annual `YIR` / `Get` record for the selected year and check the year inside the returned statistics. The source of membership is `stats.playtime_stats.game_summary`. Top games, months, achievements and store records may repeat games.
2. The [parser](../game/src/GameTierList.Infrastructure/ReplayParser.cs) requires a unique positive integer AppID per row. Reject ambiguous input or invalid rows as a whole. Preserve original position, flags, sessions, hundredths of a percentage point and nullable controller, VR and Steam Deck observations. Missing values are distinct from zero or false. A percentage does not establish hours.
3. [Embedded store items](../game/src/GameTierList.Infrastructure/ReplayStoreItems.cs) may supply a title by exact annual AppID. A page asset hint cannot initiate a download. Placeholder titles such as `Steam App 1001` remain usable. Manual titles take precedence, followed by embedded names, provider names and the AppID fallback.

### Annual count and review

The [year-specific headline](../game/src/GameTierList.Infrastructure/ReplayHeadline.cs) is compared with regular games. Demos and playtests start excluded. If both flags are known and playtest is true, the row is a playtest. An unknown flag leaves the row unclassified. Make an explicit **Include** or **Skip** decision for every undecided row.

| What the app sees | What happens |
| --- | --- |
| Confirmed headline matches the regular game count | No separate count acknowledgement. Resolve any pending choices. |
| No verified headline, a manual-only total, or a mismatch with the regular game count | Review the source and acknowledge the count separately. A typed number alone cannot certify the result. |
| Entered total conflicts with a verified headline | The reader rejects the conflict. Correct or clear the optional count and import again. |
| Empty result, malformed data or incorrect year | No collection is created. |

**Skip demos & playtests** hides and unchecks those rows across the whole preview. Turning it off restores their previous checks. Search and type filters alone only change what is visible. Use **Undecided** to resolve unclassified games separately.

**Create collection** requires a unique valid name, at least one checked game and completed review. Validate the full year first. Only checked rows go into the saved [snapshot](../game/src/GameTierList.Core/Source.cs), collection, lookup scope and archive. Preserve their original Replay positions and the full count decision. A later **Exclude** in the collection keeps the game available for editing and excludes it from new rankings.

Do not retain the share link, account identifiers, raw HTML or credentials in a project, archive, screenshot or test log.

## Optional online details

Inside a collection choose **Find names & covers**. Opening this panel makes no requests. **Start lookup** sends the selected service the AppIDs missing relevant fields across the entire collection, including hidden and excluded games. IDs can reveal what someone played. The panel describes this scope. Showing the exact count before sending is an [optional improvement](ROADMAP.md#optional-improvements).

| Service | Current behavior |
| --- | --- |
| [Steam Store](../game/src/GameTierList.Infrastructure/SteamStore.cs) | Default, experimental and key-free. Requests names and library portraits in batches of up to 20 AppIDs. Validates returned paths, including hashed paths, against the expected AppID and Steam CDN. Asks as a US customer first. For AppIDs that Steam marks as country-restricted, sends one more request per batch with only those IDs and the two-letter Windows region. [Protocol and limitations](REUSE.md#steam-store-browse). |
| [Wikidata](../game/src/GameTierList.Infrastructure/WikidataNames.cs) | No key. Names only. Ambiguous matches can remain unresolved. |
| [SteamGridDB](../game/src/GameTierList.Infrastructure/SteamGridDb.cs) | Optional personal key, sent only to that provider's API. The collection clears the key field at lookup start. The image CDN receives no key. The inspector can display the selected grid number. In **Choose cover**, an explicit lookup can offer up to three distinct validated portraits for an uncovered Steam game. |

[Requests](../game/src/GameTierList.Infrastructure/ProviderHttp.cs) are bounded and paced. No redirects, silent changes of provider, or automatic retries. [Lookup](../game/src/GameTierList.Infrastructure/OnlineDetails.cs) uses the selected provider only. Never send play history, the Replay link, manual titles, cookies or local file paths. Completed results can be applied after a partial response. Cancellation leaves entries unchanged. The [collection](../game/src/GameTierList.Desktop/ViewModels/CollectionViewModel.cs) checks for a changed snapshot or edited row before applying late results.

**Manual and local games.** Only entries with a Steam AppID are eligible. No request is made for a local-only title. The picker never sends a current image, title or progress. **Keep backup and clear** is a separate confirmation before looking up a previously covered game. A cancelled lookup can be followed by **Restore original** offline.

**Offline fallback.** Set a custom title or choose a PNG or JPEG up to 8 MiB in the inspector. The app normalizes cover pixels to 200 × 300 and stores images as project assets. A missing cover does not prevent ranking. [Export rules](GUIDE.md#export-and-back-up) are stricter.

## Reviewed updates

Choose **Update from Replay** in the collection menu. Import the same year, select new entries and choose **Review update**. Existing games stay in the collection, including those marked excluded. Previously skipped games can be added here. Only checked new entries are added. Missing entries remain flagged in the collection. Keep manual order or adopt source order, then choose **Apply update**. The [refresh logic](../game/src/GameTierList.Core/Collections.cs) preserves custom titles and selected art. The review compares play facts by AppID and shows source order separately. A missing value differs from zero or false.

Each board has a separate **Update** action. Review membership and choose whether to keep pins, fill only missing or damaged covers, or refresh all titles and covers. Updating one board leaves the others untouched.

### Offline Steam validation

[SteamLookupFlowTests](../game/tests/GameTierList.Desktop.Tests/SteamLookupFlowTests.cs) sends synthetic responses through the collection command, HTTP adapter, Steam Store parser, WPF image decoder, asset store and SQLite session. The five rows include a manual name, an excluded game and games hidden by search. Two of four requested names and three of five portraits resolved. One game received only a name, one only a portrait and one neither. The manual name was preserved. The next explicit attempt sent only the three incomplete AppIDs. It ignored a contradictory response ID and did not redownload a saved image.

The test checks the saved hashes, exact center pixels of the three normalized 200 × 300 images, names, order and inclusion after reopening with no additional requests. It covers both 600 × 900 and 300 × 450 input. These fixture outcomes do not estimate Steam coverage.

### Combining yearly collections

A new combined snapshot copies separate source rows for each matching Steam AppID. Matching across selected collections is explicit. No network request is involved. Keep the original year, source name, inclusion, last-seen flag and nullable statistics per record. Same-year collections appear separately. Never add playtime shares or use a year played as a release date. No later changes propagate between these collections. Manual collections have no Replay observations and are excluded from this picker.

## Verification limits

[Offline tests](WORKFLOW.md#conversion-checks) use synthetic pages and mock services. They cannot establish real title and portrait coverage, access rules, localized counts, omitted flags, treatment of playtests, older years, browser save modes, or service availability. An authorized check on 23 December 2026 used one real English 2026 Replay. The regular game count matched the headline, demos were flagged and no row was undecided. Steam resolved every name and portrait once the regional lookup was added. Wikidata named 55 of 57. This is one account and one region. The [earlier observations](history/REPLAY.md#follow-up-compatibility-and-metadata) are historical. Record any separately authorized compatibility evidence as non-identifying outcomes, never as a personal Replay fixture.

## Separate library and game information actions

Library JSON is offline and yearless. A Steam file supplies numeric AppIDs and optional names. Ignore account data, playtime, links, supplied images and unrelated fields. Unknown or invalid Steam titles use the AppID fallback. Non-Steam products require a title and an explicitly selected Steam edition before any Steam lookup is possible. Import sends nothing. Only Replay collections can be refreshed from Replay or combined as years.

**Look up Steam details** requests missing basic information and release metadata for one selected AppID. The overview is staged until Apply. An explicit retry fills gaps without replacing existing fields. The UTC date indicates the last addition to the overview. The browser buttons use fixed HTTPS destinations and a numeric AppID only. Browser activity follows the user's browser settings. No automatic page reading, screenshot download or structured wiki requests.
