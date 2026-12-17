# AnimeTierlist conversion

## Active source

By owner request, the build in [game](../game/) starts from the complete application at [4c7bf58](https://github.com/Gawron253/AnimeTierlist/tree/4c7bf58deef7050ec510baed5212d91bbe6ee83e). The read-only reference was the clean main checkout. Local checkpoint `eccbef28a4c71d02eff17e031ad4932c31b623de` contains 189 tracked build inputs copied with Git archive, verified by blob IDs. It includes the four application layers, solution, tests, fixtures, package pins, resources, local build tooling, MIT license and notices. No checkout metadata, runtime output, data folders, upstream agent instructions or publishing workflows were imported. The copied solution restored locked and built independently on .NET 10.0.404 with zero warnings and errors. The source copy was never run against live services.

The converted app at `a0233b7` keeps the source's project session, sidebar and picker, commands, themes, grid and list, inspector, keyboard and drag controls, duplicates, reviewed board updates, settings, exports and recovery. The project schema and source observations are game-specific. The paired acquisition view now takes an annual Replay or saved HTML. Explicit details lookup and a manual image picker replace automatic cover acquisition. LiveChart, video playback, WebView2, seasonal categories, alternate anime titles and old database upgrades are absent from the game build.

The GT-05 tree at `e1f5a40` supplied Replay validation, Steam AppID rules, optional detail providers, bounded image decoding and offline regression fixtures. The converted solution has no project reference, runtime path or build step into that tree or the AnimeTierlist checkout.

## Comparison

After normalizing the application namespace, the dark, light and high contrast tokens, shared control styles, typography and UI preferences match the reference. Comparing original lines to the converted XAML found 203 of 210 unchanged lines in the picker, 722 of 778 in the collection and 772 of 779 on the board. The counts measure source overlap. The functional checks are [separate](WORKFLOW.md#offscreen-preview). The picker now fills the workspace width when no project is open. The inspector displays annual facts and manual edits. Find, pinning and tier controls use games. Board duplicates remain explicit board-only copies.

Retain [MIT copyright and license](../game/LICENSE) and [third-party notices](../game/THIRD_PARTY_NOTICES.md). Microsoft license text came from the same upstream revision. The local packaging script includes those files and resolved runtime, MVVM and SkiaSharp notices. An inherited WebView2 notice remains for provenance. The corresponding library is excluded.

## Integration map

Keep AnimeTierlist's project and editing workflow in the converted solution. Implement game rules in the converted layers. Neither original checkout is a build dependency.

| Behavior | Active code | Integration rule |
| --- | --- | --- |
| Start, navigate and resume | [Shell](../game/src/GameTierList.Desktop/ViewModels/ShellViewModel.cs), [project](../game/src/GameTierList.Desktop/ViewModels/ProjectViewModel.cs), [preferences](../game/src/GameTierList.Desktop/Services/UiPreferences.cs) | Keep the project picker, sidebar and one workspace. Settings such as theme and density live outside the project. |
| Import and preview | [Acquisition](../game/src/GameTierList.Desktop/ViewModels/AcquisitionViewModel.cs), [saved page](../game/src/GameTierList.Infrastructure/SavedReplayPage.cs), [annual facts](../game/src/GameTierList.Core/Source.cs) | Use [Replay rules](REPLAY.md) and create one snapshot only after review. Keep optional network lookup separate. |
| Curate and look up details | [Collection view model](../game/src/GameTierList.Desktop/ViewModels/CollectionViewModel.cs), [collection operations](../game/src/GameTierList.Core/Collections.cs), [lookup](../game/src/GameTierList.Infrastructure/OnlineDetails.cs) | The grid, list and inspector edit the same entries. Preserve manual order, local overrides and inclusion. |
| Save, undo and recover | [Project session](../game/src/GameTierList.Application/Session/ProjectSession.cs), [schema](../game/src/GameTierList.Infrastructure/Storage/ProjectSchema.cs), [project store](../game/src/GameTierList.Infrastructure/Storage/SqliteProjectStore.cs) | Route changes through project commands and ordered commits. Keep project-wide history and failed-save recovery. |
| Rank and update | [Board rules](../game/src/GameTierList.Core/Boards.cs), [board review](../game/src/GameTierList.Desktop/ViewModels/BoardUpdateViewModel.cs), [collection review](../game/src/GameTierList.Desktop/ViewModels/RefreshReviewViewModel.cs) | Preserve independent boards and numbered copies. Membership, pinned titles and covers change through explicit review. |
| Export | [PNG](../game/src/GameTierList.Infrastructure/Exports/BoardPngExporter.cs), [covers](../game/src/GameTierList.Infrastructure/Exports/SelectedCoverExporter.cs), [archives](../game/src/GameTierList.Infrastructure/Archives/) | Preserve the saved revision, artwork checks, staging and non-destructive failure behavior. |

**Identity.** All placements, copies, occurrences and choices use [GameId](../game/src/GameTierList.Core/Catalogue.cs). A local-only game uses a random GUID. A Steam game has a distinct reserved GUID namespace and a real, positive AppID from an import or explicit user confirmation. Titles have no matching authority. Collection history and choices are scoped separately from identity. Use only a separate, versioned import path into a fresh root for any future migration. Never upgrade older folders in place.

## Current additions

- [Manual commands](../game/src/GameTierList.Application/Session/LibraryCommands.cs) attach immutable title sources without a Replay year. Progress and backup cover references live on each collection entry.
- [Gallery](../game/src/GameTierList.Desktop/ViewModels/CollectionGallery.cs) stages normalized pixels and rechecks the selected entry before applying. Storage and archives reference the active original, the backup and any board pins separately.
- [Combined years](../game/src/GameTierList.Application/Session/CombinedYears.cs) groups only identical imported IDs. The new snapshot carries independent per-source play records, including missing values. Annual totals are scoped to a single selected source.

## GT-05 behavior to integrate

Use the root implementation at `e1f5a40` as a read-only source of behavior and tests. The converted solution already contains the annual parser, HTTP clients and image handling. Avoid introducing a second editor, service layer or project writer.

| Task | Reference | Adaptation |
| --- | --- | --- |
| [GT-15](ROADMAP.md#gt-15-review-and-sort-games) | [Filter expressions](../src/GameTierList.Core/CollectionFilter.cs), [header actions](../src/GameTierList.Desktop/MainWindow.Headers.cs), [curation cases](../tests/GameTierList.Desktop.Tests/CollectionCurationTests.cs), [view cases](../tests/GameTierList.Desktop.Tests/ViewTests.cs) | Port numeric and missing-value matching and view-only sorting into the converted list. Use its existing collection view and commands. The old DataGrid event handlers assume a different window. |
| Lookup scope | [Setup and results](../src/GameTierList.Desktop/MainWindow.Online.cs), [Steam project cases](../tests/GameTierList.Desktop.Tests/SteamProjectTests.cs) | Calculate provider-specific missing fields with the same predicate before and during lookup. Preserve the converted inspector, optional providers and key handling. |
| Update correctness | [Replay row](../game/src/GameTierList.Core/Replay.cs), [refresh comparison](../game/src/GameTierList.Core/Collections.cs) | Match by AppID and normalize only `SourceOrdinal` in the facts comparison. Keep order changes separate. |
| Storage and export confidence | [Game flow](../game/tests/GameTierList.Desktop.Tests/GameFlowTests.cs), [session faults](../game/tests/GameTierList.Infrastructure.Tests/Session/ProjectSessionTests.cs), [export cases](../game/tests/GameTierList.Infrastructure.Tests/Exports/ExportTests.cs) | Extend the existing checks. Restore relevant scenarios from the source checkpoint below. |

**Reproduced on 17 December 2026.** An in-memory call to `CollectionOperations.PreviewRefresh` used two synthetic games with unchanged names, two sessions and 50% playtime each. Repeating the same order produced zero statistic changes. Swapping the two IDs produced two statistic changes and a separate order change, with no additions, removals or renames. The expected statistic count for either order is zero.

### Tests worth recovering

At `eccbef2:game/tests`, the original solution included `CollectionTests`, `CollectionWorkflowTests`, `BoardWorkflowTests`, `ExportWorkflowTests`, `UiDesignAndFunctionalityTests`, `SqliteProjectStoreTests`, `ProjectArchiveTests` and `ProcessKillTests`. The converted suite covers parts of those flows through new cases. Restore scenarios against the game schema and commands, using synthetic data. Check actual persisted values and files, including failure paths. The [crash worker](../game/tests/GameTierList.CrashWorker/Program.cs) now supports [checkpoint tests](../game/tests/GameTierList.Infrastructure.Tests/RecoveryTests.cs). The test holds a private pipe at a known SQLite write or after commit, checks the lock and terminates only its own worker. [Transfer cases](../game/tests/GameTierList.Infrastructure.Tests/TransferTests.cs) use generated archives.

The [old design notes](history/REUSE.md) retain source decisions and provider research. Their one-card limit, older archive assumptions and selective port plan apply only to GT-05. See [current priorities](ROADMAP.md#development-sequence).

## Steam Store Browse

The [converted Steam client](../game/src/GameTierList.Infrastructure/SteamStore.cs) requests `IStoreBrowseService/GetItems/v1` with asset metadata. It prefers `library_capsule_2x` over `library_capsule` and validates the AppID, template and returned filename. Keep the approved HTTPS host and image limits. Never guess a CDN path from an AppID or scrape SteamDB. The [original research](history/REUSE.md#steam-store-browse) identifies the protocol references and uncertainties. The [mock tests](../game/tests/GameTierList.Infrastructure.Tests/SteamStoreTests.cs) establish behavior for known response shapes only.

### Details card

[Store Browse message definitions](https://github.com/SteamDatabase/Protobufs/blob/master/steam/steammessages_storebrowse.steamclient.proto) describe basic_info and release. A separate single-game request uses those fields alone. Ignore provisional or abridged dates. Tag IDs do not reliably identify genres. Screenshots require separate asset handling and rights review. Neither screenshots nor technical data from third-party pages are downloaded. The [PCGamingWiki redirect](https://github.com/PCGamingWiki/api#redirect-rules) takes a numeric AppID in the user's browser. A link does not establish that the destination has an entry.

### Library provider decisions

- [Steam GetOwnedGames](https://partner.steamgames.com/doc/webapi/IPlayerService#GetOwnedGames) depends on caller access, a key and the target SteamID. Support saved response files only. A complete visible list can include uninstalled games. Do not equate that list with all licenses or annual play.
- [GOG Galaxy credentials](https://docs.gog.com/bc-sdk-credentials/) are for game integration. Use product IDs in a user-prepared file. No Galaxy credentials, session scraping or claim of a native export.
- [Epic Ecom](https://dev.epicgames.com/docs/epic-games-store/services/ecom/ecom-overview) checks entitlements in a product context. Require a namespace and catalog item ID together. No account tokens, launcher access or assumption that an offer identifies an edition.
- [IGDB](https://api-docs.igdb.com/) documents game versions and uses Twitch authorization. Its game catalogue cannot establish personal ownership. Do not ship a client secret or use its search results as purchase evidence. No IGDB login, import or API in this build.

Only explicit choices can connect a product to an existing Steam identity. A title generates candidates, never a link. A second edition cannot share the same AppID in one import. Original product labels remain in the source snapshot even for confirmed links. Each unlinked product receives its own local key. Reimport creates a separate collection.
