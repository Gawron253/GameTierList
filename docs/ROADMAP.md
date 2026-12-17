# GameTierList development plan

**Next up is GT-07 — fix the Replay update count.** Reordering games can make the review report changes to play statistics that stayed the same. After that fix, restore sortable columns and numeric filters, then verify Steam lookup coverage.

The active Windows preview is **0.1.0-preview.1** on `gt-anime-base`. Build [game/GameTierList.slnx](../game/GameTierList.slnx). The [root solution](../GameTierList.slnx) and [GT-05 history](history/ROADMAP.md) are preserved for reference. Its old “next” labels do not schedule work. Keep both data formats separate.

## What the preview already does

| Area | Available today | Current limits |
| --- | --- | --- |
| Projects | Create and reopen named projects, switch collections and boards, change theme and density, undo across the project, autosave, retry or discard failed saves. | The preview uses its own project format. |
| Steam Replay | A link supplies its year. Saved HTML uses **File year**. Review annual rows, totals, classifications and individual checkboxes before creating a collection. | Coverage across years, languages and browser save modes is unverified. |
| Collections | Grid and list, inspector, title edits, manual order, search, inclusion, cover and device filters, bulk actions and **Games only**. | The list lacks sortable columns and numeric filters. |
| Details · GT-04C implemented | Request missing names and portraits from experimental key-free Steam Store, names from Wikidata, or grids from SteamGridDB with a key. Local covers work offline. | Live Steam coverage is unverified. There is no gallery of alternatives yet. |
| Boards and updates · GT-07 implemented with a known bug | Multiple independent rankings, editable tiers, keyboard and drag controls, numbered copies and pinned titles and covers. Same-year Replay review and board updates are separate. | A change of source position can inflate the reported statistics count. |
| PNG export · GT-06 complete | [Export PNG](../README.md#export-and-back-up) writes a board image with or without Unranked. The inherited renderer fits portraits without stretching them. | As in AnimeTierlist, every game included in the image needs a usable cover. |
| Project and cover exports · GT-11 complete | Export and import portable `.gamerankx` projects. Export numbered covers with a manifest. | Import creates a new project. Cover export requires all included images. |

## Next development sequence

Follow the order below in [the converted app](REUSE.md#integration-map). The IDs retain their original meaning. [Optional improvements](#optional-improvements) and [release checks](#gt-16-release-verification) are separate.

| Order | Work | Acceptance check |
| --- | --- | --- |
| 1 · GT-07 | [Correct the Replay update count](#gt-07-replay-update-count) | A reorder alone reports zero changed statistics. Moving two games and changing one session count reports one. |
| 2 · GT-15 | [Restore column sorting and advanced filters](#gt-15-review-and-sort-games) | Sort sessions and playtime numerically, bulk edit filtered games and restore manual order without changing a board. |
| 3 · GT-04C | Validate the existing [Steam names and covers lookup](REPLAY.md#optional-online-details) | Record title and portrait coverage separately, including unresolved games. Use synthetic data and fake HTTP for automated tests. Keep live coverage unverified until separately authorized, non-identifying evidence is available. |
| 4 · GT-08 | Manual collections and game status | Introduce a stable local game identity and optional platform IDs before adding games without Steam. Plan a versioned upgrade for preview projects. Support Backlog, Playing, Completed, Dropped, replaying and 100% indicators. Confirm matches explicitly. |
| 5 · GT-09 | Alternate covers | Offer several 2:3 grids, source credit, replacement and restore. Keep SteamGridDB optional. Cancellation or an invalid key must leave the selected cover intact. |
| 6 · GT-10 | Combined years and personal statistics | Group by verified identity and retain each annual observation. Never add playtime percentages across years. Separate year played from release year. Keep unknowns visible. |
| 7 · GT-12 | Rich game details and links | Start with explicit Steam Store, SteamDB and PCGamingWiki links. Evaluate descriptions, genres, developer, screenshots, HDR, ultrawide and engine with source and retrieval date. No SteamDB scraping. |
| 8 · GT-13 then GT-14 | Full Steam library, then other stores | Keep ownership separate from annual play and explain access limits. Evaluate GOG, Epic and IGDB individually. Preserve distinct editions and allow rejection of a match. |

## GT-07 Replay update count

The [refresh comparison](../game/src/GameTierList.Core/Collections.cs) compares the entire [ReplayGame record](../game/src/GameTierList.Core/Replay.cs), which includes `SourceOrdinal`. In the [two-game reproduction](REUSE.md#gt-05-behavior-to-integrate), swapping the rows reported two changed statistics even when every play value was identical.

Compare matching AppIDs independently of source position. Keep the order change visible in the review. Add regression cases for unchanged rows, a pure reorder, a session change with and without a reorder, and missing versus zero values. Verify that cancelling changes nothing and accepting a collection update leaves board pins and placements intact.

## GT-15 Review and sort games

The [collection list](../game/src/GameTierList.Desktop/Views/CollectionView.xaml) has fixed headers and combines play data under the title. Search, type and device filters, checkboxes, **Games only**, **Include shown** and **Exclude shown** already work in a collection. Preserve them.

1. In list view, expose sortable title, AppID, inclusion, type, sessions and playtime share. Provide column filters including ranges and missing values.
2. Keep sorting separate from manual order. Prevent ambiguous drag reordering while sorted or filtered. Clearing filters and sorting must restore the exact manual sequence.
3. Keep the same selection, title overrides and covers across grid and list views. Bulk actions scoped to visible games must leave hidden games untouched.

**Test before handoff.** Use synthetic games with duplicate titles, missing names, zero and unknown statistics, mixed types and more rows than fit on screen. Check numeric order with 2 and 10, undo, redo, restart and unchanged board pins. Compare narrow and wide layouts. Start with the [existing curation code and checks](REUSE.md#gt-05-behavior-to-integrate).

## Optional improvements

These ideas are unscheduled. They do not block the next feature or release.

- Allow a title placeholder in a PNG when artwork is missing. Keep strict cover validation as the default.
- Display the provider-specific AppID count before lookup, including hidden and excluded games. Show missing titles and covers separately and offer a retry for gaps.
- Add search, type filtering and a shortcut to undecided entries in the initial Replay review. Keep unresolved counts visible and require explicit decisions.
- Show old and new play values per game in the update preview.
- Preview which play history, excluded games and artwork will travel with a project archive.

## GT-16 Release verification

Before wider distribution, run the [release checklist](WORKFLOW.md#release-checks) on the candidate build. Record clean-profile, physical input, scaling, accessibility, save recovery and package checks. Publishing is a separate decision.

Include regression checks for the completed exports. Verify PNG output with and without Unranked, missing covers, long titles and copies. Compare the numbered covers and manifest, attribution and the full project after archive import. Test damaged and oversized archives, invalid paths, interrupted writes and destination collisions without changing original files.

**Outside the current plan.** Keep previous projects in their original apps. A read-only importer for GT-05 or standalone `.gamerank` files and the old Steam installation scanner are optional future decisions. Neither is required to use this preview. No anime migration, LiveChart or video integration.

## Verification record

| Step | Evidence |
| --- | --- |
| Source checkpoint | `eccbef2` contains 189 verified tracked inputs from AnimeTierlist main at `4c7bf58`. The unmodified copy built independently. See [reuse](REUSE.md#active-source). |
| Converted application | `a0233b7` starts with the original project shell, views, sessions and export code. Annual Replay and provider adapters use the GT-05 rules. [Picker](images/conversion-projects.png), [review](images/conversion-review.png), [collection](images/conversion-collection.png) and [board](images/conversion-board.png) are synthetic offscreen renders. |
| Local build | `fc3e07c` corrects the packaging script. Version 0.1.0-preview.1 is self-contained for Windows x64. All 267 unpacked files matched the ZIP. SHA-256 `E19125949D428C47EB5843C943824C87D9654FB0BE283DC88B40BB836A8E519E`. |
| Verification | Locked restore from the cache, single-worker rebuild, zero warnings or errors, 453 offline cases passed with no skips. All 13 desktop cases also passed against the packaged DLLs, including six game-flow cases. [Commands](WORKFLOW.md#conversion-checks). |

**Independent check on 17 December 2026.** At `8a9b271`, all 189 checkpoint files matched AnimeTierlist by path and Git blob. The cached locked restore and clean rebuild succeeded with zero warnings and errors. The six focused game-flow cases and all 453 offline cases passed with no skips. All four guide images matched fresh offscreen renders. All 267 ZIP entries matched their unpacked files and both package hashes matched their records. The packaged desktop test run above is the developer's result.

**Priority review at `8a1d382`.** The [PNG exporter](../game/src/GameTierList.Infrastructure/Exports/BoardPngExporter.cs) retains AnimeTierlist's rendering and missing-cover rules. All 10 [export tests](../game/tests/GameTierList.Infrastructure.Tests/Exports/ExportTests.cs), six [game-flow tests](../game/tests/GameTierList.Desktop.Tests/GameFlowTests.cs) and the full 453-case offline suite passed. A separate two-game check reproduced the GT-07 count bug.

The frozen GT-05 branch remains at `e1f5a40` with package `7e38699` and ZIP SHA-256 `F68FCEF99C182761C4397D4B576AA1EF9F2E373D50EC1788D65B9DAB747AA5B1`. No live services, private Replay, physical input or clean-machine test were used for this check.

Update the affected row with the commit, test evidence, limits and next task after each change. Keep [historical milestones](history/ROADMAP.md) frozen.
