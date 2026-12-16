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
5. Add small synthetic fixtures and run the [checks](WORKFLOW.md). Update the guide, workflow and roadmap to reflect actual commands, test results and outstanding work. Leave GT-02 for the next task.

### Implemented parser boundary

Call [`ReplayParser.Parse(annualJson, gamesPlayed)`](../src/GameTierList.Infrastructure/ReplayParser.cs) with a decoded object and an optional independent nonnegative count. The [result](../src/GameTierList.Core/Replay.cs) is a `ReplayPreview` or a `ReplayFailure` with an error category and, for row validation errors, a zero-based source ordinal. A failure exposes no partial collection.

- Use exact JSON keys and integer numbers. The accepted year range is 1–9999. AppIDs are positive unsigned 32-bit integers. Sessions range from 0 to 2,147,483,647 and playtime share from 0 to 10,000. Duplicate object keys anywhere in the input count as malformed JSON. Repeated annual AppIDs fail even if their flags agree.
- Missing or null stats and flags stay unknown. If either flag is unknown the row goes in `Unknown`. With both flags known, playtest takes precedence. Titles and artwork are outside this model.
- A missing array produces `MissingSummary`. An empty array yields an empty preview. Only a nonempty preview with fully classified rows and a matching independent regular count can pass automatically. The comparison remains visible as `Match`, `Mismatch` or `Unavailable`. No project writes occur.

### Example test input

This is an invented, reduced object for the parser boundary. The outer HTML and the exact nesting in each supported page version need their own tests in GT-02.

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
