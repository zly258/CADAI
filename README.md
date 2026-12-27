<h1 align="center">CADAI</h1>
<p align="center"><b>用自然语言处理 AutoCAD DWG：查图、文字批改、字体修复、几何绘制、标注、布局导出及 Excel/PDF 协作，带事务保护。</b></p>
<p align="center"><a href="./README.md">简体中文</a> · <a href="./README.en.md">English</a></p>
<p align="center">
  <a href="https://github.com/zly258/CADAI/releases/latest"><img src="https://img.shields.io/badge/Download-Windows%20x64-176c82?style=for-the-badge" alt="Download for Windows"></a>
  <img src="https://img.shields.io/badge/AutoCAD-2019--2026-546b85?style=for-the-badge" alt="AutoCAD 2019-2026">
  <a href="./LICENSE"><img src="https://img.shields.io/badge/License-GPL--3.0-60717f?style=for-the-badge" alt="GPL-3.0"></a>
</p>

<p align="center"><a href="./docs/images/social-preview-zh.png"><img src="./docs/images/social-preview-zh.png" width="820" alt="CADAI 实际对话与模型设置界面"></a></p>

在 AutoCAD 中反复检查图层、修复缺失字体、批量修改文字、绘制标注和出 PDF？CADAI 在 AutoCAD 内提供 AI 对话和进程内 DWG 工具。你可以使用自然语言选择、查询与修改当前图纸，并检查修改结果。

**适用对象**：使用 AutoCAD 2019–2026 的工程设计人员、CAD 二次开发人员；可配置本地 Ollama 或 OpenAI 兼容模型服务。插件免费开源，所选商业模型服务可能另有费用。

## 可以让它做什么

以下是可尝试的指令示例，不是虚构的运行结果：

| 场景 | 示例指令 |
|---|---|
| 查图与体检 | 检查当前 DWG，按图层统计实体数量并列出缺失字体。 |
| 文字和图块 | 将指定范围的 DN100 修改为 DN150，保留原文字高度和排版，修改前先列出对象。 |
| 几何与标注 | 根据指定坐标绘制轮廓并添加水平尺寸；先确认选择及单位。 |
| 布局和出图 | 检查选定布局的打印设置，导出 PDF。 |
| 批量自动化 | 对明确的文件目录执行指定检查或导出，先生成计划并记录失败项。 |

只需打开当前图纸，配置可用模型，运行 `CADCHAT`。修改图纸前建议从副本测试；CADAI 的 DWG 修改使用文档锁、事务及撤销机制，文件保存或对外输出不是简单的 CAD 撤销操作。模型接口配置决定数据是否在本地处理。

## 三步开始

1. [下载安装程序](https://github.com/zly258/CADAI/releases/latest)，关闭 AutoCAD 后安装。
2. 启动 AutoCAD，运行 `CADCHATCFG` 配置模型并测试连接。
3. 运行 `CADCHAT`，先尝试只读检查，再执行明确的修改或输出。

## 界面预览

| CAD 智能对话 | 设置（模型 / 运行参数 / 语音 / 弹窗守护） |
|---|---|
| [<img src="./docs/images/readme-preview/chat-zh.png" width="340" alt="CADAI 对话界面">](./docs/images/chat-zh.png) | [<img src="./docs/images/readme-preview/settings-zh.png" width="340" alt="CADAI 设置界面">](./docs/images/settings-zh.png) |

## 核心特性

| 特性 | 说明 |
|---|---|
| OpenAI 兼容对话内核 (`CadAI.Core`) | 支持任意 OpenAI 兼容网关与本地 Ollama，内置流式输出、模型与思考等级切换、长会话压缩、思考死循环纠偏、附件解析与双模式语音输入。 |
| 进程内 MCP 工具引擎 (`CadAI.Mcp.AutoCAD`) | 查图统计、字体修复、图层/图块/布局、几何绘制、工程标注、文字排版、Excel/PDF 读写等 `cad_*` 工具，配合工具面收窄与按需技能包。 |
| 进程外弹窗守护 (`CadAI.ModalAgent`) | 独立进程监控 AutoCAD 模态弹窗：白名单优先、AI 截图决策兜底，硬性拦截文件对话框与危险按钮，防止自动化执行卡死。 |
| 中英文双语界面 | Ribbon、对话、设置与关于窗口完整中/英切换，`CADLANG` 或 Ribbon 按钮实时生效。 |
| 多版本自动加载包 | 双目标框架（`net48` 适配 AutoCAD 2019-2024，`net8.0-windows` 适配 2025-2026），标准 `CADAI.bundle` 自动加载，密钥使用 DPAPI 加密。 |

## 架构概览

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

## 快速安装

**方式一：Windows 安装程序（推荐）**

从 [GitHub Releases](https://github.com/zly258/CADAI/releases/latest) 下载 `CADAI-Setup-v<版本>.exe` 并运行，自动部署 `CADAI.bundle` 到 `C:\Program Files\Autodesk\ApplicationPlugins\CADAI.bundle`。

**方式二：手动安装发布包**

解压 `CADAI-v<版本>-AutoCAD2019-2026.zip`，将 `CADAI.bundle` 复制到 `C:\Program Files\Autodesk\ApplicationPlugins\CADAI.bundle`。

**方式三：从源码构建**

需要 .NET SDK 8.0+ 与 PowerShell 7；构建前关闭 AutoCAD：

```pwsh
pwsh -ExecutionPolicy Bypass -File .\build.ps1            # 构建 + 测试 + 部署
pwsh -ExecutionPolicy Bypass -File .\build.ps1 -Publish   # 额外打包发布产物
pwsh -ExecutionPolicy Bypass -File .\build.ps1 -NoDeploy  # 仅构建与测试
```

**下载渠道**：[GitHub Releases](https://github.com/zly258/CADAI/releases/latest)（主）｜ [百度网盘（提取码 `dnwm`）](https://pan.baidu.com/s/1iJSH0z4QNAA484NPdoNZqA?pwd=dnwm) ｜ [Gitee 镜像](https://gitee.com/zhangly258/CADAI)

**环境要求**：Windows 10/11 x64；Autodesk AutoCAD 2019-2026。

## 常用命令

| 命令 | 说明 |
|---|---|
| `CADCHAT` | 打开或切换 CAD 智能对话窗口 |
| `CADCHATCFG` | 打开设置窗口（模型、运行参数、语音、弹窗守护） |
| `CADLANG` | 中 / 英文界面一键切换 |
| `CADWORKSPACE` | 打开本地对话工作区目录 |
| `CADABOUT` / `CADRIBBON` | 关于窗口 / 重新挂载 Ribbon |

## 文档导航

| 主题 | 内容 | 链接 |
|---|---|---|
| 重点功能说明 | 弹窗守护三层安全机制、语音输入双模式 | [docs/FEATURES.md](./docs/FEATURES.md) / [EN](./docs/FEATURES.en.md) |
| 配置说明 | 配置文件、DPAPI 加密、模型服务、重试与守护规则 | [docs/CONFIG.md](./docs/CONFIG.md) / [EN](./docs/CONFIG.en.md) |
| 仓库结构 | 源码目录与构建脚本说明 | 见下 |

```text
CADAI/
├── src/
│   ├── CadAI.Core          AI 对话内核、WPF 界面与国际化
│   ├── CadAI.ModalAgent    进程外模态弹窗看门狗
│   ├── CadAI.Mcp.AutoCAD   进程内 MCP 工具引擎
│   ├── CadAI.Host.AutoCAD  插件入口、Ribbon、命令与关于窗口
│   └── CadAI.Tests         xUnit 单元测试
├── skills/dwgai/           AutoCAD 领域技能包
├── docs/                   文档与界面截图
├── build.ps1               构建、测试、部署与打包脚本
└── CADAI.sln
```

## 赞助支持

如果这个工具有用，欢迎赞助支持作者持续维护。**完全自愿，不影响任何功能。**

<p align="center">
  <img src="./docs/images/alipay_qr.png" width="150" alt="支付宝扫码赞助">
</p>
<p align="center"><b>支付宝扫码赞助</b> ｜ <a href="https://ifdian.net/order/create?user_id=3db8e630e6dc11f1b37452540025c377">爱发电赞助</a></p>

- **问题反馈**：[zhangly1403@qq.com](mailto:zhangly1403@qq.com) ｜ [GitHub Issues](https://github.com/zly258/CADAI/issues)
- **启动提示规则**：首次启动显示赞助提示，之后每 7 天最多一次；勾选「不再显示赞助提示」仅关闭赞助提示，更新提示仍会正常显示；可在「关于」窗口中重新开启或手动检查更新；仅请求 GitHub Release API，无遥测。

## 开源许可

本项目基于 [GNU General Public License v3.0 (GPL-3.0-only)](./LICENSE) 开源。
