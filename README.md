# QuotaBar

Compact Windows 10/11 taskbar widget for monitoring **ChatGPT / Codex** 5-hour (`5H`) and weekly (`W`) rate limits in a single line, with 1-click multi-account switching and Russian tooltips.

Built as a customized fork of [zioder/TaskbarQuota](https://github.com/zioder/TaskbarQuota) (MIT License).

## Key Customizations

- **Single-line taskbar layout** (`[ChatGPT] 5H 44% 3ч9м | W 45% 5д10ч`): clean DirectWrite rendering with color-coded remaining quota and Russian countdowns (`д / ч / м`).
- **Compact Acrylic flyout (`~286×146 px`)**: left- or right-click opens a minimal popup with 1-click ChatGPT/Codex account switching, manual refresh (`↻`), and settings (`⚙`) — without extra clutter.
- **Instant Codex account switcher**: safely swaps saved `%LOCALAPPDATA%\CodexTaskbar\profiles\` (`auth.json`) profiles without storing any credentials inside the repository, and refreshes quota immediately.
- **Silent startup**: starts directly into the taskbar widget without auto-opening the Settings window (`--startup-widget`).
- **Russian hover tooltip**: localized session/weekly status, pace forecast, 24-hour timestamps, and reset credits.

## Build & Run

Requirements: Windows 10/11 x64 and [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
dotnet publish src\TaskbarQuota.App\TaskbarQuota.App.csproj -c Release -r win-x64 -p:Platform=x64 -o publish
```

Launch silently into the taskbar:

```bat
LaunchQuotaBar.bat
```

## Managing ChatGPT / Codex Accounts

Profiles are stored locally outside the repo in `%LOCALAPPDATA%\CodexTaskbar\profiles\`.

```bat
SwitchCodex.bat list
SwitchCodex.bat add
SwitchCodex.bat use 1
```

## License

MIT — see [LICENSE](LICENSE). Original project copyright © 2026 Zied Kallel.
