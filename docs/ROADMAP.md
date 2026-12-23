# GameTierList development plan

**Version 0.1.0 is the first public release.** It adds regional Steam covers, title tiles in PNG exports, partial cover exports and tighter limits on imported project archives.

Start from `main` and build [game/GameTierList.slnx](../game/GameTierList.slnx). The [root solution](../GameTierList.slnx) and [GT-05 history](history/ROADMAP.md) are preserved for reference. Its old “next” labels do not schedule work. Keep both data formats separate.

**Next priority** is the rest of [GT-16](#gt-16-release-verification): physical mouse and keyboard input, assistive technology, mixed scaling and a clean Windows profile. The [verification record](#verification-record) separates checked results from what remains.

## What the app does

| Area | Available today | Current limits |
| --- | --- | --- |
| Projects | Create and reopen named projects, switch collections and boards, change theme and density, undo across the project, autosave, retry or discard failed saves. | Only the current v4 format can be opened or imported. |
| Steam Replay | Detect the year from a link or set **File year** for HTML. Skip demos and playtests together. Save only checked games after reviewing the annual count and unresolved rows. | Checked with one real English 2026 Replay. Other years, languages and browser save modes are unverified. |
| Manual collections · GT-08 | Title-only games, confirmed AppIDs, scoped status and independent replaying and 100% flags. | Typed IDs are user-confirmed. Matching never uses titles. |
| Portraits · GT-09 | Preview local images and explicit online options, restore one original offline. | New online requests require missing art. |
| Combined years · GT-10 | Independent combined copies, year filter, per-source totals and game statistics. | Source changes require recombining. Steam release dates depend on a separate lookup. |
| Library files · GT-13 and GT-14 | Review Steam, GOG or Epic JSON, search by title or ID, omit entries and explicitly link matching editions. | File-based only. No account sync or IGDB integration. |
| Game information · GT-12 | Fixed AppID links, staged Steam overview and dated technical notes. | Browser screenshots only. Technical notes are personal. |
| Collections | Sort and filter in the grid or list. Use the displayed order for a new board or explicitly reorder Unranked on an existing board. | The board saves its order. Clear sorting and filters to drag collection entries manually. |
| Details · GT-04C implemented | Request missing names and portraits from experimental key-free Steam Store, names from Wikidata, or grids from SteamGridDB with a key. Local covers work offline. | Steam covered all 57 games in one live check. Gallery results depend on the selected provider. |
| Boards and updates · GT-07 corrected | Multiple independent rankings, editable tiers, keyboard and drag controls, numbered copies and pinned titles and covers. Same-year Replay review and board updates are separate. | Order and annual fact changes are reported separately. |
| PNG export · GT-06 complete | [Export PNG](GUIDE.md#export-and-back-up) writes a board image with or without Unranked. The inherited renderer fits portraits without stretching them. | Games without a cover need the title tile option. A damaged cover file blocks the export. |
| Project and cover exports · GT-11 complete | Export and import portable `.gamerankx` projects. Export numbered covers with a manifest. | Import creates a new project. Cover export asks before leaving out games without a cover and lists them in the manifest. |

## Development sequence

Follow the order below in [the converted app](REUSE.md#integration-map). The IDs retain their original meaning. [Optional improvements](#optional-improvements) and [release checks](#gt-16-release-verification) are separate.

| Order | Work | Acceptance check |
| --- | --- | --- |
| 1 · GT-07 complete | [Correct the Replay update count](#gt-07-replay-update-count) | A reorder alone reports zero changed statistics. Moving two games and changing one session count reports one. |
| 2 · GT-15 complete | [Restore column sorting and advanced filters](#gt-15-review-and-sort-games) | Sort sessions and playtime numerically, bulk edit filtered games and restore manual order without changing a board. |
| 3 · GT-04C offline complete | Validate the existing [Steam names and covers lookup](REPLAY.md#optional-online-details) | Record title and portrait coverage separately, including unresolved games. Use synthetic data and fake HTTP for automated tests. Keep live coverage unverified until separately authorized, non-identifying evidence is available. |
| 4 · GT-08 complete | Manual collections and game status | Introduce a stable local game identity and optional platform IDs before adding games without Steam. Plan a versioned upgrade for preview projects. Support Backlog, Playing, Completed, Dropped, replaying and 100% indicators. Confirm matches explicitly. |
| 5 · GT-09 complete | Alternate covers | Offer several 2:3 grids, source credit, replacement and restore. Keep SteamGridDB optional. Cancellation or an invalid key must leave the selected cover intact. |
| 6 · GT-10 complete | Combined years and personal statistics | Group by verified identity and retain each annual observation. Never add playtime percentages across years. Separate year played from release year. Keep unknowns visible. |
| 7 · GT-12 implemented | Rich game details and links | Start with explicit Steam Store, SteamDB and PCGamingWiki links. Evaluate descriptions, genres, developer, screenshots, HDR, ultrawide and engine with source and retrieval date. No SteamDB scraping. |
| 8 · GT-13 and GT-14 offline | Full Steam library, then other stores | Keep ownership separate from annual play and explain access limits. Evaluate GOG, Epic and IGDB individually. Preserve distinct editions and allow rejection of a match. |

## Preview 6 review follow-up

A second static Opus review identified a remaining draft-loss case. The [offscreen tests](../game/tests/GameTierList.Desktop.Tests/GameInfoTests.cs) reproduced it with both **No cover** and the missing-title filter. The editor now follows the game that opened it, even when the visible selection clears. Only Apply commits notes. Cancel leaves completed lookup results intact. Clearing filters restores the selected game. Repeat lookups distinguish staged results from saved details.

A [review test](../game/tests/GameTierList.Desktop.Tests/ReleaseChecks.cs) supplies a temporary null selection and verifies that the Replay type and rows survive. The specific navigation sequence causing a null in a live window remains unconfirmed. The test build retains the existing v4 project format in a separate directory.

## Preview 5 review follow-up

Claude Opus 5.5 reviewed the Preview 5 diff statically. The implementation and verification below followed that review. The reviewer did not run the new build.

- [Library review](../game/tests/GameTierList.Desktop.Tests/LibraryFlowTests.cs) linked one game and kept its same-title edition separate through actual scrolling, container recycling, filtering, archive transfer and restart. The suspected reset did not reproduce across 75 products at both widths for GOG and Epic. Temporary negative selection indexes are now ignored. The system file picker excludes chosen library files from Recent.
- The 20,000-row Steam case timed creation, status editing, saving and reopening. The original focused run spent 2,678 ms setting the final status. Removing per-row position searches and the session's repeated cover scans reduced the same operation to 43 ms in a focused rerun, plus 442 ms to finish saving and rendering. The full suite recorded 55 ms and 587 ms, respectively. Creation and rendering varied from 1.54 s in the focused rerun to 7.24 s in the full suite. SQLite still writes a full changed collection in the background. These are local observations using synthetic data.
- Incomplete Steam overviews accept an explicit retry and retain populated fields. [Provider cases](../game/tests/GameTierList.Infrastructure.Tests/SteamStoreTests.cs) reject provisional, abridged, custom, future and zero release dates. A completed cover lookup can coexist with pending notes. The details panel gets focus on opening and handles Escape and collection shortcuts. Combined years copy the newest notes and prefer a dated Steam overview, then the newest retrieval. Source rows remain independent.
- [Damaged-project checks](../game/tests/GameTierList.Desktop.Tests/ManualFlowTests.cs) cover malformed JSON, invalid information and a missing table. All returned to the picker and released the project lock. No attempt is made to repair damaged projects.

## GT-07 Replay update count

The [refresh comparison](../game/src/GameTierList.Core/Collections.cs) matches by AppID and ignores only source position when comparing annual facts. Three of six new regressions failed before the fix. All six now pass, including zero changes for a swap, one for a session change with either order, and unknown versus zero. The order indication remains separate.

All 23 focused core and six desktop flow cases passed. Cancelling preserved the exact project state. Applying preserved both ranked boards, including duplicate copies. No live Replay was used. GT-15 follows.

## GT-15 Review and sort games

**Preview 7.** In [Replay review](REPLAY.md#annual-count-and-review), unchecked games are omitted before project storage. The [Sort menu](../game/src/GameTierList.Desktop/Views/CollectionView.xaml) adds progress status and works on posters too. New boards start with visible included games in displayed order, with an option to add the other included games afterward in manual order. **Use collection order** on an existing board puts matches first after confirmation. The remaining cards keep their relative order. No changes to membership, numbered copies, ranked placements, titles or covers.

The [selection tests](../game/tests/GameTierList.Desktop.Tests/SelectionOrderTests.cs) cover manual collections, Replay updates, SQLite contents, adding filtered games at the end, ranked cards, copies, undo, redo and reopening. The [project flow](../game/tests/GameTierList.Desktop.Tests/GameFlowTests.cs) checks archive transfer and lookup requests. Locked restore and clean rebuild succeeded with zero warnings and errors. All 45 focused desktop cases, 29 transfer and session cases and 563 full offline cases passed. The focused cases are part of the full suite. Inspected synthetic views at 904 × 530 and 1240 × 820.

The [collection list](../game/src/GameTierList.Desktop/Views/CollectionView.xaml) sorts by title, AppID, inclusion, type, sessions or playtime. Click once for ascending, again for descending, then again to clear. Missing play values stay last. Equal values follow the manual order. Filters support inclusive ranges, comparisons, missing statistics and missing names. View state stays outside project history and storage.

All 21 [numeric filter cases](../game/tests/GameTierList.Core.Tests/NumericFilterTests.cs) and two [offscreen column flows](../game/tests/GameTierList.Desktop.Tests/ColumnTests.cs) passed. With 80 synthetic games, 37 matched the combined filters. The checks cover all six headers, 2 versus 10, duplicate names, missing values versus zero, scrolling, selection across views, manual edits, scoped exclusion, undo and redo. Offline reopen preserved the ordered entries, titles, cover and pinned board. Tested at 904 × 530 and 1240 × 820. Native input remains unverified. Next is GT-04C.

## GT-04C Steam lookup validation

All 184 focused provider cases passed. The [desktop integration case](../game/tests/GameTierList.Desktop.Tests/SteamLookupFlowTests.cs) also passed. Synthetic Steam responses filled two of four requested names and three of five requested portraits. Three games remained incomplete. A second explicit lookup requested only those AppIDs. Offline reopen verified image hashes, pixels, manual title, ordered identities and inclusion. [Fixture details](REPLAY.md#offline-steam-validation).

No real Steam requests, keys or personal samples. Live access, title and portrait coverage, and artwork permissions remain unverified. Keep live validation separate. The next planned feature is GT-08.

## GT-08 Manual collections and game progress

Preview 3 introduces schema and archive v2 under GameTierListDataV2. Local games get persistent GUIDs. Steam games have a deterministic GUID in a separate namespace and a confirmed or imported numeric AppID. A typed ID requires confirmation, does not contact Steam and cannot prove that a Steam listing exists. Duplicate AppIDs in a collection are rejected. Equal titles never merge. New manual observations have neither an annual row nor a year. Game status, replaying and 100% are independent collection choices for Replay and manual games.

[Manual flow tests](../game/tests/GameTierList.Desktop.Tests/ManualFlowTests.cs) exercise both window sizes, declined matches, duplicate names, ordering, status filters, undo/redo, separate choices for a shared AppID, board copies, archive transfer and offline reopen. Temporary older and newer SQLite versions were rejected without file changes. Checkpoint `8df72ac` passed 487 offline cases and 20 packaged desktop cases. All 267 files matched the checkpoint ZIP. Physical input and cross-version import are outside this preview. Next is GT-09.

## GT-09 Cover choices

The inspector opens a portrait picker. Missing covers with a Steam AppID can request a Steam Store portrait or up to three distinct SteamGridDB choices with an optional personal key. The picker uses the same validated paths, size and image checks as bulk lookup. File and online previews stay staged until **Use cover**. The first replacement keeps the original for offline restore. To request online art for a game already covered, explicitly confirm **Keep backup and clear**. One original per game is retained, including in archives. Further changes use project history. Boards keep their pins until a separate reviewed update.

[Picker checks](../game/tests/GameTierList.Desktop.Tests/GalleryTests.cs) exercise both sizes, invalid keys, cancellation, stale replies, local replacements, restore, undo, redo, archive and offline reopen. Fake provider checks exercise invalid and duplicate images, score order, a maximum of four file attempts, filtered rows and key isolation. No live art or API access. Next is GT-10.

## GT-10 Combined years

**New collection → Combine years** accepts two or more annual collections. Confirmation shows distinct AppIDs, shared games and inclusion. First appearance in sidebar and manual order wins. Games included by any source start included. The first available title and selected art are copied. The new collection gets independent progress and a frozen copy of every selected annual observation. Original collections and boards do not change.

Year totals cover all entries in each original collection, including excluded rows. Two collections from the same year remain two separate observations. A missing session count makes that source total unknown. The inspector shows each source’s playtime share and device flags separately. A year filter selects games played that year. The inspector shows a Steam release year only when the separate details lookup supplied one. Recombine to incorporate later source edits.

The [combined workflow](../game/tests/GameTierList.Desktop.Tests/YearTests.cs) uses three chosen sources, one omitted source, two overlapping years, repeated games, same-title distinct games and missing versus zero data. It checks cancel, undo, redo, original state, archive and offline reopen at both sizes. No live calls.

## GT-12 Game details and links

The [details panel](../game/src/GameTierList.Desktop/ViewModels/GameInformation.cs) opens fixed Steam Store, SteamDB and PCGamingWiki destinations only on click for a Steam game. A separate experimental lookup can stage the English short description, developer and Steam release date, showing the Steam source and UTC last-update date. Apply commits a single collection edit. Cancel discards it. Genres, engine, HDR and ultrawide use dated personal notes. Steam screenshots stay on the linked store page. No scraping or screenshot downloads.

The two [offscreen cases](../game/tests/GameTierList.Desktop.Tests/GameInfoTests.cs) passed at both sizes with fake HTTP, covering mismatched IDs, inert links, cancellation before applying, history, cached results and offline reopen. Schema and archive v4 are isolated from Preview 4. Browser launches and provider responses remain unverified live.

## GT-13 Steam library files

**New collection → Import library** reads saved [GetOwnedGames](https://partner.steamgames.com/doc/webapi/IPlayerService#GetOwnedGames) JSON offline. Direct account access would require a SteamID and a key. The file can only show what the caller could see, including any selection limits. No account queries, installation checks, lifetime play statistics or ownership assumptions about a year. A checkbox removes a game from the import. Existing AppIDs are shown for comparison. Every accepted library has its own choices, order and history.

[Parser tests](../game/tests/GameTierList.Infrastructure.Tests/LibraryFileTests.cs) passed 11 cases including malformed data, ambiguous IDs, cancellation and the 20,000-game and 16 MiB bounds. [Two desktop cases](../game/tests/GameTierList.Desktop.Tests/LibraryFlowTests.cs) checked 150 entries, search, hidden decisions, unchanged file and Replay, rejection, undo, redo and offline reopen. No real library was used.

## GT-14 Other stores and editions

[Provider evaluation](REUSE.md#library-provider-decisions) covers GOG, Epic and IGDB. The app reads user-prepared GOG product lists and Epic namespace plus catalog item lists. **File examples** shows the JSON format. No launcher access or native export compatibility is assumed. IGDB is metadata only and has no connector. Names suggest possible Steam matches within this project. The default keeps each edition separate. Choosing an AppID explicitly allows later lookups. The app refuses to collapse two editions onto one AppID in the same collection.

[Four offscreen tests](../game/tests/GameTierList.Desktop.Tests/LibraryFlowTests.cs) checked both stores and window sizes. They exercise the actual selectors, filtering away and restoring matches, rejection, duplicate links, original product IDs, board pins, archive import and offline restart. Seven additional malformed or unsupported file cases bring the [library parser group](../game/tests/GameTierList.Infrastructure.Tests/LibraryFileTests.cs) to 18. Real accounts and provider responses remain untested.

## Optional improvements

These ideas are unscheduled. They do not block the next feature or release.

- Display the provider-specific AppID count before lookup, including hidden and excluded games. Show missing titles and covers separately and offer a retry for gaps.
- Show old and new play values per game in the update preview.
- Preview which play history, excluded games and artwork will travel with a project archive.

## GT-16 Release verification

| Gate | Evidence | Outstanding |
| --- | --- | --- |
| End-to-end | [Two-window-size tests](../game/tests/GameTierList.Desktop.Tests/ReleaseChecks.cs) use both import paths, separate pending and count decisions, a local title and portrait, two independent boards sharing an AppID and fresh app services after close. | Clean Windows profile without an SDK, native launch and physical interactions. |
| Desktop | Offscreen WPF checks at 904 × 530 and 1240 × 820, a decision button automation name, stored theme choice, keyboard command routing and library scrolling. | Physical keyboard and mouse focus, assistive technology, mixed scaling, high contrast, native dialogs and drag after scrolling. |
| Recovery | [Two worker terminations](../game/tests/GameTierList.Infrastructure.Tests/RecoveryTests.cs) at an open transaction and after durable commit. The tests compare the expected revision twice, verify SQLite integrity, foreign keys, recorded assets and concurrent access. Session and desktop tests cover queued writes, close, retry and discard. | Machine power loss and physical disk faults untested. |
| Transfer | [16 transfer cases](../game/tests/GameTierList.Infrastructure.Tests/TransferTests.cs) and [12 export cases](../game/tests/GameTierList.Infrastructure.Tests/Exports/ExportTests.cs) include invalid paths, damaged and oversized archives, cancellation, collisions, exact assets, both PNG scopes, Unicode and copies. Empty manifest members now fail cleanly. The selected-cover manifest is v3 with source credit and optional grid ID. | Native dialogs and power loss during publication untested. |
| Compatibility | Synthetic files and fake HTTP only. Project and archive v4 retained. | Account access, real providers, service terms and artwork rights remain outside automated checks. |
| Packaging | See the [verification record](#verification-record) and [verification script](WORKFLOW.md#verify-a-committed-release). | The app is not code-signed. |

Before wider distribution, run the [release checklist](WORKFLOW.md#release-checks) on the candidate build. Record clean-profile, physical input, scaling, accessibility, save recovery and package checks. Publishing is a separate decision.

Include regression checks for the completed exports. Verify PNG output with and without Unranked, missing covers, long titles and copies. Compare the numbered covers and manifest, attribution and the full project after archive import. Test damaged and oversized archives, invalid paths, interrupted writes and destination collisions without changing original files.

**Outside the current plan.** Keep previous projects in their original apps. A read-only importer for GT-05 or standalone `.gamerank` files and the old Steam installation scanner are optional future decisions. Neither is required to use this preview. No anime migration, LiveChart or video integration.

## Verification record

| Step | Evidence |
| --- | --- |
| Live check · 0.1.0 | Owner-authorized, non-identifying results from one real 2026 Replay on 23 December 2026. Import took 3 HTTP requests. The 57 regular games matched the headline, and 7 demos started unchecked. The first lookup found 56 of 57 portraits. The gap was an edition Steam lists only in some countries, now covered by the regional lookup. A second run found 57 of 57 names and portraits. Board order, undo, both PNG scopes, cover export, archive round trip and reopening matched. Wikidata named 55 of 57. SteamGridDB was not tested. |
| Release · 0.1.0 | [Published](https://github.com/Gawron253/GameTierList/releases/tag/v0.1.0) on 23 December 2026 from `2b17468`. All 579 offline tests passed locally and in CI. All 267 packaged files matched the ZIP, and all 56 desktop tests passed against the packaged files. SHA-256 `AA00CE1348EAADFB632CF33AD72C562D821AFC9E797896855DA7FC4A64D8998E`. The public download has the same hash, and a fresh public clone builds without warnings. |
| Native check · 0.1.0 | The extracted Windows x64 build ran without a .NET installation on its path. Create project, import, lookup (57 of 57), Create board, ranking five games with keys 1 to 5, undo, redo, PNG export through the Windows Save dialog, close and reopen all worked, and the five ranks were kept. The first import in a new copy is slower. Its first connection usually opened after 3 to 13 seconds, against about 1 second in repeat runs. Two newly built versions took more than 30 seconds on their first launch. Windows holds the connection, most likely for a security check. The deadline is now 60 seconds, and the timeout message suggests trying again. This was not a clean Windows profile, and dragging with a mouse was not tested. |
| Astra review · 0.1.0 | GPT-6.3 Astra read the source before release. It found no exploitable path traversal, redirect escape, process launch or key disclosure. It asked for memory limits on imported archives. The importer now bounds the ZIP directory before loading it, caps every SQLite value at 4 MiB and total rows at 2 million, and rejects empty annual records. |
| Preview 7 · `f417971` | [Checked games](images/preview7-review-1240.png), [filtered board selection](images/preview7-board-source-904.png) and [Unranked](images/preview7-board-1240.png). All seven updated README screenshots matched across the focused, full and packaged runs. All 563 offline tests passed. |
| Package · Preview 7 | ZIP SHA-256 `A0E538681C6A5C6919A682C8224E3FE3E4AD3CAE139316DD3E84173A6CC1A8E0`. Verified all 267 files and 52/52 packaged desktop tests. Preview 6.1 ZIP hash remained unchanged. |
| Preview 6.1 · `84b4eb2` | [Missing cover](images/preview61-after-lookup-cover-904.png) and [missing title](images/preview61-after-lookup-name-1240.png) after a lookup. Both packaged renders matched the full-suite images. All 10 focused checks passed. After two full runs encountered a Windows file lock during thumbnail cleanup, `2f012e4` isolated the worker tests from parallel file decoding. The precise lock owner was unconfirmed. All 467 infrastructure cases passed three consecutive runs, then the locked single-worker rebuild had zero warnings or errors and 559/559 offline cases passed. |
| Package · Preview 6.1 | ZIP SHA-256 `EEEE1C7B0DF946D07988F1C28263E050E05F8286E68935690B4010FAC7D33DDB`. Verified all 267 files and 48/48 packaged desktop tests. Preview 6 ZIP hash remained unchanged. |
| Preview 6 · `c35f0c8` | [Replay search](images/preview6-review-1240.png), [undecided games](images/preview6-review-decisions-904.png) and [20,000 games](images/preview6-limit-games-904.png). Added title and AppID search, type filtering and Alt+D for unresolved rows. Hidden choices survive and a count warning requires separate review. |
| Verification · Preview 6 | GT-16 recovery and transfers `869d5b7`, performance and failed opens `5c6f906`, game information `4bcc1e5`, review and desktop checks `fe894e9`. Locked restore, single-worker rebuild, zero warnings or errors, 556/556 tests passed with no skips. [Remaining gates](#gt-16-release-verification) include hands-on and compatibility checks. |
| Package · Preview 6 | The verifier originally mistook the SQLite runtime library for a database. `c35f0c8` corrected the extension check. ZIP SHA-256 `8672EC484A15763FCDADEAFE2C0BD6A9B78240F5B219CED58FBCE00C7FC1C3D1`. All 267 files matched, guide and notices checked, 45/45 packaged desktop cases passed, five synthetic screenshots matched the full suite. Packaged 20,000-game creation and rendering took 3,399 ms, the last status change 16 ms, saving and rendering the change another 574 ms and reopening 669 ms. Preview 4 and 5 ZIP hashes unchanged. |
| Preview 5 · `ee3bfcd` | [New collection](images/preview5-import-904.png), [game details](images/preview5-game-info-904.png), [Steam library](images/preview5-steam-library-904.png), [GOG](images/preview5-GOG-matches-1240.png) and [Epic](images/preview5-Epic-matches-904.png). All five packaged images matched the offscreen suite by SHA-256. |
| Verification · Preview 5 | GT-12 `dc60661`, GT-13 `a01187a`, GT-14 `ee3bfcd`. The first full run had a temporary settings cleanup race in the year test. `32882e4` disposes app services before deleting fixtures. Desktop 36/36, locked restore, single-worker rebuild with zero warnings or errors, 522/522 offline tests and packaged desktop 36/36 passed with no skips. |
| Package · Preview 5 | Windows x64 ZIP SHA-256 `3C9F0CD93D927CFE87DBE8F2CCEDFC3A082D3A57FE8ACBBEF64D0FFE3CDC42B7`. All 267 archive files matched the unpacked build. Preview 4 ZIP hash unchanged. The packaged parser read synthetic Steam, GOG and Epic files with 150, 5 and 5 games respectively. No live services, user projects, native dialogs or physical input tested. |
| GT-10 · `7f92180` | [Year selection](images/preview4-choose-years-904.png) and [personal statistics](images/preview4-year-stats-1240.png). The two focused year flows, 23 core board/refresh checks, 35 storage/asset/export checks and 27 desktop cases passed. The [full locked rebuild](WORKFLOW.md#conversion-checks) had zero warnings and errors. All 495 offline cases passed with no skips. |
| Preview 4 · `7f92180` | ZIP SHA-256 `FE388D996EDC927A53D04C9CBB4D22B4831114F28E869350A985EF1A554E363F`. All 267 files matched the unpacked build. All 27 packaged desktop tests passed. Four synthetic renders including [manual games](images/preview4-manual-games-1240.png) and [cover choices](images/preview4-cover-choices-904.png) matched full-suite hashes. Earlier checkpoint and release ZIP hashes stayed unchanged. Live services and physical input remain untested. |
| GT-08 follow-up · `563b3b3` | Verified the SQLite version header before first close, a title-only cover export manifest and backup recovery without a board pin. |
| GT-08 · `8df72ac` | [Manual games and progress](#gt-08-manual-collections-and-game-progress). Preview 3 checkpoint ZIP SHA-256 `A16BF1919CB22A7792E63A15DD802123FEB518A05481240388A9DA8CC6F3D12D`. |
| GT-09 · `fb00741` | [Cover choice and restore](#gt-09-cover-choices). 148 provider checks and 23 desktop checks passed with no skips. |
| GT-04C · `58c5c60` | [Synthetic Steam lookup](#gt-04c-steam-lookup-validation) and Windows x64 preview 0.1.0-preview.2. Locked cached restore and single-worker rebuild succeeded with zero warnings and errors. All 483 offline tests and all 16 desktop cases against packaged DLLs passed with no skips. |
| Preview 2 package | All 267 ZIP files matched the new folder by SHA-256. ZIP hash `27435960F105AE31D0A21DB8421F4895BFB6C80F8FDDC8F473EB75C701BC092F`. The two earlier ZIP hashes below were unchanged. [Sorting](images/preview2-sorting-1240.png), [filtering](images/preview2-filtering-1240.png) and [narrow view](images/preview2-filtering-904.png) matched the full-suite renders. |
| GT-15 · `f50edb2` | [Six sortable columns and combined filters](#gt-15-review-and-sort-games) passed both long-list layouts. |
| GT-07 · `8036e38` | Matched facts by AppID. Three failing reproductions corrected. [Results](#gt-07-replay-update-count). |
| Source checkpoint | `eccbef2` contains 189 verified tracked inputs from AnimeTierlist main at `4c7bf58`. The unmodified copy built independently. See [reuse](REUSE.md#active-source). |
| Converted application | `a0233b7` starts with the original project shell, views, sessions and export code. Annual Replay and provider adapters use the GT-05 rules. [Picker](images/conversion-projects.png), [review](images/conversion-review.png), [collection](images/conversion-collection.png) and [board](images/conversion-board.png) are synthetic offscreen renders. |
| Local build | `fc3e07c` corrects the packaging script. Version 0.1.0-preview.1 is self-contained for Windows x64. All 267 unpacked files matched the ZIP. SHA-256 `E19125949D428C47EB5843C943824C87D9654FB0BE283DC88B40BB836A8E519E`. |
| Verification | Locked restore from the cache, single-worker rebuild, zero warnings or errors, 453 offline cases passed with no skips. All 13 desktop cases also passed against the packaged DLLs, including six game-flow cases. [Commands](WORKFLOW.md#conversion-checks). |

**Independent check on 17 December 2026.** At `8a9b271`, all 189 checkpoint files matched AnimeTierlist by path and Git blob. The cached locked restore and clean rebuild succeeded with zero warnings and errors. The six focused game-flow cases and all 453 offline cases passed with no skips. All four guide images matched fresh offscreen renders. All 267 ZIP entries matched their unpacked files and both package hashes matched their records. The packaged desktop test run above is the developer's result.

**Priority review at `8a1d382`.** The [PNG exporter](../game/src/GameTierList.Infrastructure/Exports/BoardPngExporter.cs) retains AnimeTierlist's rendering and missing-cover rules. All 10 [export tests](../game/tests/GameTierList.Infrastructure.Tests/Exports/ExportTests.cs), six [game-flow tests](../game/tests/GameTierList.Desktop.Tests/GameFlowTests.cs) and the full 453-case offline suite passed. A separate two-game check reproduced the GT-07 count bug.

The frozen GT-05 branch remains at `e1f5a40` with package `7e38699` and ZIP SHA-256 `F68FCEF99C182761C4397D4B576AA1EF9F2E373D50EC1788D65B9DAB747AA5B1`. No live services, private Replay, physical input or clean-machine test were used for this check.

Update the affected row with the commit, test evidence, limits and next task after each change. Keep [historical milestones](history/ROADMAP.md) frozen.
