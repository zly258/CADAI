<h1 align="center">CADAI</h1>
<p align="center"><b>Automate everyday AutoCAD drawing work with natural language: inspect DWGs, fix fonts, edit text in batches, draw and annotate geometry, export layouts and work with Excel/PDF using transaction-protected tools.</b></p>
<p align="center"><a href="./README.md">简体中文</a> · <a href="./README.en.md">English</a></p>
<p align="center">
  <a href="https://github.com/zly258/CADAI/releases/latest"><img src="https://img.shields.io/badge/Download-Windows%20x64-176c82?style=for-the-badge" alt="Download for Windows"></a>
  <img src="https://img.shields.io/badge/AutoCAD-2019--2026-546b85?style=for-the-badge" alt="AutoCAD 2019-2026">
  <a href="./LICENSE"><img src="https://img.shields.io/badge/License-GPL--3.0-60717f?style=for-the-badge" alt="GPL-3.0"></a>
</p>

<p align="center"><a href="./docs/images/social-preview-en.png"><img src="./docs/images/social-preview-en.png" width="820" alt="CADAI actual chat and model settings interface"></a></p>

Tired of manually auditing DWG files, fixing missing fonts, editing text, creating dimensions or plotting layouts? CADAI puts a chat workbench and in-process drawing tools inside AutoCAD, so you can inspect and modify the active drawing using natural-language instructions and deterministic CAD queries.

**For:** engineers, CAD users and AutoCAD developers on Windows with AutoCAD 2019–2026. Configure local Ollama or an OpenAI-compatible model endpoint. The plugin is open source; paid model providers may charge separately.

## Example tasks

These are proposed prompts, not fabricated execution results.

| Workflow | Example prompt |
|---|---|
| Inspect drawings | Audit the current DWG, count entities by layer and list missing fonts. |
| Text and blocks | Replace DN100 with DN150 in a selected region; preserve text height and show matched objects first. |
| Geometry and dimensions | Draw the outline using the supplied coordinates, then add a horizontal dimension. |
| Layout and delivery | Inspect the selected layout's plot settings and export a PDF. |
| Batch processing | Check drawings in a specified folder, make a plan first, and report failed files. |

Use CADAI on a drawing copy while learning. Drawing modifications use document locks, transactions and undo workflows; saved files or external PDF output cannot necessarily be reversed by CAD undo. Whether data stays on your computer depends on the configured model endpoint.

## Start in 3 steps

1. [Download the Windows installer](https://github.com/zly258/CADAI/releases/latest), close AutoCAD and install.
2. Launch AutoCAD, run `CADCHATCFG`, configure a model and test the connection.
3. Run `CADCHAT`. Start with a read-only drawing inspection before requesting edits or exports.

## Interface

| CAD AI Chat | Settings (model / runtime / voice / modal guard) |
|---|---|
| [<img src="./docs/images/readme-preview/chat-en.png" width="340" alt="CADAI chat">](./docs/images/chat-en.png) | [<img src="./docs/images/readme-preview/settings-en.png" width="340" alt="CADAI settings">](./docs/images/settings-en.png) |

## Highlights

| Feature | Description |
|---|---|
| OpenAI-compatible chat core (`CadAI.Core`) | Works with any OpenAI-compatible gateway and local Ollama: streaming output, model/reasoning-level switch, context compaction, reasoning-loop recovery, attachments and dual-mode voice input. |
| In-process MCP tool engine (`CadAI.Mcp.AutoCAD`) | `cad_*` tools for auditing, font repair, layers/blocks/layouts, geometry, dimensions, text layout and Excel/PDF I/O, with tool-scope narrowing and on-demand skill packs. |
| Out-of-process modal guard (`CadAI.ModalAgent`) | Monitors AutoCAD modal dialogs: whitelist first, AI screenshot-assisted decisions as fallback, hard blocks for file dialogs and dangerous buttons. |
| Bilingual UI | Full Chinese/English switching for Ribbon, chat, settings and About, live via `CADLANG` or the Ribbon button. |
| Multi-version bundle | Dual-target builds (`net48` for AutoCAD 2019-2024, `net8.0-windows` for 2025-2026) loaded as a standard `CADAI.bundle`; API keys encrypted with DPAPI. |

## Architecture

```mermaid
flowchart TB
    subgraph ACAD["Autodesk AutoCAD (2019-2026)"]
        Host["CadAI.Host.AutoCAD<br/>Ribbon / Commands / About"]
        Core["CadAI.Core (WPF)<br/>Chat / Settings / AgentSession / StreamClient"]
        Mcp["CadAI.Mcp.AutoCAD<br/>cad_* tools + skills/dwgai/"]
    end
    LLM["OpenAI-Compatible / Ollama<br/>LLM & Speech API"]
    Agent["CadAI.ModalAgent (out-of-process)<br/>UI Automation + whitelist rules"]
    Host --> Core
    Host --> Mcp
    Core -->|HTTPS / JSON| LLM
    Core -->|Named pipe| Agent
    Mcp --> Host
```

## Quick Install

**Option 1: Windows installer (recommended)**

Download `CADAI-Setup-v<version>.exe` from [GitHub Releases](https://github.com/zly258/CADAI/releases/latest) and run it; it deploys `CADAI.bundle` to `C:\Program Files\Autodesk\ApplicationPlugins\CADAI.bundle`.

**Option 2: Manual bundle install**

Extract `CADAI-v<version>-AutoCAD2019-2026.zip` and copy `CADAI.bundle` to `C:\Program Files\Autodesk\ApplicationPlugins\CADAI.bundle`.

**Option 3: Build from source**

Requires .NET SDK 8.0+ and PowerShell 7; close AutoCAD first:

```pwsh
pwsh -ExecutionPolicy Bypass -File .\build.ps1            # build + test + deploy
pwsh -ExecutionPolicy Bypass -File .\build.ps1 -Publish   # also package release artifacts
pwsh -ExecutionPolicy Bypass -File .\build.ps1 -NoDeploy  # build & test only
```

**Downloads**: [GitHub Releases](https://github.com/zly258/CADAI/releases/latest) (primary) | [Baidu Netdisk (code `dnwm`)](https://pan.baidu.com/s/1iJSH0z4QNAA484NPdoNZqA?pwd=dnwm) | [Gitee mirror](https://gitee.com/zhangly258/CADAI)

**Requirements**: Windows 10/11 x64; Autodesk AutoCAD 2019-2026.

## Common Commands

| Command | Purpose |
|---|---|
| `CADCHAT` | Open or focus the CAD AI chat window |
| `CADCHATCFG` | Open settings (model, runtime, voice, modal guard) |
| `CADLANG` | Toggle Chinese / English UI |
| `CADWORKSPACE` | Open the local chat workspace folder |
| `CADABOUT` / `CADRIBBON` | About window / remount Ribbon |

## Documentation

| Topic | Content | Link |
|---|---|---|
| Key capabilities | Modal guard safety layers, dual-mode voice input | [docs/FEATURES.en.md](./docs/FEATURES.en.md) / [中文](./docs/FEATURES.md) |
| Configuration | Config files, DPAPI encryption, model service, retry and guard rules | [docs/CONFIG.en.md](./docs/CONFIG.en.md) / [中文](./docs/CONFIG.md) |
| Repository layout | Source folders and build script | see below |

```text
CADAI/
├── src/
│   ├── CadAI.Core          AI chat core, WPF UI and i18n
│   ├── CadAI.ModalAgent    out-of-process modal guard
│   ├── CadAI.Mcp.AutoCAD   in-process MCP tool engine
│   ├── CadAI.Host.AutoCAD  plugin entry, Ribbon, commands, About
│   └── CadAI.Tests         xUnit test suite
├── skills/dwgai/           AutoCAD domain skill pack
├── docs/                   docs and UI screenshots
├── build.ps1               build, test, deploy and package script
└── CADAI.sln
```

## Sponsor

If this tool is useful, consider sponsoring the author to support ongoing maintenance. **Completely voluntary; no features are locked.**

<p align="center">
  <img src="./docs/images/alipay_qr.png" width="150" alt="Scan with Alipay to sponsor">
</p>
<p align="center"><b>Scan with Alipay to sponsor</b> | <a href="https://ifdian.net/order/create?user_id=3db8e630e6dc11f1b37452540025c377">Sponsor via Afdian</a></p>

- **Feedback**: [zhangly1403@qq.com](mailto:zhangly1403@qq.com) | [GitHub Issues](https://github.com/zly258/CADAI/issues)
- **Startup notice rules**: The sponsor prompt appears on first launch and at most once every 7 days. The "Don't show sponsor prompt again" checkbox only hides sponsor prompts; update notices still appear. Re-enable prompts or check manually in the About window. Only the GitHub Release API is requested; no telemetry.

## License

This project is licensed under the [GNU General Public License v3.0 (GPL-3.0-only)](./LICENSE).
