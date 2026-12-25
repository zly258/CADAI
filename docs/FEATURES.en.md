# CADAI Key Capabilities

[简体中文](./FEATURES.md) | [Back to README](../README.en.md)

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
