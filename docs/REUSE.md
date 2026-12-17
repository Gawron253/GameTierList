# AnimeTierlist conversion

## Active source

By owner request, the build in [game](../game/) starts from the complete application at [4c7bf58](https://github.com/Gawron253/AnimeTierlist/tree/4c7bf58deef7050ec510baed5212d91bbe6ee83e). The read-only reference was the clean main checkout. Local checkpoint `eccbef28a4c71d02eff17e031ad4932c31b623de` contains 189 tracked build inputs copied with Git archive, verified by blob IDs. It includes the four application layers, solution, tests, fixtures, package pins, resources, local build tooling, MIT license and notices. No checkout metadata, runtime output, data folders, upstream agent instructions or publishing workflows were imported. The copied solution restored locked and built independently on .NET 10.0.404 with zero warnings and errors. The source copy was never run against live services.

The converted app at `a0233b7` keeps the source's project session, sidebar and picker, commands, themes, grid and list, inspector, keyboard and drag controls, duplicates, reviewed board updates, settings, exports and recovery. The project schema and source observations are game-specific. The paired acquisition view now takes an annual Replay or saved HTML. Explicit details lookup and a manual image picker replace automatic cover acquisition. LiveChart, video playback, WebView2, seasonal categories, alternate anime titles and old database upgrades are absent from the game build.

The GT-05 tree at `e1f5a40` supplied Replay validation, Steam AppID rules, optional detail providers, bounded image decoding and offline regression fixtures. The converted solution has no project reference, runtime path or build step into that tree or the AnimeTierlist checkout.

## Comparison

After normalizing the application namespace, the dark, light and high contrast tokens, shared control styles, typography and UI preferences match the reference. Comparing original lines to the converted XAML found 203 of 210 unchanged lines in the picker, 722 of 778 in the collection and 772 of 779 on the board. The counts measure source overlap. The functional checks are [separate](WORKFLOW.md#offscreen-preview). The picker now fills the workspace width when no project is open. The inspector displays annual facts and manual edits. Find, pinning and tier controls use games. Board duplicates remain explicit board-only copies.

Retain [MIT copyright and license](../game/LICENSE) and [third-party notices](../game/THIRD_PARTY_NOTICES.md). Microsoft license text came from the same upstream revision. The local packaging script includes those files and resolved runtime, MVVM and SkiaSharp notices. An inherited WebView2 notice remains for provenance. The corresponding library is excluded.

## Historical GT-05 design notes

The material below documents the earlier selective-port approach. The conversion above supersedes its implementation direction. Provider constraints still apply.

Use the [AnimeTierlist source at 4c7bf58](https://github.com/Gawron253/AnimeTierlist/tree/4c7bf58deef7050ec510baed5212d91bbe6ee83e) as a read-only reference. It is the newer of the two checkouts examined. Comparing Git trees with P1 at `ad28214` showed identical board, collection and session core files, while the newer app has additional collection filters, HTTP changes and different packaging. The review was static. Only the SDK configuration was carried over. Application code and tests were reviewed without running them.

## Reuse policy

The owner explicitly approved copying and adapting most of AnimeTierlist on 16 December 2026. Prefer its working implementation when the behavior fits. This includes complete C# and XAML components, themes, project and session handling, collection controls, tier boards, exports and their tests. The table below suggests starting points and does not limit the amount of code that may be reused.

Copy from the read-only reference into GameTierList. Record the source paths and commit, carry over the [copyright and license notice](#replace-or-omit) for substantial copies, and adapt namespaces, bindings, data models and test expectations. Keep GameTierList independently buildable. Preserve working game features, existing save compatibility, source-year statistics and the explicit network actions. Verify the adapted behavior with game fixtures.

Paths below are relative to `src/AnimeTierlist.<layer>/` in the pinned tree. Tests live under `tests/AnimeTierlist.<layer>.Tests/`.

## Project workflow reference

For [GT-04A](ROADMAP.md#gt-04a-projects-and-autosave), follow the way AnimeTierlist manages projects throughout a session. The user gives a project and its collections names. The application manages their storage. An archive is an explicit export for transfer.

| Follow the action | Reference in AnimeTierlist at `4c7bf58` | GameTierList behavior |
| --- | --- | --- |
| Create, open and close a project | Desktop `Views/ProjectPickerView.xaml`, `ViewModels/ShellViewModel.cs`, Infrastructure `Portable/PortableDataRoot.cs` | Discover local projects, validate names, show last save, handle a read-only app folder and resolve outstanding writes on close. |
| Navigate and organize | Desktop `MainWindow.xaml`, `ViewModels/ProjectViewModel.cs`, `Views/CollectionView.xaml` | Keep one active project with ordered collections and independent boards. Confirm a Replay once and edit the resulting collection directly. |
| Save and recover | Application `Session/ProjectSession.cs`, `Session/ProjectState.cs`, Infrastructure `Storage/SqliteProjectStore.cs`, `Infrastructure.Tests/Session/ProjectSessionTests.cs` | Separate working and committed revisions. Serialize writes, hold the project lock, test retry and discard, and coordinate overlapping close requests. |
| Bring in older work | Infrastructure `Archives/ProjectArchiveImporter.cs` and the existing [GameTierList collection reader](../src/GameTierList.Infrastructure/Data/CollectionStore.cs) | Reuse the validation and staging approach. Read standalone game files without altering them. Keep project identity, legacy collection formats and future project archives distinct. |

Use the existing game data model, source-year observations, cover validation and explicit online lookup rules. Keep the game project independent of the AnimeTierlist checkout. The [porting and license guidance](#replace-or-omit) applies to any reused code.

## GT-03 desktop reference

The GT-03 review and opening screen use the visual conventions of the pinned `4c7bf58` Desktop `MainWindow.xaml`, `Views/CollectionView.xaml`, `Views/ProjectPickerView.xaml` and `Themes/` tokens, typography and controls. The compact app bar, two cards, Segoe UI hierarchy, dark surfaces, blue accent, clearable search and choice checkboxes are implemented in [GameTierList XAML](../src/GameTierList.Desktop/MainWindow.xaml) and [local styles](../src/GameTierList.Desktop/Themes/Workspace.xaml). The table, Steam-specific filters and history are independent implementations. No upstream source files, images or assemblies are required.

## GT-04 image handling

The desktop and storage code are independent implementations. The reusable ideas here are bounded decoding, a content checksum and immutable thumbnails. GameTierList stores normalized 2:3 pixels in the collection instead of requiring a directory of original artwork. It uses WPF imaging and existing SQLite dependencies. It does not port an external cache, image downloader or provider client. The online clients use the .NET HTTP and JSON libraries. See [storage](WORKFLOW.md#sqlite-v2-and-local-images) and [online details](REPLAY.md#optional-online-details).

## Port candidates

| When | Reference | What carries across and what to verify |
| --- | --- | --- |
| GT-01 | Root `Directory.Build.props`, `Directory.Packages.props`, `global.json` and `Core.Tests` project | Adopt the SDK and test-runner pattern. Pin only used packages. Keep a clean locked restore. |
| GT-04A | [Project workflow reference](#project-workflow-reference) | Adapt the project picker, sidebar, ordered writes, recovery and session tests to games. |
| GT-04 | Infrastructure `Assets/ImageValidator.cs`, `AssetStore.cs` and `ThumbnailCache.cs`, Desktop `Services/ThumbnailLoader.cs` | Keep bounded decode, hashed originals, disposable thumbnails and off-dispatcher work. Exercise corrupt images, damaged cache, cancellation and rapid scrolling. |
| GT-04B–05 | Desktop `Controls/VirtualizingTilePanel.cs`, `PosterGridListBox.cs`, `BoardDropCalculator.cs` and `Themes/` | Reuse the virtualized grid, theme handling and common geometry for caret and drop. Port tests for recycled tiles, wrapped rows, empty tiers and keyboard moves. |
| GT-05 | Core `Boards.cs`, `Collections.cs` and Desktop `ViewModels/BoardViewModel.cs` | Keep independent board snapshots, colors, placement checks and Unranked. Replace `LiveChartId` and the anime copy-number feature with one game per board. Start with `BoardTests.cs` and `BoardViewKeyboardTests.cs`. |
| GT-06 | Infrastructure `Exports/BoardPngExporter.cs` and `Portable/`, `tools/release/Build-Release.ps1` at repository root | Preserve viewport-independent layout, pixel limits and writable data-root fallback. The old 120 × 170 cover box needs 2:3 geometry, for example 120 × 180. Test the exported pixels and bounds. |
| GT-07–12 | Desktop `ViewModels/RefreshReviewViewModel.cs`, `BoardUpdateViewModel.cs` and `CollectionViewModel.cs` | Adapt preview-before-apply and view-only filtering. Test that inclusion, manual art and independent placements survive refresh. |
| GT-11 | Infrastructure `Archives/ProjectArchiveImporter.cs`, `ProjectArchiveExporter.cs` and `Exports/SelectedCoverExporter.cs` | Reuse staging and validation techniques with a GameTierList archive identity and schema. Test tampering and interrupted imports with `ProjectArchiveTests.cs` as a reference. |

## Replace or omit

- **Source model and storage.** Core `Source.cs` and Infrastructure `Storage/ProjectSchema.cs` encode LiveChart occurrences, season captures, language variants and anime migrations. Start a game schema at v1. Map external IDs to local IDs and put yearly statistics on observations. Preserve SQLite safety tests, including reopen after interruption.
- **Network.** LiveChart routes, host lists, delays and selectors do not apply. Reuse the concepts of bounded responses, cancellation and retry budgets from `Http/SourceHttpClient.cs`. Evaluate each service independently.
- **Product-specific extras.** Leave anime details, OP/ED duplication, YouTube, WebView2, old icons, release tags, personal data and `.animerank` compatibility behind. Do not copy the upstream ignore patterns for planning documents.

For any substantial port, record the upstream file and revision, retain the [MIT notice](https://github.com/Gawron253/AnimeTierlist/blob/4c7bf58deef7050ec510baed5212d91bbe6ee83e/LICENSE) and review redistributed dependencies separately. The source license does not establish rights to game artwork.

## Provider decisions

| Source | Intended use and fallback |
| --- | --- |
| Steam Replay and Store | [Replay contract](REPLAY.md). Prefer metadata supplied with the year. Use supported lookups only when available. Keep local titles and images usable without them. |
| [Steam Store Browse](#steam-store-browse) | GT-04C provides an experimental key-free lookup for names and official library portraits. Keep this explicit and separate from Replay import. |
| [SteamGridDB](https://github.com/SteamGridDB/node-steamgriddb#get-grids-by-steam-app-id) | GT-04 uses the keyed [v2 API](https://www.steamgriddb.com/api/v2) by Steam AppID for names and a portrait. Retain the grid number. See the [terms and limits](REPLAY.md#optional-online-details) before distribution. GT-09 can add alternate choices. |
| [Wikidata](https://www.wikidata.org/wiki/Property:P1733) | GT-04 uses a [key-free query](https://www.wikidata.org/wiki/Wikidata:SPARQL_query_service/API) for an unambiguous English or default label. [Structured data is CC0](https://www.wikidata.org/wiki/Wikidata:Licensing). |
| [Steam catalogue](https://partner.steamgames.com/doc/webapi/IStoreService#GetAppList) | GetAppList requires a key and pages through a catalogue. It has no exact AppID filter. Do not fetch a catalogue to fill a few gaps. |
| [PCGamingWiki](https://www.pcgamingwiki.com/wiki/API) | Start with links. Check current Cargo authentication, limits and attribution before enabling structured queries by Steam AppID. |
| [SteamDB](https://steamdb.info/faq/) | User-opened links only. The FAQ disallows scraping. |
| [Steam Web API](https://partner.steamgames.com/doc/webapi/IPlayerService#GetOwnedGames) | Evaluate GetOwnedGames for the library feature. Check [key requirements](https://steamcommunity.com/dev) and visibility first. An owned-games list cannot establish the Replay year. |

### Steam Store Browse

Valve describes the [600 × 900 library capsule](https://partner.steamgames.com/doc/store/assets/libraryassets). The [Store Browse protocol](https://github.com/SteamDatabase/Protobufs/blob/master/steam/steammessages_storebrowse.steamclient.proto) exposes portrait fields. [Trophy Locker](https://github.com/Adam-Dickinson/Trophy-Locker/blob/main/docs/PROVIDERS.md) and [SteamBIG](https://github.com/koksny/SteamBIG/blob/main/docs/STEAM_API.md) report key-free access to `IStoreBrowseService/GetItems/v1` with `include_assets`. The endpoint is absent from the [public Steamworks Web API reference](https://partner.steamgames.com/doc/webapi). Treat those reports as leads. Verify current access, usage limits and artwork permissions before relying on it or including downloaded images in exports.

For [GT-04C](ROADMAP.md#gt-04c-steam-covers-without-a-key), request only missing details in bounded batches. Inspect `library_capsule_2x` and `library_capsule` with the returned `asset_url_format`. Validate the exact AppID and permitted relative path before constructing an HTTPS URL on an approved Steam CDN host. Reject redirects, unrelated hosts, mismatched IDs and unsafe paths. Never guess a fixed filename or use an arbitrary URL supplied by a saved page. Reuse the existing download limits, image validation and offline storage where permitted. Keep public reports, synthetic tests and any separately authorized live evidence distinct.

**GT-04C evidence.** The [Web API overview](https://partner.steamgames.com/doc/webapi_overview) distinguishes public and authenticated methods. The general [Web API terms](https://steamcommunity.com/dev/apiterms) discuss apps identified through a key signup, personal display, data handling and a daily ceiling of 100,000 calls. No specific quota or stable availability was established for GetItems. Section 4.C of the [Subscriber Agreement](https://store.steampowered.com/subscriber_agreement/) restricts automation. Its application to explicit user-triggered API batches remains uncertain. These sources do not establish Valve approval or a specific right to retain or redistribute third-party art.

The local preview discloses the IDs and personal cache before the user starts. It keeps names and normalized thumbnails in the project only, with no asset URLs, raw downloads or public export. A returned library capsule identifies the publisher-supplied asset field, not a rights clearance. Treat all artwork as uncleared. Resolve the access, privacy policy, caching and artwork terms before distribution or adding image export. No live provider calls were made. See [request and validation rules](REPLAY.md#optional-online-details).

### GT-04B adapted desktop controls

[VirtualizingTilePanel](../src/GameTierList.Desktop/Controls/VirtualizingTilePanel.cs) and [PosterGridListBox](../src/GameTierList.Desktop/Controls/PosterGridListBox.cs) were copied from `src/AnimeTierlist.Desktop/Controls/` at `4c7bf58deef7050ec510baed5212d91bbe6ee83e` with adapted namespaces. [The upstream MIT notice](../src/GameTierList.Desktop/AnimeTierlist.LICENSE.txt) ships in build and publish output. The reference picker, shell, collection view, ThemeManager, project session, storage and tests informed independent game-specific implementations. Reviewed the upstream third-party notice. These two controls use WPF only. No upstream media, non-framework dependencies or project data were copied. Check distribution notices for GameTierList's own dependencies before release.

### GT-05 tier boards

From the same read-only revision `4c7bf58deef7050ec510baed5212d91bbe6ee83e`, [Boards.cs](../src/GameTierList.Core/Boards.cs) adapts the tier colors, contrast and defaults from `src/AnimeTierlist.Core/Boards.cs`. [BoardDropCalculator](../src/GameTierList.Desktop/Controls/BoardDropCalculator.cs) uses the wrapping geometry from `src/AnimeTierlist.Desktop/Controls/BoardDropCalculator.cs`. Both use framework code only and the [MIT notice](../src/GameTierList.Desktop/AnimeTierlist.LICENSE.txt) ships with the app.

Desktop `Views/BoardView.xaml`, `ViewModels/BoardViewModel.cs`, the core board tests and Desktop `BoardViewKeyboardTests.cs` informed the [ranking surface](../src/GameTierList.Desktop/BoardView.xaml), pre-removal insertion gaps and [focus tests](../tests/GameTierList.Desktop.Tests/BoardWindowTests.cs). The game model uses a single placement per local game ID. Pinned RGB thumbnails and optional grid credit stay in the local project. No new packages, external media, provider calls or archive formats were introduced.
