# QuotaBar — AI Quota & Rate Limit Widget for Windows Taskbar

[![Windows 10/11](https://img.shields.io/badge/Windows-10%20%2F%2011%20x64-0078D4?logo=windows&logoColor=white)](https://github.com/gepard1271-dot/QuotaBar/releases)
[![.NET 10](https://img.shields.io/badge/.NET-10%20WinUI%203-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![License: MIT](https://img.shields.io/badge/License-MIT-10B981.svg)](LICENSE)

**QuotaBar** is a lightweight, native Windows 10/11 taskbar widget that monitors your real-time **5-hour (`5H`) and weekly (`W`) AI rate limits**, **API balances**, and **local API cost estimates** right next to your system tray — without opening a browser or interrupting your coding flow.

<p align="center">
  <img src="docs/screenshots/hero-banner.png" alt="QuotaBar single-line ChatGPT Codex 5H and Weekly quota monitor on Windows taskbar" width="820" />
</p>

> Built for vibe coders and AI developers using **ChatGPT / Codex**, **Claude Code**, **Antigravity**, **Cursor**, **GitHub Copilot**, **Grok**, **Kimi**, **GLM (Z.ai)**, **MiniMax**, **DeepSeek**, and **OpenRouter** — with **1-click multi-account switching**, **near-zero idle CPU**, and **localized tooltips**.

---

## Why QuotaBar?

- **Single-line native taskbar bar** (`5H 100% | W 39% 4д18ч | Resets 1 11д14ч`) — crisp DirectWrite text, color-coded remaining quota (green / amber / red), live countdown timers, **Reset Credits counter with expiry countdown**, and smooth mini loading spinners on startup & account switches.
- **1-click multi-account switching** — switch between multiple ChatGPT/Codex accounts directly from the taskbar popup with live per-account `5H` / `W` previews.
- **Add any provider from the `+` panel** — collapsible categories (**Frontier Models**, **Chinese Models**, **Aggregators & Agents**) with built-in browser/CLI login and inline API key setup.
- **Built-in API Cost Tracker (`Cost`)** — estimates local token spend across Claude Code, Antigravity, and Codex right inside the app.
- **Ultra-lightweight & safe** — optimized polling (~0% idle CPU), zero unofficial cookie scraping, 100% official CLI and REST APIs only.

---

## 1-Click Account Switcher & `+` Provider Catalog

<p align="center">
  <img src="docs/screenshots/showcase-flyout.png" alt="QuotaBar compact popup with 1-click multi-account switcher and + provider catalog for Frontier, Chinese Models, and Aggregators" width="860" />
</p>

Click the taskbar widget to open the compact **QuotaBar** popup:
- **See every saved account's `5H` and `W` quota at a glance** and switch between ChatGPT Plus/Pro profiles in **1 click** (`working` / `Выбрать`) without signing out.
- Click **`+`** to open the built-in **Provider Catalog** with smooth single-list scrolling across **Frontier Models**, **Chinese Models** (*Kimi*, *GLM / Z.ai*, *MiniMax*, *DeepSeek*), and **Aggregators** (*OpenRouter*).
- Sign in via browser/CLI or paste an API key directly inside the popup — no config files to edit manually.

---

## Supported AI Models & Showcase

### ChatGPT / Codex (`5H`, `W` & `Resets` Credits + Multi-Account Switcher)

<p align="center">
  <img src="docs/screenshots/showcase-codex.png" alt="QuotaBar monitoring ChatGPT Codex 5-hour, weekly rate limits and Reset Credits countdown in Windows taskbar" width="860" />
</p>

- Tracks the **5-hour rolling session window (`5H`)**, the **7-day weekly cap (`W`)**, and **Reset Credits (`Resets 1 11д14ч`)** — showing exactly how many instant quota resets remain and the live countdown until the reset credit expires/renews.
- **Smart pace forecast tooltip**: hover over the taskbar widget to see exact reset timestamps, reset credits details, and estimated exhaustion time at your current usage pace.
- **Instant multi-account switcher**: click `+` → **ChatGPT / Codex** to sign into additional ChatGPT Plus/Pro accounts in your browser; each saved profile is stored locally under `%LOCALAPPDATA%\CodexTaskbar\profiles\` and shows its own `5H` / `W` quota right in the popup.

---

### Claude Code (`5H` & `W` Session / Weekly Limits)

<p align="center">
  <img src="docs/screenshots/showcase-claude.png" alt="QuotaBar monitoring Claude Code 5H and Weekly limits on Windows taskbar" width="860" />
</p>

- Monitors **Claude Code** 5-hour session and weekly usage limits in the exact same single-line format with color-coded remaining percentages and countdowns.
- Connect directly from the flyout via **`+` → Frontier Models → Claude Code** (`claude auth login`).

---

### Antigravity (`5H` & `W` Gemini / Non-Gemini Quota)

<p align="center">
  <img src="docs/screenshots/showcase-antigravity.png" alt="QuotaBar monitoring Antigravity Gemini 5-hour and weekly quota on Windows taskbar" width="860" />
</p>

- Reads **Antigravity** 5-hour and weekly model buckets via the official `agy usage --json` CLI.
- Connect directly from the flyout via **`+` → Frontier Models → Antigravity** (`agy login`).

---

### Frontier, Chinese Models & Aggregators (`+` Menu)

Click the **`+`** button in the QuotaBar popup to add providers grouped into three collapsible sections:

| Category | Provider | What It Tracks | How to Connect |
| :--- | :--- | :--- | :--- |
| **Frontier Models** | **ChatGPT / Codex** | `5H`, `W` & `Resets` credits + timers | Browser OAuth (`codex login`) |
| **Frontier Models** | **Claude Code** | `5H` & `W` limits + reset timers | CLI OAuth (`claude auth login`) |
| **Frontier Models** | **Antigravity** | `5H` & `W` Gemini / Non-Gemini | CLI OAuth (`agy login`) |
| **Frontier Models** | **Cursor** | Plan usage + Grok Bot window | Automatic local Cursor session |
| **Frontier Models** | **GitHub Copilot** | Premium requests / credits | GitHub CLI (`gh auth login`) or token |
| **Frontier Models** | **Grok** | xAI quota windows | Grok CLI / account session |
| **Chinese Models** | **Kimi** | `5H` & `W` (Kimi Code) | `KIMI_CODE_API_KEY` inline or CLI |
| **Chinese Models** | **GLM (Z.ai)** | `5H` & `W` (Coding Plan) | `ZAI_API_KEY` inline in `+` panel |
| **Chinese Models** | **MiniMax** | `5H` & `W` (M Plan / Coding Plan) | `MINIMAX_API_KEY` inline in `+` panel |
| **Chinese Models** | **DeepSeek** | Live `USD` / `CNY` API balance | `DEEPSEEK_API_KEY` inline in `+` panel |
| **Aggregators & Agents** | **OpenRouter** | Account credits or key limit (`$`) | Any `OPENROUTER_API_KEY` inline |
| **Aggregators & Agents** | **Cline / Cline Pass** | Pay-as-you-go balance / subscription | Cline CLI session |
| **Aggregators & Agents** | **OpenCode** | Zen balance / Go windows | OpenCode CLI / API key |
| **Aggregators & Agents** | **Devin** | ACU usage | Devin CLI / app |

---

## Quick Start (Download & Run)

### Option 1: Windows Installer `.exe` (Recommended)
1. Download **`QuotaBarSetup-1.0.0-x64.exe`** (or portable `QuotaBar-v1.0.0-win-x64.zip`) from [**Releases**](https://github.com/gepard1271-dot/QuotaBar/releases).
2. Run the installer — QuotaBar starts silently in your Windows taskbar (with optional Windows autostart).
3. Click the widget → click **`+`** to connect your AI providers.

### Option 2: Build from Source
Requirements: **Windows 10/11 x64** and **[.NET 10 SDK](https://dotnet.microsoft.com/download)**.

```powershell
git clone https://github.com/gepard1271-dot/QuotaBar.git
cd QuotaBar
dotnet publish src\TaskbarQuota.App\TaskbarQuota.App.csproj -c Release -r win-x64 -p:Platform=x64 -o publish
.\LaunchQuotaBar.bat
```

---

## Privacy & Security

- **100% local & official APIs only:** QuotaBar only talks to the official provider endpoints (`api.deepseek.com`, `api.minimax.io`, `openrouter.ai`, `api.kimi.com`, `api.z.ai`) and official local CLIs (`codex`, `claude`, `agy`, `gh`).
- **Zero telemetry, zero cloud sync:** all keys and profiles stay strictly on your machine under `%LOCALAPPDATA%\TaskbarQuota\` and `%LOCALAPPDATA%\CodexTaskbar\`.

---

## Кратко на русском

**QuotaBar** — лёгкий виджет в панель задач Windows 10/11 для отслеживания лимитов нейросетей в одну строку (`5H 100% | W 39% 4д18ч | Resets 1 11д14ч`).

- **Лимиты + счётчик сбросов (`Resets`):** показывает 5-часовое окно (`5H`), недельный лимит (`W`), а также **сколько доступно сбросов лимита и точное время до их сгорания/обновления** прямо в панели задач.
- **Поддерживаемые модели:** ChatGPT / Codex (смена нескольких аккаунтов в 1 клик с показом `5H / W` по каждому аккаунту), Claude Code, Antigravity, Cursor, GitHub Copilot, Grok, китайские модели (**Kimi**, **GLM / Z.ai**, **MiniMax**, **DeepSeek**) и агрегаторы (**OpenRouter**, **Cline**, **OpenCode**, **Devin**).
- **Удобное подключение:** нажмите на виджет → **`+`** → выберите провайдера из разделов *Фронтирные*, *Китайские* или *Агрегаторы* (для API-моделей ключ вводится прямо в окошке).
- **Счётчик API (`Cost`) и экономия ресурсов:** встроенный подсчёт локального расхода токенов, русские подсказки прогноза расхода и минимальная нагрузка на ПК (~0% CPU в простое).

---

## Credits & License

Licensed under the **MIT License** — see [LICENSE](LICENSE).
Based on [zioder/TaskbarQuota](https://github.com/zioder/TaskbarQuota) (Copyright © 2026 Zied Kallel).
