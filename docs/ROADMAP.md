# Roadmap

The first milestone is a board you can export from a real year of play. A person should be able to finish it even if some games have no store page or artwork. The order below is the proposed default. A request to change priorities takes precedence.

## Current position

| Work | State | Evidence |
| --- | --- | --- |
| Repository and design | Prepared | [Workflow](WORKFLOW.md), [source review](REUSE.md) and [Replay contract](REPLAY.md) |
| GT-01 | Complete | [Offline parser checks](WORKFLOW.md#build-and-test) passed 50 of 50 synthetic cases. |
| GT-02 | Implemented for saved HTML | [One authorized static page](REPLAY.md#local-evidence), [offscreen WPF checks](WORKFLOW.md#offscreen-preview) and 86 passing offline tests. Browser handoff only for links. |
| GT-03 | Next | Local collection and persistence. |
| GT-04 onward | Planned | Start from the preceding working milestone. |

## Basics first

| ID | User outcome | Implementation and acceptance |
| --- | --- | --- |
| GT-01 | Get an accurate year of games | Build the offline parser and tests in [the first task](REPLAY.md). Prove the exact ID sets, classification, source order and invalid-input behavior. |
| GT-02 | Preview a Replay | Extract from a user-saved page and evaluate direct link support, including short links. Show year, game count, optional demos and warnings in a minimal WPF window. Compare against an authorized reference locally. Closed access, layout changes, cancellation and count mismatches must leave the project untouched. |
| GT-03 | Save and curate a collection | Introduce local game IDs, per-year observations and SQLite v1. Include regular games by default. Allow search, bulk selection, reordering and title overrides. Reopen offline and compare the entire state. Test a failed write, retry, discard and undo/redo. |
| GT-04 | Recognize the games | Join available names and portrait assets by Steam AppID. Add bounded image checks, a local cover picker, cached 2:3 thumbnails and retryable placeholders. Test a missing game, malformed image, duplicate title and reverse completion order. Preserve selection and order. |
| GT-05 | Rank games | Create a board from included games in order. Offer S, A, B, C and D tiers, Unranked, custom tier names, colors and order, drag and keyboard moves. Test moves across wrapped rows, undo/redo, save failure, reopen and collection edits after ranking. |
| GT-06 | Export and run offline | Render a PNG from the saved board, optionally including Unranked. Verify order, long titles, missing art, high DPI and off-screen rows. Package a self-contained win-x64 build. Exercise the full flow on a clean Windows profile, then reopen, edit and export disconnected. |

**First usable release** — GT-01 through GT-06. Record which import paths were demonstrated. A saved-page build must describe that limitation if URL import is still outstanding. Packaging locally does not publish a release.

## After the basics, in priority order

| Order | Feature | What proves it works |
| --- | --- | --- |
| 1 · GT-07 | Multiple boards and reviewed refresh | Rank the same games differently for enjoyment, story, gameplay, graphics, soundtrack and disappointments. Preview collection changes and opt each board into updates separately. A refresh preserves manual edits, pinned artwork and existing placements. |
| 2 · GT-08 | Manual collections and game status | Add a game by Steam AppID or as a local entry. Track Backlog, Playing, Completed or Dropped with separate replaying and 100% indicators. Filter without changing the order. Reconcile a local entry with a store match only after review. |
| 3 · GT-09 | SteamGridDB artwork | Choose among alternative 2:3 grids, keep attribution and restore the original. A missing key, cancellation or late response leaves the chosen cover intact. |
| 4 · GT-10 | Multiple years and personal statistics | Combine years by AppID. Preserve sessions, playtime share, controller, VR and Deck use per year where supplied. Distinguish games played that year from games released that year. Show missing release dates as unknown. Never add percentages across years. |
| 5 · GT-11 | Project sharing and selected covers | Export a versioned project archive and an ordered cover folder with a manifest. Test a round trip, missing art, invalid paths and interrupted writes. Preview personal data before sharing. Omit credentials and raw source pages. |
| 6 · GT-12 | Game details and links | Add Steam Store and SteamDB links, descriptions, developers, genres, screenshots and optional PCGamingWiki information such as HDR, ultrawide and engine. Show source and retrieval date. A missing field stays unknown. |
| 7 · GT-13 | Full Steam library | Import the visible library as a separate collection. Explain visibility limits, support cancellation on large libraries and distinguish ownership from having played during a year. Never substitute this result for Replay. |
| 8 · GT-14 | Other stores and platforms | Evaluate GOG, Epic and IGDB one at a time. Show candidate matches and allow rejection. Two editions with the same title remain distinct unless deliberately linked. |

The order puts more uses for a single Replay first. Library and cross-store work adds authentication and matching decisions, so it comes after the local model has been exercised with multiple boards and years.

## Progress log

Append a short entry per finished task with the ID, implementation location, checks run, result, remaining limits and next task. Keep the table above current. Record a blocked source integration separately from the features that work offline.

### 2026-12-16 · GT-01

[ReplayParser](../src/GameTierList.Infrastructure/ReplayParser.cs) reads only the selected annual array. The [Core preview](../src/GameTierList.Core/Replay.cs) preserves order, flags and optional statistics. The [synthetic tests](../tests/GameTierList.Infrastructure.Tests/) verified regular IDs `[902, 17]`, demo `[45]` and playtest `[68]` in the small example, plus 12 regular games despite a misleading top ten and overlapping monthly rows.

Both focused groups passed (9 preview, 41 rejection). Locked restore passed, the build had zero warnings and errors, and the full offline suite passed 50 of 50 with no skips. GT-02 still needs saved-page extraction, an access assessment for links, a WPF preview and comparison with an authorized sample.

### 2026-12-16 · GT-02

[Desktop](../src/GameTierList.Desktop/) previews [saved annual data](../src/GameTierList.Infrastructure/SavedReplayPage.cs) with count warnings and optional demos and playtests. One authorized static page matched the independent comparison beyond the top ten. Focused page and link tests passed 35 of 35. The offscreen WPF case passed at normal and compact sizes. Locked restore and the single-worker rebuild passed with zero warnings and errors. The full offline suite passed 86 of 86 with no skips.

Direct downloads remain disabled under the [access decision](REPLAY.md#gt-02-access-decision). Browser save behavior and native dialog interaction still need a manual check. GT-03 adds explicit confirmation, local game identity and durable collection edits.
