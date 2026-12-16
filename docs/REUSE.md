# What to take from AnimeTierlist

Use the [AnimeTierlist source at 4c7bf58](https://github.com/Gawron253/AnimeTierlist/tree/4c7bf58deef7050ec510baed5212d91bbe6ee83e) as a read-only reference. It is the newer of the two checkouts examined. Comparing Git trees with P1 at `ad28214` showed identical board, collection and session core files, while the newer app has additional collection filters, HTTP changes and different packaging. The review was static. Only the SDK configuration was carried over. Application code and tests were reviewed without running them.

**Decision** — Keep a standalone Windows app. Port narrowly useful code and its tests as each task needs them. A shared package would couple two release cycles before the game model is stable.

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
| GT-04–05 | Desktop `Controls/VirtualizingTilePanel.cs`, `PosterGridListBox.cs`, `BoardDropCalculator.cs` and `Themes/` | Reuse the virtualized grid, theme handling and common geometry for caret and drop. Port tests for recycled tiles, wrapped rows, empty tiers and keyboard moves. |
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
| [SteamGridDB](https://github.com/SteamGridDB/node-steamgriddb#get-grids-by-steam-app-id) | GT-04 uses the keyed [v2 API](https://www.steamgriddb.com/api/v2) by Steam AppID for names and a portrait. Retain the grid number. See the [terms and limits](REPLAY.md#optional-online-details) before distribution. GT-09 can add alternate choices. |
| [Wikidata](https://www.wikidata.org/wiki/Property:P1733) | GT-04 uses a [key-free query](https://www.wikidata.org/wiki/Wikidata:SPARQL_query_service/API) for an unambiguous English or default label. [Structured data is CC0](https://www.wikidata.org/wiki/Wikidata:Licensing). |
| [Steam catalogue](https://partner.steamgames.com/doc/webapi/IStoreService#GetAppList) | GetAppList requires a key and pages through a catalogue. It has no exact AppID filter. Do not fetch a catalogue to fill a few gaps. |
| [PCGamingWiki](https://www.pcgamingwiki.com/wiki/API) | Start with links. Check current Cargo authentication, limits and attribution before enabling structured queries by Steam AppID. |
| [SteamDB](https://steamdb.info/faq/) | User-opened links only. The FAQ disallows scraping. |
| [Steam Web API](https://partner.steamgames.com/doc/webapi/IPlayerService#GetOwnedGames) | Evaluate GetOwnedGames for the library feature. Check [key requirements](https://steamcommunity.com/dev) and visibility first. An owned-games list cannot establish the Replay year. |
