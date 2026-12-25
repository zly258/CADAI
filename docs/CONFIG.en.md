# CADAI Configuration

[简体中文](./CONFIG.md) | [Back to README](../README.en.md)

- **User settings**: Stored at `%APPDATA%\CADAI\AutoCAD\ai-settings.json`. API keys (`ApiKey`, `VoiceApiKey`) are encrypted at rest with Windows DPAPI (`CurrentUser`).
- **Model configuration**: No default model is pre-selected. Configure your endpoint URL (for example `http://127.0.0.1:11434/v1` for Ollama or any OpenAI-compatible gateway) and fetch or enter a model ID in `CADCHATCFG`.
- **Reasoning loop guard**: Configurable under **Settings -> Runtime** (`AutoRetryOnReasoningLoop`, `MaxRepetitionRecoveryAttempts`).
- **ModalAgent rules**: Configurable under **Settings -> Modal Guard**. Custom whitelist rules are written to `%APPDATA%\CADAI\AutoCAD\modal-agent.user.json` and hot-applied immediately on save.
- **Voice input**: Supports offline Windows local speech recognition (`local`) and OpenAI/Whisper-compatible `/audio/transcriptions` endpoints (`api`).
