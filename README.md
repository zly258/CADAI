<h1 align="center">CADAI</h1>

<p align="center">面向 Autodesk AutoCAD（2019-2026）的开源 AI 智能对话助手、弹窗看门狗与进程内 MCP 工具套件。</p>

<p align="center">
  <a href="./README.md">简体中文</a> | <a href="./README.en.md">English</a>
</p>

<p align="center">
  <a href="./LICENSE"><img src="https://img.shields.io/badge/License-GPL--3.0-22C55E?style=flat-square" alt="开源协议：GPL-3.0"></a> <img src="https://img.shields.io/badge/AutoCAD-2019--2026-0696D7?style=flat-square" alt="支持 AutoCAD 2019-2026"> <img src="https://img.shields.io/badge/.NET-4.8%20%7C%208.0-512BD4?style=flat-square" alt=".NET Framework 4.8 与 .NET 8.0"> <img src="https://img.shields.io/badge/Platform-Windows%20x64-0078D6?style=flat-square" alt="平台：Windows x64">
</p>

CADAI 将 AI 对话工作台直接嵌入 Autodesk AutoCAD 内部。用户可以通过自然语言完成当前 DWG 图纸的查图体检、缺失字体修复、文字批量修改、段落排版对齐、几何绘制与标注、Excel/PDF 读写以及布局导出 PDF。所有改图操作均带文档锁与事务保护，并在同一撤销组内执行，在 AutoCAD 中按一次 `Ctrl+Z` 即可还原整轮修改。

## 核心特性

| 特性 | 说明 |
|---|---|
| OpenAI 兼容对话内核 (`CadAI.Core`) | 支持任意 OpenAI 兼容网关与本地 Ollama 端点，内置流式输出、底部模型与思考等级快速切换、长会话上下文自动压缩、思考死循环自动纠偏重试、附件解析与双模式语音输入。 |
| 进程内 AutoCAD MCP 工具引擎 (`CadAI.Mcp.AutoCAD`) | 内置查图统计、字体排查修复、图层/图块/布局管理、几何绘制编辑、工程标注、文字排版及 Excel/PDF 读写等 `cad_*` 工具，结合工具面收窄策略（`CadToolScopePolicy`）与按需技能包（`skills/dwgai/`）提升调用准确率。 |
| 进程外弹窗守护 (`CadAI.ModalAgent`) | 解决 AutoCAD 模态弹窗阻塞主线程导致 AI 连续执行卡死的问题：独立进程监控弹窗，优先按可热生效白名单（`modal-agent.user.json`）安全应答，未命中时附带截图交由 AI 决策，并硬性拦截文件对话框与危险操作按钮。 |
| 中英文双语界面与 Ribbon 一键切换 | 覆盖 Ribbon 面板、对话窗口、设置窗口与关于窗口的完整中文（`zh-CN`）与英文（`en-US`）切换，点击 Ribbon 语言按钮或输入 `CADLANG` 即可实时生效。 |
| 多版本 AutoCAD 自动加载包 (`CadAI.Host.AutoCAD`) | 双目标框架构建（`net48` 适配 AutoCAD 2019-2024，`net8.0-windows` 适配 AutoCAD 2025-2026），以标准 `CADAI.bundle` 自动加载，本地 API 密钥使用 Windows DPAPI 加密存储。 |

## 界面预览

### CAD 智能对话

![CADAI 中文对话界面](./docs/images/chat-zh.png)

### 设置（模型配置、运行参数、语音输入、弹窗守护）

![CADAI 中文设置界面](./docs/images/settings-zh.png)

## 架构概览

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
│                  │ 进程内工具调度                     │ HTTPS / JSON     │
│                  ▼                                   ▼                  │
│  ┌────────────────────────────────┐   ┌──────────────────────────────┐  │
│  │       CadAI.Mcp.AutoCAD        │   │  OpenAI-Compatible / Ollama  │  │
│  │  cad_* Tools + skills/dwgai/   │   │  LLM & Speech API Endpoints  │  │
│  └───────────────┬────────────────┘   └──────────────────────────────┘  │
│                  │                                                      │
└──────────────────┼──────────────────────────────────────────────────────┘
                   │ 命名管道（AI 安全决策桥接）
                   ▼
┌─────────────────────────────────────────────────────────────────────────┐
│                    CadAI.ModalAgent (Out-of-Process)                    │
│  UI Automation 模态弹窗监控 + 自定义白名单规则 + modal-agent.user.json   │
└─────────────────────────────────────────────────────────────────────────┘
```

## 快速安装

### 环境要求

- Windows 10 / 11 (x64)
- Autodesk AutoCAD 2019-2026
- 从源码构建需安装 [.NET SDK 8.0+](https://dotnet.microsoft.com/download) 与 [PowerShell 7 (`pwsh`)](https://github.com/PowerShell/PowerShell)

### 从源码构建并本地安装

构建或部署前请先关闭 AutoCAD，避免 DLL 文件被占用：

```pwsh
# 构建 net48 + net8.0-windows、运行单元测试并部署 CADAI.bundle
pwsh -ExecutionPolicy Bypass -File .\build.ps1

# 构建、测试、部署并打包 dist/CADAI.bundle 与发布压缩包
pwsh -ExecutionPolicy Bypass -File .\build.ps1 -Publish

# 仅编译与测试（不部署到本机 AutoCAD）
pwsh -ExecutionPolicy Bypass -File .\build.ps1 -NoDeploy
```

部署脚本默认将插件安装到 `C:\Program Files\Autodesk\ApplicationPlugins\CADAI.bundle`（非管理员权限下自动回退至 `%APPDATA%\Autodesk\ApplicationPlugins\CADAI.bundle`），并自动清理重复安装包。

### Windows 安装程序（推荐）

从 [GitHub Releases](https://github.com/zly258/CADAI/releases) 下载 `CADAI-Setup-v1.0.1.exe` 并双击运行。安装程序会自动将 `CADAI.bundle` 部署至 `C:\Program Files\Autodesk\ApplicationPlugins\CADAI.bundle`，清理旧版重复副本与 AutoCAD 注册表缓存。

### 手动安装发布包

将 `CADAI-v1.0.1-AutoCAD2019-2026.zip` 解压后的 `CADAI.bundle` 目录复制到：

```text
C:\Program Files\Autodesk\ApplicationPlugins\CADAI.bundle
```

如需在本机通过 [Inno Setup 6](https://jrsoftware.org/isinfo.php) 重新打包 `.exe` 安装程序：

```pwsh
pwsh -ExecutionPolicy Bypass -File .\build.ps1 -Publish
& "C:\Program Files (x86)\Inno Setup 6\ISCC.exe" .\installer\CADAI.iss
```

## 快速开始

1. 启动 AutoCAD（2019-2026），顶部 Ribbon 自动加载 **CADAI** 页签。
2. 点击 Ribbon 中的 **设置**（或输入命令 `CADCHATCFG`），填写 OpenAI 兼容的 API 地址与可选密钥，点击 **获取可用模型** 点选模型后点击 **保存**。
3. 点击 **CAD 智能对话**（或输入命令 `CADCHAT`）打开对话窗口。
4. 直接用自然语言输入图纸指令，例如：
   - `检查当前图纸存在哪些问题，并统计各图层实体数量`
   - `排查当前图纸缺失的字体并自动替换为可用字体`
   - `将 Layout1 导出为高清 PDF 并保存当前图纸`
5. 对修改结果不满意时，在 AutoCAD 中按一次 `Ctrl+Z` 即可撤回整轮修改。

## 重点功能说明

### 1. 弹窗守护与自动处理（`CadAI.ModalAgent`）

在 AutoCAD 连续改图或自动导出过程中，缺失字体提示、确认提示等模态弹窗会阻塞主线程，导致 AI 工具调用卡死。`CadAI.ModalAgent` 作为独立看门狗进程运行，提供三层安全机制：

- **白名单优先与热生效**：优先匹配内置及用户自定义白名单规则；在 **设置 -> 弹窗守护** 中编辑并保存后写入 `%APPDATA%\CADAI\AutoCAD\modal-agent.user.json` 并立即热生效。
- **AI 辅助决策（带截图兜底）**：未命中白名单时，通过命名管道将弹窗文本与弹窗截图上报给宿主 AI 进行安全决策（超时默认保持不动作）。
- **多层安全闸门**：
  - **文件对话框硬保护**：打开、保存、另存、浏览等文件选择器永不自动点击。
  - **危险按钮拦截**：AI 决策命中“删除、移除、清除、覆盖、替换、放弃、不保存、重置”等高危词（及对应英文关键词）时自动拒绝执行。
  - **防误触与防死循环**：过滤输入法/系统噪声窗口与主框架窗口，限制同一弹窗最大自动点击次数（默认 3 次）。

### 2. 语音输入（本地离线 / Whisper API）

支持在 CAD 对话框中直接通过语音下达改图或查图指令：

- **使用方式**：在对话窗口点击语音按钮开始录音/听写，再次点击停止并自动将识别文本填入输入框（单次最长 120 秒）。
- **双识别模式**（在 **设置 -> 语音输入** 中切换并可测试麦克风/接口连通性）：
  - **本地离线模式（`local`）**：调用 Windows 本地离线语音识别引擎，无需额外网络与 API 密钥。
  - **接口转写模式（`api`）**：本地录音后调用 OpenAI / Whisper 兼容的 `/audio/transcriptions` 接口（默认模型 `whisper-1`）；可单独配置语音接口地址与 `VoiceApiKey`（使用 Windows DPAPI `CurrentUser` 加密存储）。

## AutoCAD 命令

| 命令 | 说明 |
|---|---|
| `CADCHAT` | 打开或切换 CAD 智能对话窗口 |
| `CADCHATCFG` | 打开设置窗口（模型配置、运行参数、语音输入、弹窗守护） |
| `CADLANG` | 在简体中文（`zh-CN`）与英文（`en-US`）界面之间一键切换 |
| `CADWORKSPACE` | 打开本地对话工作区目录（`Documents\CADAI`） |
| `CADABOUT` | 打开关于窗口 |
| `CADRIBBON` | 手动重新挂载 CADAI Ribbon 面板 |

## 配置说明

- **用户配置文件**：保存在 `%APPDATA%\CADAI\AutoCAD\ai-settings.json`，其中的 `ApiKey` 与 `VoiceApiKey` 使用 Windows DPAPI（`CurrentUser`）加密落盘。
- **模型服务配置**：不预设默认模型。请在 `CADCHATCFG` 中显式填写 API 地址（例如本地 Ollama `http://127.0.0.1:11434/v1` 或任意 OpenAI 兼容网关）并获取/选择模型。
- **思考死循环保护**：可在 **设置 -> 运行参数** 中开关自动重试并设置最大纠偏重试次数（`AutoRetryOnReasoningLoop`、`MaxRepetitionRecoveryAttempts`）。
- **弹窗守护规则**：可在 **设置 -> 弹窗守护** 中开关 ModalAgent 与 AI 安全决策，并维护自定义白名单规则；保存后写入 `%APPDATA%\CADAI\AutoCAD\modal-agent.user.json` 并立即热生效。
- **语音输入**：支持 Windows 本地离线语音识别（`local`）与 OpenAI/Whisper 兼容 `/audio/transcriptions` 接口（`api`）。

## 仓库结构

```text
CADAI/
├── src/
│   ├── CadAI.Core          AI 对话内核、流式客户端、上下文压缩、WPF 界面与国际化
│   ├── CadAI.ModalAgent    进程外 AutoCAD 模态弹窗看门狗
│   ├── CadAI.Mcp.AutoCAD   AutoCAD 进程内 MCP 工具引擎（cad_* 工具集）
│   ├── CadAI.Host.AutoCAD  AutoCAD 插件入口、Ribbon、命令与关于窗口
│   └── CadAI.Tests         xUnit 单元测试工程
├── skills/
│   └── dwgai/              AutoCAD 领域技能包（按需加载）
├── docs/
│   └── images/             中英文界面截图
├── Directory.Build.props   统一版本与 AutoCAD SDK 引用解析
├── build.ps1               构建、测试、本地 Bundle 部署与发布打包脚本
└── CADAI.sln               Visual Studio 解决方案
```

## 社区与支持

- GitHub Issues 与 Pull Requests：[https://github.com/zly258/CADAI/issues](https://github.com/zly258/CADAI/issues)
- 作者：[zly258](https://github.com/zly258)
- 赞助支持：[爱发电 (Afdian)](https://ifdian.net/order/create?user_id=3db8e630e6dc11f1b37452540025c377)

## 开源许可

本项目基于 [GNU General Public License v3.0 (GPL-3.0-only)](./LICENSE) 开源。

## 启动提示、更新与赞助

- **下载渠道**：[GitHub Releases](https://github.com/zly258/CADAI/releases)（主）｜ [Gitee 镜像](https://gitee.com/zhangly1403/CADAI) ｜ [百度网盘（提取码 dnwm）](https://pan.baidu.com/s/{1iJSH0z4QNAA484NPdoNZqA}?pwd=dnwm)
- **问题反馈**：[zhangly1403@qq.com](mailto:zhangly1403@qq.com)
- **赞助支持**：支付宝扫码赞助（程序内「关于」窗口展示二维码）｜ [爱发电](https://ifdian.net/order/create?user_id=3db8e630e6dc11f1b37452540025c377)
- **启动提示规则**：首次启动显示赞助提示，之后每 7 天最多一次；勾选「不再显示赞助提示」仅关闭赞助提示，更新提示仍会正常显示；可在「关于」窗口中重新开启自动提示，或点击「立即检查更新」手动检查；断网/超时静默跳过，仅请求 GitHub Release API，无遥测。

