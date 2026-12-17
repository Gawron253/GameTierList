# Steam Replay import

**Conversion preview.** The active [Replay reader](../game/src/GameTierList.Infrastructure/SavedReplayPage.cs) and [importer](../game/src/GameTierList.Infrastructure/ReplayImporter.cs) preserve the donor validation rules below. The converted [acquisition view](../game/src/GameTierList.Desktop/ViewModels/AcquisitionViewModel.cs) uses automatic year detection for links and a file year for saved HTML. Reviewed updates stay in the same year. Details lookup runs separately from the collection. [Current storage and controls](WORKFLOW.md#storage-and-compatibility) supersede earlier references to the original wizard, local installation scanner, standalone files and project versions. Earlier live observations are historical. The conversion checks used synthetic data only.

## What the initial check established

One shared 2026 Replay exposed a structured annual `game_summary` containing unique Steam AppIDs. Its regular entries matched the displayed Games Played count when demo rows were separated. The first `games` list was only a top ten. Monthly summaries, rankings, achievements, demos attached to store records and unrelated recommendations make a page-wide AppID search unreliable. Some entries lacked full store details.

This was a one-page observation. The embedded format is subject to change. It does not establish support across years, languages, visibility settings or page variants. No personal link, profile, real game history or page capture is needed in this repository.

## GT-01 · Parse an annual summary offline

**Deliverable** — A buildable .NET solution and deterministic tests. Start at the decoded annual statistics JSON object. The HTML envelope, live requests, UI and database belong to later tasks.

1. Follow [the workflow](WORKFLOW.md) to create `GameTierList.slnx`. Add a small Core model, an Infrastructure parser using `System.Text.Json` and the required test project. Keep the public result independent of the JSON library. Avoid empty application and UI projects.
2. Require an unambiguous year and annual `game_summary` array on the selected object. Retain source ordinal, positive Steam AppID, demo/playtest flags and available stats. Preserve unknown optional values as missing. Store `total_playtime_percentagex100` as an integer in hundredths of a percentage point. A value of 1250 displays as 12.50%. Do not infer hours from it.
3. Return a preview that separates regular, demo and playtest rows and can explain why an input cannot be accepted. A playtest flag takes precedence if both flags are true. Unknown classification needs review. Reject invalid IDs, conflicting or duplicated identities and malformed required fields without silently dropping records. Report a missing summary separately from a recognized empty one.
4. Keep source order within each group. Compare the count of regular rows with an independently supplied Games Played value when available. A mismatch blocks automatic acceptance. An unavailable comparison must remain visible. Missing artwork or titles must never remove a row.
5. Add small synthetic fixtures and run the [checks](WORKFLOW.md). Update the guide, workflow and roadmap to reflect actual commands, test results and outstanding work.

### Implemented parser boundary

Call [`ReplayParser.Parse(annualJson, gamesPlayed)`](../src/GameTierList.Infrastructure/ReplayParser.cs) with a decoded object and an optional independent nonnegative count. The [result](../src/GameTierList.Core/Replay.cs) is a `ReplayPreview` or a `ReplayFailure` with an error category and, for row validation errors, a zero-based source ordinal. A failure exposes no partial collection.

- Use exact JSON keys and integer numbers. The accepted year range is 1–9999. AppIDs are positive unsigned 32-bit integers. Sessions range from 0 to 2,147,483,647 and playtime share from 0 to 10,000. Duplicate object keys anywhere in the input count as malformed JSON. Repeated annual AppIDs fail even if their flags agree.
- Missing or null stats and flags stay unknown. If either flag is unknown the row goes in `Unknown`. With both flags known, playtest takes precedence. Titles and artwork are outside this model.
- A missing array produces `MissingSummary`. An empty array yields an empty preview. Only a nonempty preview with fully classified rows and a matching independent regular count can pass automatically. The comparison remains visible as `Match`, `Mismatch` or `Unavailable`. No project writes occur.

### Example test input

This is an invented, reduced object for the parser boundary. [Saved-page tests](../tests/GameTierList.Infrastructure.Tests/SavedReplayPageTests.cs) cover the separate HTML envelope.

```json
{
  "year": 2026,
  "games": [{"appid": 42}],
  "months": [{"game_summary": [{"appid": 314}]}],
  "game_summary": [
    {"appid": 902, "demo": false, "playtest": false, "total_playtime_percentagex100": 1250, "total_sessions": 3},
    {"appid": 45, "demo": true, "playtest": false},
    {"appid": 17, "demo": false, "playtest": false},
    {"appid": 68, "demo": false, "playtest": true}
  ]
}
```

With an independently provided count of 2, assert regular IDs **[902, 17]**, demos **[45]** and playtests **[68]** in that order. The first regular row has three sessions. Sessions for 17 are unknown. Neither 42 nor 314 belongs in the result. Add a fixture with more than ten regular entries, plus cases for reordered properties, extra fields, no summary, empty summary, invalid and duplicate IDs, missing flags, invalid stats, malformed JSON and count disagreement. Assert exact outputs and error categories independently of the parser.

## GT-02 · Connect the preview to a real page

### Import from a shared link

**Decision, 16 December 2026.** The project owner approved a single user-initiated import of a publicly accessible Steam Replay. The user pastes a link, clicks **Import games**, then reviews the games. This supersedes the earlier browser-only choice. [Valve's Steam Subscriber Agreement, section 4.C](https://store.steampowered.com/subscriber_agreement/) restricts automation. Its application to this specific interaction remains uncertain. Valve has not confirmed an exception.

- **One action, one Replay.** Pasting or editing a link sends nothing. The app displays the year from the link as a read-only label. Clicking **Import games** reads the year again from the current link and starts one retrieval. The saved file year has no effect on a link import. The window blocks overlapping submissions. There are no automatic retries, background refreshes, crawling or requests for related assets.
- **Validate before connecting.** [ReplayLink](../src/GameTierList.Infrastructure/ReplayLink.cs) accepts HTTPS Store paths on `store.steampowered.com` under `/replay/` or `/yearinreview/` with a profile, year and optional share segment, or a short `s.team/yYY/…` link. Import supports the optional language parameter `l`. Generic or signed-in routes such as `my` are browser-only. The input and each raw redirect must pass validation before a request. Only absolute HTTPS and root-relative redirects are supported. Stay in the selected year. A short code can expand to a Store profile and a vanity name can resolve to a numeric Steam ID. Reject a different short code, a return from Store to short links or a switch between numeric profiles.
- **Keep it anonymous.** [ReplayImporter](../src/GameTierList.Infrastructure/ReplayImporter.cs) uses a fresh HTTP transport without cookies, credentials, proxy or browser sessions. It reports fixed failure categories. GameTierList does not save or log links, tokens or page contents. The browser may keep history when explicitly opened.
- **Reuse the saved-page preview.** The whole operation has a 30-second deadline and allows four validated redirects at most. Loops stop before a repeat request. Only a complete HTTP 200 HTML response without content encoding goes to the same inert, bounded 16 MiB reader. The same year, count, classification and review rules apply. Scripts and assets stay inactive.
- **Keep the fallback explicit.** For private pages, denial, rate limits, timeouts or unsupported content, the preview explains the failure. Select **Open Steam Replay** to open the browser. Under **Use a saved file**, check **File year** to select the right annual record if the page includes several years, then select **Choose saved file**. Cancellation stops the operation. The app never launches the browser automatically or writes a project.

[Fake HTTP tests](../tests/GameTierList.Infrastructure.Tests/ReplayImporterTests.cs) assert the exact request sequence and compare ordered rows and counts with the same saved HTML. [Offscreen WPF tests](../tests/GameTierList.Desktop.Tests/ReplayWindowTests.cs) check the button behavior, the displayed comparison and both fallbacks. The [local evidence](#local-evidence) covers one public English Replay.

Keep the offline checks for rejected redirects, cancellation and failure without retries. A rejected destination must receive zero requests. The same HTML must give equivalent previews through both import paths.

### Saved HTML and preview checks

- Accept a file selected by the user. Bound input size and nesting, parse inert HTML, then decode only the expected embedded data. Never execute scripts or load resources from the file. Verify the selected year and annual object. A sign-in page, inaccessible Replay or incompatible schema gets an actionable message.
- Compare the preview against a user-authorized sample locally, including IDs beyond the top ten. Record only non-identifying outcomes. Test cancellation, deliberate count drift, nested lookalike lists and unavailable metadata. Make confirmation explicit before any write.

### GT-02 access decision

The [shared-link decision](#import-from-a-shared-link) replaces the initial browser-only policy recorded in the GT-02 progress log. Sign-in remains in the user's own browser. Treat links and saved pages as private.

### Saved-page contract

[SavedReplayPage](../src/GameTierList.Infrastructure/SavedReplayPage.cs) reads up to 16 MiB of UTF-8. AngleSharp runs without scripts or resource loading, with a nesting limit of 128 and a 150,000 element budget. JSON depth is limited to 64 per decoded layer. The supported page has one inline `application/json` script with ID `valve-ssr-data` and route `/replay/:steamid/:year`. Decode its `renderContext.queryData` string and select exactly one `queries` entry with key `["YIR", "Get", …, year]`. Require successful query and service status and verify both the key year and `state.data.stats.year` against the user's choice. Only `state.data.stats.playtime_stats.game_summary` feeds the annual parser. The [field definitions](https://github.com/SteamDatabase/Protobufs/blob/master/webui/service_salefeature.proto) also distinguish the annual array from monthly records.

Cached queries for other years are skipped. Duplicate matches are ambiguous. A well-formed key for another year or a disagreement with the year in the selected statistics yields a year mismatch. Malformed keys, malformed year fields and generic service errors mean unsupported data. A visible password form or explicit access denial yields an access warning. Negative manual counts and out-of-range input years fail before reading.

### Annual count and review

[`ReplayHeadline`](../src/GameTierList.Infrastructure/ReplayHeadline.cs) requires one active English Steam Replay statistics title with the selected year. The title can use literal text, a separate year element or a name span followed by the title and year separated by an HTML comment. The profile banner with a nested avatar is separate. The next sibling must be a statistics block starting with the number and Games Played label. A number may be wrapped in one span.

Steam can send the annual section later in the same response. [ReplayStream](../src/GameTierList.Infrastructure/ReplayStream.cs) recognizes an empty template between the observed boundary comments in an active section. A hidden container at the body level must be immediately followed by a standalone `$RC` marker linking its unique ID to that template. The reader treats the marker as text. Only this container's own hidden attribute is discounted for the headline check. Other hidden content, inactive ancestors, common inline hiding styles, navigation, footers and sidebars remain excluded. No scripts, layout or stylesheets run.

- A missing, ambiguous or unreadable headline cannot verify a count. A manual number can still be compared with the list. Even a match stays visibly unverified and blocks automatic acceptance.
- The headline counts regular entries only. If a manual entry conflicts with it, the warning shows the entered, headline and regular counts. Check the original year, correct the entry or resave the page. A different regular total requires review.
- Rows with incomplete flags stay visible and unclassified, even when demos and playtests are hidden. Choose Include or Skip for each such entry. The original classification stays unknown. Mismatched and unverifiable counts require a separate acknowledgement before [saving a collection](../README.md#save-and-reopen-a-collection).

### GT-03 annual observations

The [public field definitions](https://github.com/SteamDatabase/Protobufs/blob/master/webui/service_salefeature.proto#L45-L63) identify `played_controller`, `played_vr` and `played_deck` as optional booleans on [annual game summaries](https://github.com/SteamDatabase/Protobufs/blob/master/webui/service_salefeature.proto#L332-L345). The reader stores these exact flags per game and year. Null or missing means unknown. A supplied false stays false. These fields do not provide device-specific durations. The reader does not infer them from aggregate device sessions, rankings or monthly rows. The flags are stored for later use and are not displayed yet. Mapping is checked against the schema and synthetic fixtures. Field presence on real pages remains unverified.

### Local evidence

One authorized 2026 English short link resolved through two checked Steam redirects to static HTML during development. A separate local read of the saved response confirmed the displayed regular count, all source positions, AppIDs, flags, sessions and playtime shares, including rows beyond ten. The temporary capture was removed. This verifies one static response. Browser-specific save transformations, other layouts and locales remain unverified.

An authorized live import returned the annual rows but left the streamed headline unverified. Reading the same response in memory with the revised reader produced an automatic match without manual input. The year and all ordered rows in every group were unchanged. The response was discarded. This checks one English 2026 layout. The repeatable tests use synthetic data.

### Follow-up compatibility and metadata

| Case | Offline evidence | Remaining gap |
| --- | --- | --- |
| Earlier years | One synthetic page with 2025 and 2026 selects the requested annual list and matching count. Duplicate matches fail. | Earlier real page formats are unverified. |
| Localized counts | A Polish label leaves the English comparison unavailable. Manual values require review. | Automatic localized recognition is unsupported. |
| Browser saves | Synthetic HTML with and without companion resource references gives identical annual membership. | HTML-only and complete saves by actual browsers are unverified. A save without the embedded data is unsupported. |
| Flags and playtests | Omitted flags stay unknown. A playtest is separate from the regular count, including when both flags are true. | Real flag omission and Steam's count treatment of playtests across years remain unverified. |

[The synthetic coverage case](../tests/GameTierList.Infrastructure.Tests/SavedReplayPageTests.cs) joins normalized embedded candidates to five distinct annual AppIDs. Three have a nonblank title, two have a portrait reference and one has both. Duplicate records count once. Unrelated IDs and landscape art do not contribute. This checks the measurement method. **Real title and portrait coverage are both unknown.** The fixture does not establish a store record schema or image availability.

For a future authorized local comparison, use every unique annual AppID as the denominator, including demos, playtests and unknowns. Measure unambiguous title and portrait references separately. Record only aggregate counts. Preserve order and every annual row when either field is missing or conflicting. Show the Steam AppID, an editable fallback title and a retryable local cover option when metadata is missing. Preserve sessions, playtime share and optional device flags per year without treating absence as zero or false. Never retain the page or share link in project data.

### GT-04 · Game details

[ReplayStoreItems](../src/GameTierList.Infrastructure/ReplayStoreItems.cs) runs after the annual parser. The [StoreBrowse protocol definition](https://github.com/SteamDatabase/Protobufs/blob/master/steam/steammessages_storebrowse.steamclient.proto) identifies the app type and the separate name and library capsule fields. The supported cache shapes are synthetic examples. Actual Replay query keys and coverage remain unverified.

- Accept successful `StoreItem`, `StoreItems` and `StoreBrowse` queries with a direct item, an array or a `store_items` array. Require numeric application type 0, matching `id` and `appid`, annual membership and success 1 when present. Ignore unsupported records. Duplicate matching values count once. Conflicting names and portraits are discarded independently.
- Accept valid nonblank names. The local portrait hint is limited to `library_600x900.jpg`, a 40-hex-digit JPEG filename or one 40-hex-digit directory plus that exact library filename. It is never treated as a URL and is discarded on leaving review. No asset fetch occurs.
- [SteamLibrary](../src/GameTierList.Infrastructure/SteamLibrary.cs) is an explicit folder action. Under the selected local root it looks for `steamapps/appmanifest_<AppID>.acf` (up to 256 KiB) and requires a matching direct AppState ID and unique direct name. See [ACF overview](https://github.com/leovp/steamfiles/blob/master/docs/acf_overview.rst) and [Steam client file formats](https://reverseengineering.wiki/index.php/Format%3ASteam_client_data_files). It does not import the library, follow library configuration or inspect userdata.
- Under `appcache/librarycache`, the reader checks an exact safe portrait hint, the AppID directory and the older AppID-prefixed filename. A fallback accepts one unambiguous `library_600x900.jpg` in a [content-hash subdirectory](https://github.com/Nonary/Vibepollo/issues/554) of that AppID. It stops after 64 directories. It skips missing files, reparse points, landscape headers and ambiguous fallback matches. Mapped network drives and UNC paths are unsupported. No Steam installation or personal capture was used to test these patterns.
- If the game is absent, uninstalled or missing artwork, keep its annual facts, ID, manual order and choices. Repeat the folder action or use the [manual fallback](../README.md#find-names-and-covers).

### Optional online details

**Import games** still requests only the shared Replay. **Find names & covers…** opens setup without traffic. Only **Start lookup** or **Try again** starts [a batch](../src/GameTierList.Infrastructure/OnlineDetails.cs) for the chosen service. No background refresh or automatic provider switching. The optional folder action stays offline.

1. Use embedded names, existing source names, manual titles and cached thumbnails first. List missing fields by numeric Steam AppID, including skipped and hidden rows, and disclose the destination and count. IDs can reveal which games are in the collection. Never transmit source order, Replay links, profile data, play history, library files, local paths or edited titles.
2. The default [Steam Store preview](../src/GameTierList.Infrastructure/SteamStore.cs) requests up to 20 AppIDs per batch from `api.steampowered.com/IStoreBrowseService/GetItems/v1/`, with fixed English/US store context and no credentials. It asks for assets only when a cover is missing. Require success 1 and a requested AppID. If present, item type, visibility and ID must agree. Skip duplicates. Use only the returned library portrait paths with a matching `steam/apps/<appid>/` template, literal `${FILENAME}` and optional numeric timestamp. A filename can include one 40-hex-digit subdirectory. Fetch from `shared.akamai.steamstatic.com/store_item_assets/` only. Prefer 2x, then the returned smaller option for a missing or invalid file. Require 600 × 900 or 300 × 450 PNG or JPEG pixels. See [access and rights](REUSE.md#steam-store-browse).
3. [SteamGridDB](../src/GameTierList.Infrastructure/SteamGridDb.cs) uses a user-supplied bearer key only on the HTTPS API at `www.steamgriddb.com/api/v2/`. Follow the [OpenAPI description](https://www.steamgriddb.com/static/openapi.yml) for exact `games/steam/{appid}` and `grids/steam/{appid}` requests. Accept one game name and rank up to 50 static 600 × 900 PNG/JPEG grids by score. Request safe content and exclude humor and flashing art. If response flags are absent this depends on provider filtering. No pixel-level moderation. Download only a returned plain grid file under `https://cdn2.steamgriddb.com/grid/` without authorization. Allow one alternate if the first is missing or invalid. Reject unexpected image dimensions before decoding.
4. [Wikidata](../src/GameTierList.Infrastructure/WikidataNames.cs) uses the [v2 query service](https://www.wikidata.org/wiki/Wikidata:SPARQL_query_service/API) at `query-next.wikidata.org/sparql` with up to 20 IDs per request, no key and no artwork. Require a unique best-rank [P1733](https://www.wikidata.org/wiki/Property:P1733) match in both directions. Prefer English, then the default label. Ambiguous matches keep the editable placeholder.
5. [Transport](../src/GameTierList.Infrastructure/ProviderHttp.cs) limits each lookup to one request at a time, at least 500 ms between starts, 15 seconds per request, eight minutes overall, 600 requests and 128 MiB of response bodies. JSON caps are 64 KiB for a game, 256 KiB for names and 1 MiB for grids or a Steam batch. Each image is limited to 8 MiB. No redirects, cookies, proxies, automatic retries or provider error text. HTTP 429 pauses that provider in this window for 1 minute to 24 hours based on Retry-After.
6. Apply only requested, still-missing fields to the same editor in one undo step. Keep completed results on partial failures. A manual retry recalculates gaps and prioritizes unfinished IDs after interruption. Cancellation discards staged results. Never approve counts or change selection or order. Drafts remain unsaved until confirmed. Creating the collection or autosaving a later edit includes thumbnails and numeric SteamGridDB credit, never the key or a provider URL.

**Limits as of 2026-12-16.** Verification used synthetic responses. Live query compatibility, rate policy, artwork availability, safety tags and match coverage are unverified. The [Wikimedia User-Agent policy](https://foundation.wikimedia.org/wiki/Policy:Wikimedia_Foundation_User-Agent_Policy) recommends contact information. The test build identifies the application without a personal contact. Requests could be blocked. Arrange a public project contact before distribution.

SteamGridDB documents [API access](https://www.steamgriddb.com/api/v2) but its [general terms](https://www.steamgriddb.com/terms) restrict automation and redistribution and describe personal, non-commercial use. No specific permission for batches, thumbnail retention or sharing is assumed. The local preview credits the grid in its tooltip. Confirm permitted use, caching, attribution and artwork rights before distribution or export.
