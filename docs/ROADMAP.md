# GameTierList development plan

**Next up is GT-15 — review and sort large game lists.** Keep the AnimeTierlist workflow. A player should be able to paste a link, recognize the games, narrow the list, rank them and export the result even when a provider has gaps.

The active Windows preview is **0.1.0-preview.1** on `gt-anime-base`. Build [game/GameTierList.slnx](../game/GameTierList.slnx). The [root solution](../GameTierList.slnx) and [GT-05 history](history/ROADMAP.md) are preserved for reference. Its old “next” labels do not schedule work. Keep both data formats separate.

## What the preview already does

| Area | Available today | Remaining work |
| --- | --- | --- |
| Projects | Create and reopen named projects, switch collections and boards, change theme and density, undo across the project, autosave, retry or discard failed saves. | Verify recovery under interruption and test an isolated Windows profile. |
| Steam Replay | A link supplies its year. Saved HTML uses **File year**. Annual rows, totals, classifications and individual checkboxes are reviewed before creating a collection. | Easier review of large lists. Cross-year, language and browser coverage is unverified. |
| Collections | Grid and list, inspector, title edits, manual order, search, inclusion, cover and device filters, bulk actions and **Games only**. | Restore sortable columns and numeric filters from GT-05. Make whole-collection actions clear when filters are active. |
| Details | A collection can request missing names and portraits from experimental key-free Steam Store, names from Wikidata, or grids from SteamGridDB with a key. Local covers work offline. | Show the exact scope before lookup, make partial results actionable and validate live coverage separately. No gallery of alternatives yet. |
| Boards | Multiple independent rankings, editable tiers, keyboard and drag controls, numbered copies and pinned titles and covers. | Test physical input and scaling. Check the update flow with copies and multiple boards. |
| Updates and export | Same-year Replay review, separate board updates, PNG with optional Unranked, numbered covers with a manifest and portable project archives. | A missing in-scope portrait blocks PNG and cover export. Verify refresh edge cases, archive integrity and recovery. |

## Next development sequence

Follow the order in this table. GT-15 and GT-16 are new tasks. Earlier IDs keep their original meaning and cover the remaining work in [the converted app](REUSE.md#integration-map).

| Order | Work | Acceptance check |
| --- | --- | --- |
| 1 · GT-15 | [Review and sort games](#gt-15-review-and-sort-games) | Use the same selection in both views. Sort sessions or playtime numerically, bulk edit the filtered games and restore manual order without changing a board. |
| 2 · GT-04C follow-up | Improve **Find names & covers**. Show provider, distinct AppID count, missing names and covers, including how many hidden or excluded games are in scope. Give a clear way to retry gaps. | Use fake, out-of-order results with delays, partial failures and manual edits. No request on open or import. No key required for Steam. Cancel, switch projects and reopen offline without losing edits or leaking results. |
| 3 · GT-06 | Finish PNG export for incomplete collections. Offer an explicit title placeholder for missing or damaged covers alongside the existing strict option. Check 2:3 portraits in the inherited 120 × 170 layout. | Export a mixed board offline with long titles, copies, wrapped rows and both Unranked choices. Verify pixels, output bounds, no dropped games and no replacement of a previous file on failure. Keep the actual cover export strict. |
| 4 · GT-07 | Finish reviewed updates. Fix the [reproduced change-count issue](REUSE.md#gt-05-behavior-to-integrate). Show which games changed and their old and new values. | Reorder alone must not count as changed play. Exercise missing and returning games, a new demo, manual order, overrides, pinned art, two boards and copies. Cancel, accept, undo, save and reopen. Only the board explicitly updated may change. |
| 5 · GT-11 | Harden the existing project and cover exports. Preview which play history, excluded games and artwork will travel with a project. Check cover attribution and the numbered manifest. | Compare the full project after import into a new folder. Reject damaged, oversized and invalid-path archives. Exercise interrupted writes and a destination collision without changing the source or installing a partial project. |
| 6 · GT-16 | Qualify the converted build for wider testing using the [verification checklist](WORKFLOW.md#release-checks). | Record the exact build, working paths, unresolved service limits, clean-profile and accessibility results, recovery checks and package hashes. Publishing is a separate decision. |

## GT-15 Review and sort games

**Start here.** The current [review](../game/src/GameTierList.Desktop/Views/AcquisitionView.xaml) presents annual rows in source order. The [collection list](../game/src/GameTierList.Desktop/Views/CollectionView.xaml) has fixed headers and combines play data under the title. Filtering by type or device already works after collection creation. A list of unnamed AppIDs makes the initial decisions difficult.

1. Keep the main action focused on the link. Explain that **File year** is for HTML only. Show how to fill missing titles from the collection and allow the user to continue with placeholders. Keep lookup explicit.
2. In review, offer search, type filtering and a way to jump to undecided entries. Keep simple checkboxes. **Games only** may skip known demos and playtests. Unclassified entries still need an explicit decision. Count acknowledgement stays independent. Show unresolved counts even if filtered out.
3. In list view, expose sortable title, AppID, inclusion, type, sessions and playtime share. Provide column filters including ranges and missing values. Use the existing grid and inspector. Keep view sorting separate from manual order and prevent ambiguous drag reordering while sorted or filtered.
4. Distinguish **Include shown** and **Exclude shown** from actions affecting the whole collection. Preserve selection, title and cover overrides across views. Clearing filters and sorting must restore the exact manual sequence.

**Test before handoff.** Use synthetic games with duplicate titles, missing names, zero and unknown statistics, mixed types and more rows than fit on screen. Check numeric order with 2 and 10, hidden pending decisions, undo, redo, restart and unchanged board pins. Compare narrow and wide layouts. Start with the [existing curation code and checks](REUSE.md#gt-05-behavior-to-integrate).

## Later additions

| Priority | Feature | Dependency and expected outcome |
| --- | --- | --- |
| GT-08 | Manual collections and game status | Introduce a stable local game identity and optional platform IDs before adding games without Steam. Plan a versioned upgrade for preview projects. Support Backlog, Playing, Completed, Dropped, replaying and 100% indicators. Confirm matches explicitly. |
| GT-09 | Alternate covers | Offer several 2:3 grids, source credit, replacement and restore. Keep SteamGridDB optional. Cancellation or an invalid key must leave the selected cover intact. |
| GT-10 | Combined years and personal statistics | Group by verified identity and retain each annual observation. Never add playtime percentages across years. Separate year played from release year. Keep unknowns visible. |
| GT-12 | Rich game details and links | Start with explicit Steam Store, SteamDB and PCGamingWiki links. Evaluate descriptions, genres, developer, screenshots, HDR, ultrawide and engine with source and retrieval date. No SteamDB scraping. |
| GT-13 | Full Steam library | Use a separate collection and explain access and visibility limits. Ownership cannot establish when someone played a game. |
| GT-14 | Other stores | Evaluate GOG, Epic and IGDB separately after identity and matching work. Preserve distinct editions and allow a user to reject a match. |

**Outside the current plan.** Keep previous projects in their original apps. A read-only importer for GT-05 or standalone `.gamerank` files and the old Steam installation scanner are optional future decisions. Neither is required to use this preview. No anime migration, LiveChart or video integration.

## Verification record

| Step | Evidence |
| --- | --- |
| Source checkpoint | `eccbef2` contains 189 verified tracked inputs from AnimeTierlist main at `4c7bf58`. The unmodified copy built independently. See [reuse](REUSE.md#active-source). |
| Converted application | `a0233b7` starts with the original project shell, views, sessions and export code. Annual Replay and provider adapters use the GT-05 rules. [Picker](images/conversion-projects.png), [review](images/conversion-review.png), [collection](images/conversion-collection.png) and [board](images/conversion-board.png) are synthetic offscreen renders. |
| Local build | `fc3e07c` corrects the packaging script. Version 0.1.0-preview.1 is self-contained for Windows x64. All 267 unpacked files matched the ZIP. SHA-256 `E19125949D428C47EB5843C943824C87D9654FB0BE283DC88B40BB836A8E519E`. |
| Verification | Locked restore from the cache, single-worker rebuild, zero warnings or errors, 453 offline cases passed with no skips. All 13 desktop cases also passed against the packaged DLLs, including six game-flow cases. [Commands](WORKFLOW.md#conversion-checks). |

**Independent check on 17 December 2026.** At `8a9b271`, all 189 checkpoint files matched AnimeTierlist by path and Git blob. The cached locked restore and clean rebuild succeeded with zero warnings and errors. The six focused game-flow cases and all 453 offline cases passed with no skips. All four guide images matched fresh offscreen renders. All 267 ZIP entries matched their unpacked files and both package hashes matched their records. The packaged desktop test run above is the developer's result.

The frozen GT-05 branch remains at `e1f5a40` with package `7e38699` and ZIP SHA-256 `F68FCEF99C182761C4397D4B576AA1EF9F2E373D50EC1788D65B9DAB747AA5B1`. No live services, private Replay, physical input or clean-machine test were used for this check.

Update the affected row with the commit, test evidence, limits and next task after each change. Keep [historical milestones](history/ROADMAP.md) frozen.
