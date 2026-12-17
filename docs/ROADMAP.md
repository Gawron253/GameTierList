# Roadmap

## Active conversion preview

Development moved to `gt-anime-base`. GT-06 on the earlier UI is paused. The previous branch `gt-05-boards` stays at `e1f5a400b043d024933024ef1b0f0ff5810b07ad`. Its existing ZIP from `7e38699` still hashes to `F68FCEF99C182761C4397D4B576AA1EF9F2E373D50EC1788D65B9DAB747AA5B1`. No project or settings migration is part of this preview.

| Step | Evidence |
| --- | --- |
| Source checkpoint | `eccbef2` contains 189 verified tracked inputs from AnimeTierlist main at `4c7bf58`. The unmodified copy built independently. See [reuse](REUSE.md#active-source). |
| Converted application | `a0233b7` starts with the original project shell, views, sessions and export code. Annual Replay and provider adapters use the GT-05 rules. [Picker](images/conversion-projects.png), [review](images/conversion-review.png), [collection](images/conversion-collection.png) and [board](images/conversion-board.png) are synthetic offscreen renders. |
| Local build | `fc3e07c` corrects the packaging script. Version 0.1.0-preview.1 is self-contained for Windows x64. All 267 unpacked files matched the ZIP. SHA-256 `E19125949D428C47EB5843C943824C87D9654FB0BE283DC88B40BB836A8E519E`. |
| Verification | Locked restore from the cache, single-worker rebuild, zero warnings or errors, 453 offline cases passed with no skips. All 13 desktop cases also passed against the packaged DLLs, including six game-flow cases. [Commands](WORKFLOW.md#conversion-checks). |

### What to try

Create a project, review a Replay, adjust inclusion and use optional details lookup. Try both collection views, the inspector, search and Games only. Create multiple boards, edit tiers, rank games, make board-only copies, undo and redo. Change collection details and review board updates. Export PNG, covers or a portable archive. Reopen offline.

### Remaining verification

- The conversion uses fresh local projects and its own archive format. Legacy file import, GT-05 table header sorting and the optional Steam installation scanner are outside this preview.
- No live requests, real keys, user captures or account data were used. Service access, data coverage across years and languages, and image rights remain uncertain. Missing details keep the original annual row.
- The converted suite includes session fault injection and storage round trips. It has no new process-kill campaign. Physical input, native dialogs, assistive technology and multi-monitor DPI need hands-on checks. Offscreen source comparisons do not prove complete interaction parity.
- Keep the next iteration on the converted application. Collect workflow feedback before resuming the old backlog.

## Earlier GT-05 implementation log

The remaining plan and milestone sequence describe the archived implementation. They are retained for evidence about the donor logic and previous builds.

The first release takes a year of play from Steam Replay to an exported tier board. A named project holds several collections and boards. GameTierList manages the files and saves edits automatically. Missing store pages or artwork must never block ranking.

## Position at GT-05

| Work | State | Evidence |
| --- | --- | --- |
| Repository and design | Prepared | [Workflow](WORKFLOW.md), [source review](REUSE.md) and [Replay contract](REPLAY.md) |
| GT-01 | Complete | Claude and Neon accepted the offline parser. All 50 tests passed at `91b9086`. |
| GT-02 | Saved HTML preview implemented | At `78fad8c`, 86 offline tests passed, including the offscreen WPF preview. One static English Replay was checked. |
| GT-02 follow-up | Implemented | [Annual count and year selection](#before-gt-03) passed 124 offline tests at `7a4ba6d`. Real metadata coverage remains unknown. |
| GT-02 link import | Implemented | [Import a public Replay](REPLAY.md#import-from-a-shared-link) or use a saved HTML file. The reader verified one English 2026 streamed headline. All 204 offline tests passed at `fdfa91a`. |
| GT-02 opening screen | Implemented | [Paste a link and choose Import games](../README.md#import-your-games). The app detects the year and checks it against the page. [All 206 offline tests passed](WORKFLOW.md#build-and-test). |
| GT-03 save and reopen | Accepted at `cb6e0da` | [Review, save and reopen one year offline](../README.md#save-and-reopen-a-collection). Independent verification passed all 241 offline tests. |
| GT-03 curation | Implemented locally at `a86b921` | [Find and arrange games](../README.md#find-and-arrange-games), review inclusion and save manual order. [All 260 offline cases passed](WORKFLOW.md#build-and-test). |
| GT-04 | Implemented locally at `f272187` | [Find names and covers](../README.md#find-names-and-covers) without a Steam install. All 433 offline tests passed. Live provider coverage remains unverified. |
| GT-04A | Implemented locally · 447 offline cases passed | [Named projects, multiple collections and autosave](#gt-04a-projects-and-autosave). Bring existing `.gamerank` files into a project without changing the originals. |
| GT-04B | Implemented locally · 450 offline cases passed | [Collection views and appearance](#gt-04b-collection-views-and-appearance) in the project workspace. |
| GT-04C | Experimental local build · 487 offline cases passed | [Get Steam names and covers without a key](#gt-04c-steam-covers-without-a-key). Live access and coverage remain unverified. |
| GT-05 | Implemented locally · 504 offline cases passed | [Rank games](../README.md#rank-your-games) on independent boards with custom tiers and autosave. |
| GT-06 | Next | Export a saved board as a PNG and verify on a clean Windows profile. |

The project workspace replaces the standalone file workflow. Existing Replay import, explicit online lookup, local options and the [compatibility limits](REPLAY.md#follow-up-compatibility-and-metadata) carry forward.

The owner authorizes [copying and adapting AnimeTierlist code and tests](REUSE.md#reuse-policy) across these milestones. Start with the working implementation where it fits, including complete components.

## GT-04A Projects and autosave

Follow [AnimeTierlist's project workflow](REUSE.md#project-workflow-reference). For example, open **My games**, create **Steam Replay 2025** and **Steam Replay 2026** in that project, then switch between them in the sidebar. After restarting offline, pick **My games** to continue. No collection filename is needed at any step.

1. **Start or resume.** Show **Open a project** with names and last saved times, **Create a project** with a name field, and a way to return to the project list. Manage a separate folder per project under `data/projects` beside the executable. If the location is read-only, let the user choose a writable data folder for the session. Prevent two writers from opening the same project.
2. **Create a collection.** Inside a project, **New collection** opens the familiar Replay link or saved HTML flow. Detect the link year, preview games and suggest a name. Keep the existing count and classification checks. **Create collection** commits the reviewed draft once. Cancelling leaves the project unchanged. A repeated year must never silently replace a collection.
3. **Organize the project.** Provide a collapsible sidebar with **Collections** and **Boards**, the active item, and actions to rename, reorder and delete with confirmation for deletion. Allow direct editing after reopening. Keep titles, inclusion, manual order and artwork independent across collections, even when two years share a Steam AppID. Keep play statistics on the source year.
4. **Save automatically.** Queue edits in order and commit them transactionally to the project's `project.sqlite`. Show Saving, Saved or Save failed for the relevant revision. Preserve undo/redo across navigation until project close. Pause dependent edits on failure and offer **Retry save** or **Discard unsaved changes**. Finish pending saves or resolve failures before closing or switching projects. A failed close keeps the project available. Never apply late lookup results to a different project or collection.
5. **Import existing work.** Offer **Import collection** for [standalone .gamerank versions 1–3](WORKFLOW.md#sqlite-v1). Read and validate the source without modifying it. Preview and confirm a new named collection, preserving annual facts, skipped entries, manual order, review decisions, names, overrides, covers and grid credits when present. Handle ID or name conflicts explicitly without overwriting existing work. Import failures and cancellation leave both sides unchanged. Whole-project archives are a separate GT-11 feature.

**Acceptance.** Use temporary projects and synthetic Replays. Restart offline and compare two collections with overlapping AppIDs and different edits. Check project isolation, sidebar order, undo/redo, a locked or read-only location, delayed and failed commits, retry, discard, close during save and an interrupted write. Import v1, v2 and v3 fixtures, including an edited copy, and verify source bytes stay identical. Show the normal create, edit and reopen flow at both supported window sizes without invoking a collection file picker. Keep keys, account identifiers, raw pages and share links out of project storage.

## GT-04B Collection views and appearance

Offer a poster grid alongside the existing sortable table, compact, standard and large cards, a details panel and light, dark and system theme options with high-contrast support. Keep the same collection, selection and edits when switching views. Preserve checkboxes, **Games only**, search, filters, scoped bulk actions, ordering, keyboard navigation and optional **Find names & covers**. Verify long lists, missing art, recycled cards, narrow layouts and theme switches. Opening a project must work offline.

## GT-04C Steam covers without a key

On a PC without Steam installed, open **Find names & covers** and select **Start lookup** to fill missing titles and official portrait covers. Make Steam the default choice when available. The Steam path should require no API key, account or sign-in.

1. **Keep lookup separate.** Use embedded names and saved artwork first. Show the provider and number of missing AppIDs before connecting. Importing, opening a project or switching collections must never start a lookup. Send only the required game IDs and request options. Keep Replay links, profiles, statistics and credentials private.
2. **Resolve by AppID.** Check [Steam Store Browse access and artwork limits](REUSE.md#steam-store-browse). Match each successful response to its requested AppID. Use returned portrait paths, including hashed paths. Prefer the larger valid portrait. Keep transfers and image decoding bounded, and preserve manual edits, order, inclusion and pinned covers even after late responses.
3. **Keep partial results useful.** Show missing names and covers separately. Keep every game, including delisted games, demos and playtests. Offer an explicit retry or another choice. SteamGridDB remains optional for missing or alternative artwork, Wikidata for names, and local files for offline use. Never switch providers silently.

**Acceptance.** Use fake HTTP with synthetic data to exercise multiple IDs, out-of-order results, missing fields, invalid paths or images, rate limits, cancellation and switching projects during lookup. Verify zero credential traffic on the Steam path. Reopen offline with permitted cached thumbnails and titles intact. Record any limits on access, caching and export separately from test results. If the endpoint is unavailable, report the gap and keep curation and ranking usable.

## Before GT-03

The 16 December 2026 review identified three tasks for the GT-02 follow-up. The [follow-up evidence](REPLAY.md#follow-up-compatibility-and-metadata) separates the verified synthetic behavior from the outstanding real-page checks.

1. **Verify the annual count.** A synthetic page with two games in the visible headline, one regular row and a hidden count of one produced an automatic match. Read only the selected year's headline. Ignore hidden, inactive and unrelated labels. When the headline is ambiguous or unreadable, require review. Keep a genuine mismatch visible even if a manual count is supplied. Add regression tests for false matches and false conflicts.
2. **Select the right Replay.** A hidden password field must not reject a valid page. Select one matching year and verify the year inside its data. Reject duplicate matches. Test sign-in, explicit denial, unsupported formats, wrong years and invalid manual counts separately. Cover cancellation after reading, non-seekable streams and the element limit.
3. **Check compatibility and game details.** Use synthetic fixtures and authorized local samples where available. Record results for earlier years, localized counts, browser HTML-only and complete saves, omitted flags and playtest counting. Mark unverified cases explicitly. Measure title and portrait coverage separately across annual AppIDs. Document a supported fallback for each gap before designing storage. Keep personal pages, identifiers and share links out of fixtures and reports.

## Basics first

| ID | User outcome | Implementation and acceptance |
| --- | --- | --- |
| GT-01 | Get an accurate year of games | Build the offline parser and tests in [the first task](REPLAY.md). Prove the exact ID sets, classification, source order and invalid-input behavior. |
| GT-02 | Preview a Replay | Accept a saved page or one explicitly requested public Replay link, including a short link. Show the same year, game count, optional demos and warnings in WPF for both paths. Compare against an authorized reference locally. Closed access, layout changes, cancellation and count mismatches must leave the project untouched. |
| GT-03 | Review and curate a collection | Confirm the initial import, resolve unknown flags and count disagreements, and include regular games by default. Support search, bulk selection, reordering and title overrides. Preserve the [standalone storage checks](#sqlite-v1-checks) for older files. |
| GT-04 | Recognize the games | Use exact annual AppIDs for embedded, online and local details. Basic provider lookup moved here from GT-09. Keep games with missing metadata using an editable title fallback and a retryable placeholder. Add bounded image checks, a local cover picker and cached 2:3 thumbnails. Test missing games, malformed images, duplicate titles and reverse download order without changing selection or order. |
| GT-04A | Manage projects | [Create, reopen and autosave projects](#gt-04a-projects-and-autosave) with multiple named collections and a read-only import path for older files. |
| GT-04B | Browse collections | [Switch between the poster grid and table](#gt-04b-collection-views-and-appearance) with shared editing controls and display preferences. |
| GT-04C | Find Steam artwork without setup | [Look up missing names and portrait covers by AppID](#gt-04c-steam-covers-without-a-key) without requiring SteamGridDB or an installed library. |
| GT-05 | Rank games | Create several named boards from one collection. Each starts with the included games in Unranked in manual order. Offer S, A, B, C and D tiers, custom names, colors, adding, removing and reordering tiers, drag and keyboard moves. Rename, reorder and delete boards in the sidebar. Verify two different rankings survive autosave, undo/redo, reopen and later collection edits independently. |
| GT-06 | Export and run offline | Render a PNG from the saved board, optionally including Unranked. Verify order, long titles, missing art, high DPI and off-screen rows. Package a self-contained win-x64 build. Exercise the full flow on a clean Windows profile, then reopen, edit and export disconnected. |

**First usable release** — GT-01 through GT-06, including GT-04A, GT-04B and GT-04C. Verify project creation, collection import, ranking, offline restart and PNG export in the same project. Record which import and lookup paths were demonstrated. Packaging locally does not publish a release.

### SQLite v1 checks

- Assign stable local game IDs. From the first saved year, retain source order, sessions, playtime share and available controller, VR and Steam Deck flags per game and year. Keep missing values distinct from zero or false. Exclude raw pages and share tokens.
- Reopen offline and compare field values and ordered entries. Equivalent previews can have different backing arrays. Test failed writes, retry, discard, undo and redo. Verify that Git tracks storage source files even if their folder is named `Data`.

## After the basics, in priority order

| Order | Feature | What proves it works |
| --- | --- | --- |
| 1 · GT-07 | Reviewed refresh | Preview additions, removals, renames and order changes. Opt each existing board into updates separately. A refresh preserves manual edits, pinned artwork and existing placements. |
| 2 · GT-08 | Manual collections and game status | Add a game by Steam AppID or as a local entry. Track Backlog, Playing, Completed or Dropped with separate replaying and 100% indicators. Filter without changing the order. Reconcile a local entry with a store match only after review. |
| 3 · GT-09 | Alternative SteamGridDB artwork | Extend the GT-04 lookup with a choice of 2:3 grids, retain attribution and restore the original. A missing key, cancellation or late response leaves the chosen cover intact. |
| 4 · GT-10 | Combined years and personal statistics | Combine existing yearly collections by AppID and display yearly observations without requiring reimport. Distinguish games played that year from games released that year. Show missing release dates as unknown. Never add percentages across years. |
| 5 · GT-11 | Project sharing and selected covers | Explicitly export a versioned whole-project archive or numbered covers with a manifest. Import an archive as a new project after validating it in staging. Keep this format distinct from older single-collection files. Test a round trip, missing art, invalid paths and interrupted writes. Preview personal data before sharing. Omit credentials and raw source pages. |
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

### 2026-12-16 · GT-02 follow-up

The original reader failed 13 of the first 49 focused cases, including the hidden-count reproduction. [ReplayHeadline](../src/GameTierList.Infrastructure/ReplayHeadline.cs) now scopes comparisons to a unique active title for the chosen year. [SavedReplayPage](../src/GameTierList.Infrastructure/SavedReplayPage.cs) distinguishes cached years, invalid inputs, access denial and unsupported data. Manual comparisons alone require review. Tests cover hidden sign-in fields, duplicate matches, non-seekable streams, size and element limits and cancellation at end of input.

[Focused checks](WORKFLOW.md#build-and-test) passed 9 preview, 41 rejection, 73 page and link cases and one offscreen WPF case. Locked restore and the single-worker rebuild succeeded with zero warnings and errors. The full offline suite passed 124 of 124 with no skips. The synthetic metadata check found titles for 3 of 5 annual IDs and portrait references for 2 of 5. No authorized local capture remained for fresh real-page measurements. Browser handoff is unchanged. GT-03 remains planned.

### 2026-12-16 · GT-02 public link import

The [project decision](REPLAY.md#import-from-a-shared-link) in `548b2f2` supersedes the earlier browser-only choice. [ReplayImporter](../src/GameTierList.Infrastructure/ReplayImporter.cs) requests one public page per explicit import with validated redirects, cancellation and bounded time and size. [Desktop](../src/GameTierList.Desktop/) reuses the saved-page preview and keeps browser launch and file selection explicit.

The 49 importer cases passed using fake HTTP. All four offscreen WPF cases passed, including duplicate clicks, cancellation, denial and equivalent link and file previews. Locked restore and the single-worker rebuild passed with zero warnings and errors. All 176 offline tests passed with no skips. No live import or browser interaction was tested. The applicability of Valve's automation terms remains uncertain. GT-03 has not started.

### 2026-12-16 · GT-02 streamed Games Played count

The public importer retrieved one authorized English Replay but missed its streamed annual headline. Four synthetic reader checks and the offscreen WPF status check reproduced the problem. [The updated reader](REPLAY.md#annual-count-and-review) matched the headline to the regular total on the same in-memory response with no manual count. The year, classifications, row contents and order stayed unchanged. No page was retained.

All 101 page and link checks, 49 fake HTTP cases and four offscreen WPF cases passed. Locked restore, single-worker rebuild and the full offline suite passed with 204 tests and zero skips. Earlier real years, other languages and browser-specific saves remain unverified.

### 2026-12-16 · GT-02 opening screen

The [opening screen](images/import.png) asks for one public link. A read-only label shows the detected year. Only the saved-file option asks for a year. The results view has a way back to edit the inputs. The [README](../README.md) shows both import paths and explains how to check the count.

Six offscreen WPF cases passed, including a link import with a blank file year and rejection of a 2026 response for a 2025 link. The checks used synthetic data at two window sizes. Locked restore, a single-worker rebuild and all 206 offline tests passed with no skips, warnings or errors. Native file selection and browser handoff were not exercised interactively.

### 2026-12-16 · GT-03 save and reopen

The clean base at `63b0bda` passed 206 tests. The first collection slice adds [review decisions](../src/GameTierList.Core/CollectionSnapshot.cs) and a [new-file SQLite v1 save](WORKFLOW.md#sqlite-v1). Regular games default to included. Unknown rows require decisions. A missing, mismatched or manual-only total requires an explicit review. Source flags, positions and yearly statistics remain independent of edited titles and ordered choices. Opening a collection needs only its local file. Edits save to a new copy with the same game IDs.

All 21 storage cases and 10 offscreen desktop cases passed, alongside the 200 existing parser, page and transport cases. The desktop checks used 904 × 530 and 1044 × 666 content areas and temporary files. They covered review, close and reopen, cancelled saves, errors, retry, discard, copying and going back. Locked restore and the single-worker rebuild passed with zero warnings or errors. All 231 offline tests passed without skips.

No live Replay, metadata request, interactive native dialog or process-interruption test was used for this slice. The [device field mapping](REPLAY.md#gt-03-annual-observations) has schema and synthetic evidence only. Real metadata coverage, earlier layouts, localized counts and browser save variants retain their [documented limits](REPLAY.md#follow-up-compatibility-and-metadata). Search, bulk edits, reordering and undo/redo followed in the curation slice.

### 2026-12-16 · GT-03 collection integrity

Review of `6acb919` found that opening WAL databases created extra files and saving a title with an unpaired surrogate silently changed the text. [SQLite v1](WORKFLOW.md#sqlite-v1) now accepts standalone rollback-format files only. Tests verify directory contents and unchanged bytes on normal reopen, rejection of unrelated and valid WAL databases, pending WAL data and existing companions. The editor identifies incomplete characters by row and disables saving until corrected. Multilingual text, combining marks and emoji round-trip exactly.

All 30 storage and 11 offscreen WPF checks passed. Locked restore and single-worker rebuild succeeded with zero warnings or errors. The full suite passed 241 of 241 with no skips. At that revision collection numbering still followed Replay source order.

Independent review accepted `cb6e0da` after rebuilding without warnings and rerunning the 30 storage, 11 WPF and full 241 offline cases with no skips. A separate 130-row check kept all 12 edits through scrolling, filtering and reopening. Both WAL cases left directory contents and bytes unchanged. Existing companions were untouched. Five malformed titles were rejected and a 200-unit title with combining text and emoji survived exactly.

### 2026-12-16 · GT-03 curation

Starting from the clean accepted `cb6e0da`, `f476028` and `cedf5fb` added a collection editor, scoped bulk actions, filtered moves, search, undo/redo and tests. The follow-up at `1b8bc60` and `a86b921` added reversible **Games only**, single-click checkboxes and Space, column filters, numeric sorts and the compact dark opening and review screens. The [desktop reference](REUSE.md#gt-03-desktop-reference) stays read-only and the build is independent.

A pending row needs an individual inclusion or skip decision. Games only affects the entire collection and leaves unresolved rows pending. Clearing it restores previous non-game selections by ID during review. Search and column filters narrow the editable group. A move swaps adjacent visible slots in manual order. A sort suspends moves and leaves that order intact. Saving records the current choices and manual order, including skipped rows. The saved view numbers included games consecutively. Replay source positions remain available in the number tooltip.

Direct checks passed 38 storage and editor cases and 22 offscreen WPF cases, including 11 curation cases. The 904 × 530 and 1044 × 666 renders include active sorts and filters, pending choices, hidden errors and retry. The 130-row tests exercised duplicate titles, virtualized rows, 12 Unicode edits, bulk scope, Games only, history and SQLite comparisons of ordered IDs, observations and choices. Both the locked restore and single-worker rebuild succeeded, with zero warnings and errors. The full offline suite passed 260 of 260 with no skips.

These checks used synthetic data, injected file paths and fake HTTP. Physical input, native dialogs, display scaling and a clean machine without an SDK remain unverified. The earlier real-page and metadata limits still apply. No new Steam or metadata requests were made. Automatic names, artwork and boards remain future work.

A separate local win-x64 test build from `a86b921` includes the .NET 10.0.15 desktop runtime. All 407 ZIP entries matched their source files by SHA-256. A self-contained test host using the packaged DLLs passed the 22 offscreen WPF cases. Both README screenshots matched the corresponding test renders byte for byte. This was a local test build only.

### 2026-12-16 · GT-04 game details

From the clean GT-03 tip `7311a77`, `ecd8f89` added [annual AppID joins and local Steam lookup](REPLAY.md#gt-04--game-details) and [v2 project storage](WORKFLOW.md#sqlite-v2-and-local-images). `5e4ad0c` added the picker, thumbnail display, cancellation and undoable edits. The existing public import still retrieves only one Replay. Reverse-order results are tested with synthetic records. That build read artwork locally.

A synthetic Replay containing four annual apps produced two unambiguous names and two eligible portrait references. These figures describe the test fixture only. Folder tests separately covered direct, legacy and hashed cache layouts, missing or corrupt images, conflicting names, duplicate titles, cancellation, retry, failed save and preservation of the old file. The editor keeps user overrides and skipped games. Tests compared IDs, choices, order and pixels on reopen after deleting the source files. A separate 130-row check followed the displayed pixels through scrolling and sorting.

Focused checks passed 46 infrastructure cases for storage, editing and metadata and 26 desktop cases, including four image cases. Both 904 × 530 and 1044 × 666 content areas were rendered offscreen. Locked restore and the single-worker rebuild succeeded with zero warnings and errors. The full offline suite passed 272 of 272 with zero skips. A separate self-contained Windows x64 test host passed all 26 desktop cases using the packaged DLLs. Both README renders matched by SHA-256, as did all 407 files in the local test ZIP. The previous GT-03 archive hash was unchanged.

No live Steam traffic, personal Replay, actual Steam library, physical input or native dialogs were used. Real Steam cache layouts and metadata coverage need verification. GT-03 can still open v1 files. Keep the original when saving a v2 copy. Boards were still pending at this checkpoint.

### 2026-12-16 · GT-04 online lookup

From `bc9d08d`, `f272187` adds [optional online details](REPLAY.md#optional-online-details). SteamGridDB supplies names and a portrait with a personal key. Wikidata supplies names without a key. Both work by AppID independently of installed games. Setup shows the scope before sending anything. The app keeps manual edits, selections and annual records intact, supports cancellation and partial retry, and saves [grid credit in v3](WORKFLOW.md#sqlite-v3-and-grid-credit). GT-05 tier boards remain next.

[Focused checks](WORKFLOW.md#build-and-test) passed 197 infrastructure and 36 WPF cases. Ten desktop cases cover the online flow including separate fake Replay and provider requests, generated PNG/JPEG decoding, late cancellation, partial results, undo, redo, save and offline reopen. Both 904 × 530 and 1044 × 666 layouts rendered offscreen. Locked restore and the single-worker rebuild passed with zero warnings and errors. The full offline suite passed 433 of 433 with no skips.

The separate self-contained Windows x64 test build at `f272187` passed all 36 desktop tests with the packaged DLLs. SHA-256 checks matched all three README renders and all 407 ZIP entries. The earlier GT-03 and GT-04 test archives kept their original hashes. The build remains local.

No personal Replay, actual provider requests, API keys, installed games or desktop interaction were used in these tests. Real responses, coverage, provider access and artwork permissions need separate verification. The local lookup remains available offline. GT-09 retains alternative grid selection.

### 2026-12-16 · Project workflow decision

The owner requested AnimeTierlist's project model. GT-04A and GT-04B now precede ranking. GT-05 includes multiple boards from the outset. GT-07 covers reviewed updates. This is a planning change. The last tested build at `f272187` still uses standalone files.

### 2026-12-16 · Steam artwork and code reuse

The owner requested a Steam lookup without a personal key before GT-05 and approved copying and adapting working AnimeTierlist components. GT-04C is planned. The GT-04 build at `f272187` still requires SteamGridDB for online covers.

### GT-04A verification

The project picker, sidebar, import confirmation and direct editor use [managed project storage](WORKFLOW.md#managed-projects). Verified distinct edits for two years sharing AppIDs, durable ordering, history across navigation, cancellation, read-only v1–v3 imports and copies, exclusive access, an unwritable root, recovery and overlapping close requests. Both supported layouts were rendered offscreen. All 447 tests passed. Tests used synthetic inputs and simulated transaction interruptions. Project archives and boards are still planned. Undo/redo covers game edits within each collection. Deletion uses explicit confirmation and is permanent.

### GT-04B verification

The GT-04A test build at `3068b5e` passed 42 packaged desktop tests. All 407 archive files matched the build. GT-04B adapts the [virtualized controls](REUSE.md#gt-04b-adapted-desktop-controls). The 130-game tests verify recycling, missing covers, keyboard movement, title editing, selection, sorted and filtered bulk changes, undo and offline reopen across both views at both sizes. Display options are session-only. [Verification limits](WORKFLOW.md#gt-04b-views) include physical keyboard and Windows theme transitions.

### GT-04C verification

The GT-04B package at `7e3e16e` passed 45 desktop cases and all 408 archived files matched. GT-04C defaults to Steam on explicit lookup, keeps previous options and shows unresolved fields separately. It validates templates, AppID, hashes, host, image type and dimensions. Tests cover partial replies, reordering, redirects, rate limits, credentials, project switch protection, cancellation and offline restart. [All 487 offline cases passed](WORKFLOW.md#gt-04c-steam-preview). Only public documentation and implementation reports informed this experimental path. No live endpoint, coverage, permission to cache or export rights were confirmed. Boards were still pending at this checkpoint.

The separate Windows x64 package built from `5012fa0` passed all 49 desktop tests with its packaged DLLs. All 408 ZIP entries and five README renders matched by SHA-256. The GT-04B and GT-04C packages contain the upstream MIT notice. Earlier test ZIP hashes were unchanged. The new archive SHA-256 is `A9F9CE875AA371A149A1807507DB23F73813F703CA1C0FDE6F5C6014C6DE4CC2`.

### GT-05 · Tier boards

Starting at `3c07ffe`, the [project upgrade and board checks](WORKFLOW.md#gt-05-tier-boards) verify multiple named rankings from one collection. Each board starts from included games in manual order and retains pinned titles, artwork and credit after the source changes. The sidebar supports rename, reorder and confirmed deletion. Rank with drag insertion, label clicks, digits or Ctrl+arrows. Customize, move and remove tiers. Move and tier history is independent per board. The project saves every revision and retains committed state through retry or discard.

The 17 focused storage and 18 desktop cases passed, followed by all 504 offline tests. Checked the synthetic board, tier editor and project navigation at 904 × 530 and 1044 × 666, plus a light theme at 1280 × 720. No live requests, personal data or desktop input. Physical drag behavior and display scaling still need hands-on verification. PNG export belongs to GT-06. Reviewed updates to existing boards remain GT-07.

The separate self-contained Windows x64 build from `7e38699` passed 57 desktop cases against the packaged DLLs with no skips. All 408 ZIP entries and all six README renders matched by SHA-256. The upstream MIT notice is present. The GT-04C ZIP still matches its recorded hash. GT-05 ZIP SHA-256 is `F68FCEF99C182761C4397D4B576AA1EF9F2E373D50EC1788D65B9DAB747AA5B1`.
