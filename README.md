<div align="center">

<img src="assets/logo.svg" width="96" alt="Screen Snip logo" />

# Screen Snip for Antigravity & Multi-AI

### Press `Alt + A` → drag a box → the screenshot lands in Antigravity, DeepSeek Harness, or any AI app

</div>

<!-- Demo GIF: place at docs/demo.gif and uncomment -->
<!-- ![demo](docs/demo.gif) -->

---

## Why

Sending your screen to an AI desktop app used to take five steps:

> Press PrintScreen → save to Screenshots → back to chat → click attach → pick the file → send

With Screen Snip:

> **Press `Alt + A` → drag a box → release.** The screenshot is already pasted into the input box. Just hit Enter.

## What's New in v1.1.0 (Multi-AI Support)

| | |
| :--- | :--- |
| ⌨️ **Global `Alt + A` hotkey** | Works from any app without switching windows first |
| 🤖 **Multi-AI smart targeting** | Automatically detects active/recent **Antigravity, DeepSeek Harness, Claude, Cursor, Windsurf, Doubao, ChatGPT** windows — plus an "Active Window" mode for web AI chats in your browser |
| 🖱️ **Lossless region snip** | Freezes the screen across multi-monitor & high-DPI setups; `Esc` or right-click cancels |
| 📋 **Auto-paste into chat** | Brings your AI app back to front and pastes via `Ctrl + V` (also stays on clipboard) |
| 🙈 **Precision window hiding** | Temporarily hides only the target AI window while snipping, then restores it |
| 🔁 **Hotkey conflict fallback** | Automatically falls back to `Alt + Q` / `Ctrl + Shift + X` / `F1` if `Alt + A` is taken |
| 🧹 **Multi-host auto-exit** | Starts with Antigravity or DeepSeek Harness and exits cleanly within 1s once all connected AI hosts close |
| 🔌 **Standard stdio MCP server** | Expose clean `snip_region` and `get_screenshot` tools to DeepSeek Harness, Claude Desktop, Cursor, or any MCP client via `--generic` |

## Install

**Requires:** Windows 10 / 11, [Node.js](https://nodejs.org) 18+

### Option 1: Release package (recommended)

1. Download the latest `screen-snip-vX.X.X-windows.zip` from [Releases](https://github.com/shdajshdjk/antigravity-screen-snip/releases)
2. Unzip and double-click **`install.cmd`** (installs for Antigravity, and auto-configures **DeepSeek Harness** if detected)
3. Restart Antigravity or DeepSeek Harness, then press **`Alt + A`**

### Option 2: From source

Download this repo (**Code** → **Download ZIP**), unzip, and double-click **`install.cmd`**. The script builds and installs automatically.

### Option 3: Standalone mode (for Claude, Cursor, web ChatGPT/Gemini, etc.)

If you don't use Antigravity or DeepSeek Harness and want to pair Screen Snip directly with **Doubao, Claude Desktop, Cursor, or web ChatGPT / DeepSeek / Gemini**:

- Unzip the release package and double-click **`start-standalone.cmd`** to start the tray helper.
- Right-click the blue tray icon → **Paste Target**, and choose **Auto-detect AI window** or **Active window (web AI / any app)**, then press `Alt + A` anytime to snip and paste.

### Uninstall

Double-click **`uninstall.cmd`**, then restart Antigravity / DeepSeek Harness.

## Manual Setup for Other MCP Clients

`server/index.mjs` is a standard stdio MCP server. Passing `--generic` (or `--host=deepseek-harness`) exposes only the two core tools: `snip_region` (open region selector) and `get_screenshot` (read screenshot).

<details>
<summary>DeepSeek Harness manual config (<code>~/.dsh/profiles/desktop/cordis.patch.yml</code>)</summary>

```yaml
- id: mcp-screen-snip
  name: "@deepseek-ai/dsh-mcp-client"
  config:
    serverName: screen_snip
    transport: stdio
    command: node
    args:
      - C:/Users/<your-username>/.gemini/config/plugins/screen-snip/server/index.mjs
      - --data-dir=C:/Users/<your-username>/.gemini/antigravity/plugin_data/screen-snip
      - --plugin-root=C:/Users/<your-username>/.gemini/config/plugins/screen-snip
      - --host=deepseek-harness
```

</details>

<details>
<summary>Claude Desktop / Cursor / Codex generic MCP config</summary>

```json
{
  "mcpServers": {
    "screen-snip": {
      "command": "node",
      "args": [
        "C:/Users/<your-username>/.gemini/config/plugins/screen-snip/server/index.mjs",
        "--plugin-root=C:/Users/<your-username>/.gemini/config/plugins/screen-snip",
        "--generic"
      ]
    }
  }
}
```

</details>

## Usage

| Action | Description |
| :--- | :--- |
| `Alt + A` | Start region capture |
| Drag and release | Finish capture and auto-paste into the active/recent AI chat input |
| `Esc` or right-click | Cancel capture |
| Right-click blue tray icon | Switch target AI, change hotkey, toggle auto-paste/hide window, or exit |
| Type `/snip` or ask "take a screenshot" in chat | Have the AI trigger a region capture and view it directly |

## FAQ

**`Alt + A` does nothing?**
Another app (like WeChat or QQ) may own `Alt + A`. Screen Snip automatically switches to a fallback key; right-click the blue tray icon to check or change it.

**Antivirus false positive?**
Registering a global hotkey, simulating `Ctrl + V`, and hiding windows can trigger heuristic alerts on unsigned binaries. All source code is in [`src/`](src/) and you can compile locally with Option 2.

**Where are screenshots saved?**
Locally in `%USERPROFILE%\.gemini\antigravity\plugin_data\screen-snip\captures\`. Nothing is uploaded.

**macOS / Linux?**
Windows only for now.

## Project Structure

```text
src/SnipCapture.cs      Region capture app (screen freeze, selection overlay, precision window hiding, PNG save)
src/SnipHotkey.cs       Multi-AI tray hotkey helper (Alt + A, smart target detection, auto-paste, multi-host exit)
server/index.mjs        Standard MCP server (Antigravity full mode & generic minimal mode)
ui/                     Antigravity side-panel UI
skills/snip/            Antigravity skill instructions
scripts/                Build, install (multi-host aware), uninstall, and release packaging scripts
start-standalone.cmd    Standalone entry point (use Alt + A without an MCP host)
```

## Disclaimer

This is a community open-source project and is not affiliated with Google or DeepSeek.

## License

[MIT](LICENSE)
