# CADAI 配置说明

[English](./CONFIG.en.md) | [返回 README](../README.md)

- **用户配置文件**：保存在 `%APPDATA%\CADAI\AutoCAD\ai-settings.json`，其中的 `ApiKey` 与 `VoiceApiKey` 使用 Windows DPAPI（`CurrentUser`）加密落盘。
- **模型服务配置**：不预设默认模型。请在 `CADCHATCFG` 中显式填写 API 地址（例如本地 Ollama `http://127.0.0.1:11434/v1` 或任意 OpenAI 兼容网关）并获取/选择模型。
- **思考死循环保护**：可在 **设置 -> 运行参数** 中开关自动重试并设置最大纠偏重试次数（`AutoRetryOnReasoningLoop`、`MaxRepetitionRecoveryAttempts`）。
- **弹窗守护规则**：可在 **设置 -> 弹窗守护** 中开关 ModalAgent 与 AI 安全决策，并维护自定义白名单规则；保存后写入 `%APPDATA%\CADAI\AutoCAD\modal-agent.user.json` 并立即热生效。
- **语音输入**：支持 Windows 本地离线语音识别（`local`）与 OpenAI/Whisper 兼容 `/audio/transcriptions` 接口（`api`）。
