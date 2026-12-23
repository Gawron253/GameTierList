<div align="center">

<img src="docs/images/icon.png" alt="" width="96" height="96">

# GameTierList

**Turn your Steam Replay into a tier list, on Windows.**

Import the games you played this year, find their covers and rank them on as many boards as you like. Your projects stay on your computer.

[![Latest release](https://img.shields.io/github/v/release/Gawron253/GameTierList)](https://github.com/Gawron253/GameTierList/releases/latest)
[![CI](https://github.com/Gawron253/GameTierList/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/Gawron253/GameTierList/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)
![Platform: Windows x64](https://img.shields.io/badge/platform-Windows%20x64-0078D4)

[Install](#install) · [Quick start](#quick-start) · [User guide](docs/GUIDE.md) · [Privacy](#privacy) · [Build](#build-from-source)

<img src="docs/images/preview7-board-1240.png" alt="A tier board with games ranked in S, A and B tiers and more games waiting in Unranked">

</div>

> [!NOTE]
> The screenshots use invented games and generated covers. In the app you see your own games.

## Features

- **Import from Steam Replay** with a public link or a saved HTML page. The game count is checked against the one Steam shows.
- **Start without Steam** by adding games by hand, or import a Steam, GOG or Epic library from a JSON file.
- **Find names and covers** from Steam without a key, or use Wikidata, SteamGridDB or your own images.
- **Sort and filter** by playtime, sessions, status, device and more, then start a board in that order.
- **Rank** by dragging or with the keyboard. Tiers are editable and every change can be undone.
- **Combine years** and compare how much you played each game.
- **Export** a board as PNG, a folder of covers, or the whole project as a backup.

## Install

You need 64-bit Windows 10 or 11. There is no installer and you do not need .NET.

1. Download the `win-x64.zip` file from the [latest release](https://github.com/Gawron253/GameTierList/releases/latest).
2. Extract the whole ZIP to a folder you can write to, such as `Documents\GameTierList`.
3. Run **GameTierList.exe**.

The app is not code-signed, so Windows SmartScreen may warn you the first time. To check the download, compare its hash with the `.sha256` file in the release:

```powershell
Get-FileHash .\GameTierList-0.1.0-win-x64.zip
```

**Updating:** projects are stored in `GameTierListDataV4` next to the app. Close the app and copy that folder into the new version's folder.

## Quick start

1. Open your [Steam Replay](https://store.steampowered.com/replay/), choose **Share** and copy the public link.
2. In GameTierList, create a project, paste the link and choose **Import games**.
3. Check the list and choose **Create collection**. Demos and playtests start unchecked.
4. Choose **Find names & covers**, then **Start lookup**.
5. Choose **Create board** and drag games into tiers, or select a game and press a tier number.
6. Choose **Export PNG** to share the result.

If the link does not work, save the Replay page as HTML in your browser and import the file. The [user guide](docs/GUIDE.md) covers everything else.

## Privacy

There is no account, telemetry or background traffic. The app goes online only when you ask it to:

| You choose | What is sent |
| --- | --- |
| **Import games** | A request for the Replay link you pasted. The link is not saved. |
| **Start lookup** | The Steam AppIDs of games with missing details, to the service you picked. Steam also receives your Windows region if a game is limited to certain countries. |
| **Look up Steam details** | One AppID, to Steam. |
| A website button | Your browser opens the game's page on Steam, SteamDB or PCGamingWiki. |

A SteamGridDB key is sent only to SteamGridDB and is never saved. Exported projects contain your play history, so share them with care. See [how Replay import and lookups work](docs/REPLAY.md).

## Known limits

- Steam can change the Replay page or its store service at any time, which would break import or lookup until the app is updated.
- Import has been checked with a real 2026 Replay in English. Other years and languages are less tested.
- GOG and Epic libraries need a JSON file in the app's own format. The app cannot sign in to a store.

## Build from source

You need Windows x64 and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
git clone https://github.com/Gawron253/GameTierList.git
cd GameTierList/game
dotnet build GameTierList.slnx
dotnet test --solution GameTierList.slnx
dotnet run --project src/GameTierList.Desktop
```

The current app is in [`game/`](game/). The `src/`, `tests/` and `GameTierList.slnx` at the top level are an [earlier version](docs/history/README.md) kept for reference.

## Contributing

Bug reports and pull requests are welcome. Start with [CONTRIBUTING.md](CONTRIBUTING.md) and the [roadmap](docs/ROADMAP.md). Please report security problems [privately](SECURITY.md).

## License

GameTierList is released under the [MIT License](LICENSE). The download also contains the .NET runtime and other components under their own terms, including Microsoft licenses for six Windows libraries. See the [third-party notices](game/THIRD_PARTY_NOTICES.md).

GameTierList is an independent project based on [AnimeTierlist](https://github.com/Gawron253/AnimeTierlist). It is not affiliated with or endorsed by Valve, SteamGridDB, GOG, Epic Games or Wikimedia. Game names and artwork belong to their owners.
