<h1 align="center">CADAI</h1>

<p align="center">Open-source AI chat assistant, modal dialog watchdog, and in-process MCP toolset for Autodesk AutoCAD (2019-2026).</p>

<p align="center">
  <a href="./README.md">简体中文</a> | <a href="./README.en.md">English</a>
</p>

<p align="center">
  <a href="./LICENSE"><img src="https://img.shields.io/badge/License-GPL--3.0-22C55E?style=flat-square" alt="License: GPL-3.0"></a> <img src="https://img.shields.io/badge/AutoCAD-2019--2026-0696D7?style=flat-square" alt="AutoCAD 2019-2026"> <img src="https://img.shields.io/badge/.NET-4.8%20%7C%208.0-512BD4?style=flat-square" alt=".NET Framework 4.8 and .NET 8.0"> <img src="https://img.shields.io/badge/Platform-Windows%20x64-0078D6?style=flat-square" alt="Platform: Windows x64">
</p>

CADAI embeds an AI chat workbench directly inside Autodesk AutoCAD. You can inspect drawings, repair missing fonts, batch-edit text, align annotations, draw and dimension geometry, read/write Excel and PDF files, and export layouts to PDF using natural language. Every drawing modification runs inside an AutoCAD document lock and transaction undo group so a single `Ctrl+Z` reverts the entire turn.

## Highlights

| Highlight | Why it matters |
|---|---|
| OpenAI-compatible AI chat core (`CadAI.Core`) | Connects to any OpenAI-compatible API or local Ollama endpoint with streaming output, reasoning-level switching, context compaction, loop-recovery auto-retry, attachments, and dual-mode voice input. |
| In-process AutoCAD MCP tool engine (`CadAI.Mcp.AutoCAD`) | Executes drawing inspection, font auditing/repair, layer/block/layout management, geometry drawing, dimensioning, text alignment, and PDF/Excel I/O directly inside AutoCAD with scoped tool selection (`CadToolScopePolicy`) and on-demand skills (`skills/dwgai/`). |
| Out-of-process modal dialog watchdog (`CadAI.ModalAgent`) | Prevents AutoCAD modal dialogs from blocking the main thread and stalling multi-step AI runs: monitors dialogs out-of-process, applies hot-reloaded whitelist rules (`modal-agent.user.json`) first, delegates unmatched dialogs with screenshots to AI safety decisions, and blocks file dialogs and destructive buttons. |
| Bilingual UI with one-click Ribbon switch | Full Chinese (`zh-CN`) and English (`en-US`) localization across the Ribbon, Chat, Settings, and About windows via the Ribbon toggle or `CADLANG` command. |
| Multi-version AutoCAD bundle (`CadAI.Host.AutoCAD`) | Dual-targeted for `net48` (AutoCAD 2019-2024) and `net8.0-windows` (AutoCAD 2025-2026), packaged as a standard `CADAI.bundle` with DPAPI-encrypted local API key storage. |

## Interface

### CAD AI Chat

![CADAI English Chat Interface](./docs/images/chat-en.png)

### Settings (Model, Runtime, Voice Input, and Modal Guard)

![CADAI English Settings Interface](./docs/images/settings-en.png)

## Architecture

```text
┌─────────────────────────────────────────────────────────────────────────┐
│                       Autodesk AutoCAD (2019-2026)                      │
│                                                                         │
│  ┌────────────────────────────────┐   ┌──────────────────────────────┐  │
│  │       CadAI.Host.AutoCAD       │   │        CadAI.Core (WPF)      │  │
│  │  Ribbon / Commands / About     │──▶│  AiChatView / AiSettingsWin  │  │
│  │  CADCHAT / CADCHATCFG / CADLANG│   │  AgentSession / StreamClient │  │
│  └───────────────┬────────────────┘   └──────────────┬───────────────┘  │
│                  │                                   │                  │
│                  │ in-process tool dispatch          │ HTTPS / JSON     │
│                  ▼                                   ▼                  │
│  ┌────────────────────────────────┐   ┌──────────────────────────────┐  │
│  │       CadAI.Mcp.AutoCAD        │   │  OpenAI-Compatible / Ollama  │  │
│  │  cad_* Tools + skills/dwgai/   │   │  LLM & Speech API Endpoints  │  │
│  └───────────────┬────────────────┘   └──────────────────────────────┘  │
│                  │                                                      │
└──────────────────┼──────────────────────────────────────────────────────┘
                   │ Named Pipe (AI safety decision bridge)
                   ▼
┌─────────────────────────────────────────────────────────────────────────┐
│                    CadAI.ModalAgent (Out-of-Process)                    │
│  UI Automation modal monitor + whitelist rules + modal-agent.user.json  │
└─────────────────────────────────────────────────────────────────────────┘
```

## Quick Install

### Prerequisites

- Windows 10 / 11 (x64)
- Autodesk AutoCAD 2019-2026
- [.NET SDK 8.0+](https://dotnet.microsoft.com/download) and [PowerShell 7 (`pwsh`)](https://github.com/PowerShell/PowerShell) (when building from source)

### Build and install locally from source

Close AutoCAD before building or deploying so plugin DLLs are not locked:

```pwsh
# Build net48 + net8.0-windows, run all unit tests, and deploy CADAI.bundle
pwsh -ExecutionPolicy Bypass -File .\build.ps1

# Build, test, deploy, and package dist/CADAI.bundle + release zip
pwsh -ExecutionPolicy Bypass -File .\build.ps1 -Publish

# Build and test only (without deploying to AutoCAD)
pwsh -ExecutionPolicy Bypass -File .\build.ps1 -NoDeploy
```

The deploy script installs `CADAI.bundle` to `C:\Program Files\Autodesk\ApplicationPlugins\CADAI.bundle` (or `%APPDATA%\Autodesk\ApplicationPlugins\CADAI.bundle` when running without administrator privileges) and removes duplicate copies.

### Windows Installer (Recommended)

Download `CADAI-Setup-v1.0.1.exe` from [GitHub Releases](https://github.com/zly258/CADAI/releases) and run the installer. It automatically deploys `CADAI.bundle` to `C:\Program Files\Autodesk\ApplicationPlugins\CADAI.bundle`, cleans duplicate copies, and clears stale AutoCAD plugin registry cache.

### Manual bundle installation

Extract the packaged `CADAI.bundle` folder from `CADAI-v1.0.1-AutoCAD2019-2026.zip` into:

```text
C:\Program Files\Autodesk\ApplicationPlugins\CADAI.bundle
```

To build the `.exe` installer locally with [Inno Setup 6](https://jrsoftware.org/isinfo.php):

```pwsh
pwsh -ExecutionPolicy Bypass -File .\build.ps1 -Publish
& "C:\Program Files (x86)\Inno Setup 6\ISCC.exe" .\installer\CADAI.iss
```

## Quick Start

1. Launch AutoCAD (2019-2026). The **CADAI** tab appears automatically on the Ribbon.
2. Click **Settings** on the Ribbon (or run `CADCHATCFG`), enter your OpenAI-compatible API Base URL, optional API Key, and click **Fetch Models** to select a model, then click **Save**.
3. Click **CAD AI Chat** on the Ribbon (or run `CADCHAT`) to open the chat window.
4. Type a natural-language instruction for the active drawing, for example:
   - `Inspect this drawing for issues and count entities per layer`
   - `Find missing SHX/TrueType fonts and replace them with available fonts`
   - `Export Layout1 to a high-resolution PDF and save the drawing`
5. Press `Ctrl+Z` in AutoCAD at any time to undo all drawing edits made in the last turn.

## Key Capabilities

### 1. Modal Guard & Auto-Handling (`CadAI.ModalAgent`)

During batch drawing edits or automated exports in AutoCAD, unexpected modal dialogs (such as missing-font prompts or confirmation boxes) can block the UI thread and stall the AI tool pipeline. `CadAI.ModalAgent` runs as an isolated watchdog process with three layers of protection:

- **Whitelist-first with hot reload**: Matches built-in and custom whitelist rules first. Rules edited under **Settings -> Modal Guard** are saved to `%APPDATA%\CADAI\AutoCAD\modal-agent.user.json` and hot-applied immediately.
- **Screenshot-assisted AI fallback**: Unmatched dialogs are sent over a named pipe with dialog text and a captured screenshot to the host AI for a safe decision (falling back to no-op on timeout).
- **Multi-layer safety gates**:
  - **File dialog protection**: Open/Save/Save As/Browse file pickers are never clicked automatically.
  - **Destructive button blocking**: AI decisions matching high-risk labels (`delete`, `remove`, `clear`, `overwrite`, `replace`, `discard`, `donotsave`, and Chinese equivalents) are automatically denied.
  - **Noise & loop guards**: Ignores IME/system noise windows and the main AutoCAD frame window, and caps auto-clicks per dialog (default: 3 attempts).

### 2. Voice Input (Offline Local / Whisper API)

Speak drawing or inspection instructions directly in the CAD chat panel:

- **How to use**: Click the voice button in the chat view to start recording/dictation, then click again to stop and insert the transcribed text into the input box (up to 120 seconds per capture).
- **Dual recognition modes** (switchable under **Settings -> Voice Input**, with built-in microphone and endpoint connectivity tests):
  - **Local offline (`local`)**: Uses Windows local offline speech recognition with no extra network or API key required.
  - **API transcription (`api`)**: Records locally and sends audio to an OpenAI/Whisper-compatible `/audio/transcriptions` endpoint (default model: `whisper-1`), supporting an independent base URL and `VoiceApiKey` encrypted at rest via Windows DPAPI (`CurrentUser`).

## AutoCAD Commands

| Command | Description |
|---|---|
| `CADCHAT` | Open or focus the CAD AI Chat window |
| `CADCHATCFG` | Open Settings (model endpoint, runtime parameters, voice input, modal guard) |
| `CADLANG` | Toggle UI language between English (`en-US`) and Simplified Chinese (`zh-CN`) |
| `CADWORKSPACE` | Open the local conversation workspace directory (`Documents\CADAI`) |
| `CADABOUT` | Open the About window |
| `CADRIBBON` | Manually reload the CADAI Ribbon tab |

## Configuration

- **User settings**: Stored at `%APPDATA%\CADAI\AutoCAD\ai-settings.json`. API keys (`ApiKey`, `VoiceApiKey`) are encrypted at rest with Windows DPAPI (`CurrentUser`).
- **Model configuration**: No default model is pre-selected. Configure your endpoint URL (for example `http://127.0.0.1:11434/v1` for Ollama or any OpenAI-compatible gateway) and fetch or enter a model ID in `CADCHATCFG`.
- **Reasoning loop guard**: Configurable under **Settings -> Runtime** (`AutoRetryOnReasoningLoop`, `MaxRepetitionRecoveryAttempts`).
- **ModalAgent rules**: Configurable under **Settings -> Modal Guard**. Custom whitelist rules are written to `%APPDATA%\CADAI\AutoCAD\modal-agent.user.json` and hot-applied immediately on save.
- **Voice input**: Supports offline Windows local speech recognition (`local`) and OpenAI/Whisper-compatible `/audio/transcriptions` endpoints (`api`).

## Repository Structure

```text
CADAI/
├── src/
│   ├── CadAI.Core          AI chat engine, streaming client, compaction, WPF UI, i18n
│   ├── CadAI.ModalAgent    Out-of-process AutoCAD modal dialog watchdog
│   ├── CadAI.Mcp.AutoCAD   In-process AutoCAD MCP tool engine (cad_* tools)
│   ├── CadAI.Host.AutoCAD  AutoCAD plugin entry, Ribbon, commands, About window
│   └── CadAI.Tests         xUnit test suite
├── skills/
│   └── dwgai/              AutoCAD domain skill pack loaded on demand
├── docs/
│   └── images/             Bilingual GUI screenshots
├── Directory.Build.props   Shared version and AutoCAD SDK reference resolution
├── build.ps1               Build, test, local bundle deploy, and release packaging script
└── CADAI.sln               Visual Studio solution
```

## Community & Support

- GitHub Issues & Pull Requests: [https://github.com/zly258/CADAI/issues](https://github.com/zly258/CADAI/issues)
- Author: [zly258](https://github.com/zly258)
- Sponsor: [Afdian](https://ifdian.net/order/create?user_id=3db8e630e6dc11f1b37452540025c377)

## Startup Notices, Updates & Sponsorship

- **Downloads**: [GitHub Releases](https://github.com/zly258/CADAI/releases) (primary) | [Gitee mirror](https://gitee.com/zhangly1403/CADAI) | [Baidu Netdisk (code: dnwm)](https://pan.baidu.com/s/{1iJSH0z4QNAA484NPdoNZqA}?pwd=dnwm)
- **Feedback**: [zhangly1403@qq.com](mailto:zhangly1403@qq.com)
- **Sponsor**: Alipay QR code (shown in the in-app About window) | [Afdian](https://ifdian.net/order/create?user_id=3db8e630e6dc11f1b37452540025c377)
- **Startup notice rules**: The sponsor prompt appears on first launch and at most once every 7 days. The "Don't show sponsor prompt again" checkbox only hides sponsor prompts; update notices still appear. You can re-enable prompts or click "Check now" in the About window. Offline/timeout failures are silent; only the GitHub Release API is requested, with no telemetry.

## License

This project is licensed under the [GNU General Public License v3.0 (GPL-3.0-only)](./LICENSE).
