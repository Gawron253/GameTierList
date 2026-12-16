# Steam Replay import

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

- Accept a file selected by the user. Bound input size and nesting, parse inert HTML, then decode only the expected embedded data. Never execute scripts or load resources from the file. Verify the selected year and annual object. A sign-in page, inaccessible Replay or incompatible schema gets an actionable message.
- Treat paste-a-link as the desired experience. Check supported access and [Valve's automation terms, section 4.C](https://store.steampowered.com/subscriber_agreement/) before enabling direct requests. Technical accessibility alone does not establish permission. If unresolved, offer opening the link in the user's browser and importing a saved page. Confirm that the saved file retains the required data.
- For supported URL access, allow only recognized HTTPS Replay routes. Validate every redirect, including `s.team` short links, use bounded downloads and cancellation, and avoid credentials, cookies and background crawling. Never persist a share token in logs or project archives.
- Compare the preview against a user-authorized sample locally, including IDs beyond the top ten. Record only non-identifying outcomes. Test cancellation, deliberate count drift, nested lookalike lists and unavailable metadata. Make confirmation explicit before any write.

### GT-02 access decision

On 2026-12-16, [Valve's Steam Subscriber Agreement, section 4.C](https://store.steampowered.com/subscriber_agreement/) restricted automation. Permission for an in-app Replay downloader remains unresolved. [ReplayLink](../src/GameTierList.Infrastructure/ReplayLink.cs) accepts recognized HTTPS Steam Store Replay and year-in-review paths or `s.team/yYY/…` shares for an explicit browser launch. The browser handles navigation and sign-in. GameTierList does not fetch links, follow redirects, save URLs or use Steam credentials. The browser may keep history. Treat links and saved pages as private.

### Saved-page contract

[SavedReplayPage](../src/GameTierList.Infrastructure/SavedReplayPage.cs) reads up to 16 MiB of UTF-8. AngleSharp runs without scripts or resource loading, with a nesting limit of 128 and a 150,000 element budget. JSON depth is limited to 64 per decoded layer. The supported page has one inline `application/json` script with ID `valve-ssr-data` and route `/replay/:steamid/:year`. Decode its `renderContext.queryData` string and select exactly one `queries` entry with key `["YIR", "Get", …, year]`. Require successful query and service status and verify both the key year and `state.data.stats.year` against the user's choice. Only `state.data.stats.playtime_stats.game_summary` feeds the annual parser. The [field definitions](https://github.com/SteamDatabase/Protobufs/blob/master/webui/service_salefeature.proto) also distinguish the annual array from monthly records.

Cached queries for other years are skipped. Duplicate matches are ambiguous. A well-formed key for another year or a disagreement with the year in the selected statistics yields a year mismatch. Malformed keys, malformed year fields and generic service errors mean unsupported data. A visible password form or explicit access denial yields an access warning. Negative manual counts and out-of-range input years fail before reading.

### Annual count and review

[`ReplayHeadline`](../src/GameTierList.Infrastructure/ReplayHeadline.cs) requires one active English Steam Replay title with the selected year. The supported title is a `div`, `h1` or `h2` with literal text or a separate final year element. The next sibling must be a statistics block starting with the number and Games Played label. A number may be wrapped in one span. The reader excludes inactive markup, hidden attributes, common inline hiding styles and headings in navigation, footers or sidebars. It does not evaluate stylesheets, browser layout or scripts.

- A missing, ambiguous or unreadable headline cannot verify a count. A manual number can still be compared with the list. Even a match stays visibly unverified and blocks automatic acceptance.
- The headline counts regular entries only. If a manual entry conflicts with it, the warning shows the entered, headline and regular counts. Check the original year, correct the entry or resave the page. A different regular total requires review.
- Rows with incomplete flags stay visible and unclassified, even when demos and playtests are hidden. Review their classification explicitly before any future import. The preview has no project writer.

### Local evidence

One authorized 2026 English short link resolved through two checked Steam redirects to static HTML during development. A separate local read of the saved response confirmed the displayed regular count, all source positions, AppIDs, flags, sessions and playtime shares, including rows beyond ten. The temporary capture was removed. This verifies one static response. Browser-specific save transformations, other layouts and locales remain unverified.

### Follow-up compatibility and metadata

No authorized saved page remained locally for the follow-up. The revised headline selector has synthetic coverage only. No Replay was downloaded again.

| Case | Offline evidence | Remaining gap |
| --- | --- | --- |
| Earlier years | One synthetic page with 2025 and 2026 selects the requested annual list and matching count. Duplicate matches fail. | Earlier real page formats are unverified. |
| Localized counts | A Polish label leaves the English comparison unavailable. Manual values require review. | Automatic localized recognition is unsupported. |
| Browser saves | Synthetic HTML with and without companion resource references gives identical annual membership. | HTML-only and complete saves by actual browsers are unverified. A save without the embedded data is unsupported. |
| Flags and playtests | Omitted flags stay unknown. A playtest is separate from the regular count, including when both flags are true. | Real flag omission and Steam's count treatment of playtests across years remain unverified. |

[The synthetic coverage case](../tests/GameTierList.Infrastructure.Tests/SavedReplayPageTests.cs) joins normalized embedded candidates to five distinct annual AppIDs. Three have a nonblank title, two have a portrait reference and one has both. Duplicate records count once. Unrelated IDs and landscape art do not contribute. This checks the measurement method. **Real title and portrait coverage are both unknown.** The fixture does not establish a store record schema or image availability.

For a future authorized local comparison, use every unique annual AppID as the denominator, including demos, playtests and unknowns. Measure unambiguous title and portrait references separately. Record only aggregate counts. Preserve order and every annual row when either field is missing or conflicting. Show the Steam AppID today. Use an editable `Steam App <AppID>` fallback for missing titles and a retryable placeholder with a local cover option for missing or invalid artwork when those features ship. Preserve sessions, playtime share and optional device flags per year without treating absence as zero or false. Never retain the page or share link in project data.
