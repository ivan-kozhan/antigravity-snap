<div align="center">

<img src="assets/logo.svg" width="96" height="96" alt="Screen Snip logo" />

# Screen Snip for Antigravity & Multi-AI

**Press `Alt + A` → drag a box → annotate if needed → hit `Enter`.**  
Your screenshot lands directly in **Antigravity, DeepSeek Harness, Claude, Cursor, Windsurf, ChatGPT**, or any AI app.

<p>
  <img src="https://img.shields.io/badge/platform-Windows%2010%20%2F%2011-0ea5e9?style=flat-square&logo=windows&logoColor=white" alt="Windows 10 / 11" />
  <img src="https://img.shields.io/badge/node-%3E%3D18-339933?style=flat-square&logo=node.js&logoColor=white" alt="Node.js 18+" />
  <img src="https://img.shields.io/badge/MCP-stdio%20server-2563eb?style=flat-square" alt="MCP Server" />
  <img src="https://img.shields.io/badge/version-1.2.0-1e293b?style=flat-square" alt="Version 1.2.0" />
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-10b981?style=flat-square" alt="MIT License" /></a>
</p>

<p>
  <a href="#why">Why</a> ·
  <a href="#screenshots">Screenshots</a> ·
  <a href="#features">Features</a> ·
  <a href="#install">Install</a> ·
  <a href="#shortcuts--usage">Shortcuts</a> ·
  <a href="#manual-setup-for-other-mcp-clients">MCP Setup</a> ·
  <a href="#faq">FAQ</a>
</p>

<br />

<img src="docs/screenshots/capture-markup.png" width="880" alt="Screen Snip native capture overlay with inline markup tools — mosaic redaction, highlight rectangles, arrow callout, text annotation, and floating DPI-aware toolbar" />

<sub><i>Native capture overlay with inline markup — blur secrets with Mosaic, point out bugs with Arrows &amp; Text, then press Enter to paste straight into your AI chat.</i></sub>

</div>

---

## Why

Sending part of your screen to an AI desktop app used to take five steps:

> ~~Press PrintScreen → save to Screenshots → switch to chat → click attach → pick the file → send~~

With **Screen Snip**:

> **Press `Alt + A` → drag a box → annotate (optional) → press `Enter`.**  
> The flattened screenshot is copied to your clipboard and pasted straight into your AI chat input.

---

## Screenshots

<table>
  <tr>
    <td width="56%" valign="top" align="center">
      <img src="docs/screenshots/tray-menu.png" alt="System tray context menu with Multi-AI Paste Target submenu" />
      <br />
      <strong>Multi-AI System Tray Targeting</strong>
      <br />
      <sub>Auto-detects active/recent AI apps, pins a specific host, or targets any browser tab in standalone mode.</sub>
    </td>
    <td width="44%" valign="top" align="center">
      <img src="docs/screenshots/side-panel.png" width="320" alt="Antigravity Side Panel UI with capture controls, delay selector, preview, and capture history" />
      <br />
      <strong>Antigravity Side Panel</strong>
      <br />
      <sub>Delay capture (Now / 2s / 4s), hide host window, attach notes, and browse recent captures.</sub>
    </td>
  </tr>
</table>

---

## Features

| Feature | What it does |
| :--- | :--- |
| ⌨️ **Global `Alt + A` hotkey** | Trigger a capture from any app without switching windows first |
| ✏️ **Inline markup & redaction** | Floating DPI-aware toolbar with **Arrow**, **Rectangle**, **Pen**, **Text**, and **Mosaic blur**, 6 colors, S/M/L sizes, Undo/Redo, and 8-handle selection resize/move |
| 🤖 **Multi-AI smart targeting** | Auto-detects **Antigravity, DeepSeek Harness, Claude, Cursor, Windsurf, Doubao, ChatGPT** — plus **Active Window** mode for web AI chats in your browser |
| 🖱️ **Lossless region snip** | Freezes the screen across multi-monitor & high-DPI setups; layered `Esc` or right-click cancellation |
| 📋 **Auto-paste into chat** | Brings your AI app back to front and pastes via `Ctrl + V` (always stays on your clipboard too) |
| 🙈 **Precision window hiding** | Temporarily hides only the target AI window while snipping, then restores it cleanly |
| 🔁 **Hotkey conflict fallback** | Automatically falls back to `Alt + Q`, `Ctrl + Shift + X`, or `F1` if `Alt + A` is already taken |
| 🧹 **Multi-host auto-exit** | Starts with Antigravity or DeepSeek Harness and exits cleanly within 1s once all connected hosts close |
| 🔌 **Standard stdio MCP server** | Exposes clean `snip_region` and `get_screenshot` tools to DeepSeek Harness, Claude Desktop, Cursor, or any MCP client via `--generic` |

---

## Install

> [!NOTE]
> **Requirements:** Windows 10 / 11. Standalone capture (`Alt + A`) requires **zero Node.js**. [Node.js](https://nodejs.org) 18+ is only needed for MCP integrations (Antigravity, DeepSeek Harness, Claude Desktop, Cursor, Windsurf).

### Option 1: Windows Installer (recommended)

1. Download the latest **`ScreenSnip-Setup-vX.X.X.exe`** from [Releases](https://github.com/shdajshdjk/antigravity-screen-snip/releases).
2. Run the per-user installer (no administrator / UAC prompt required).
3. Choose which detected AI desktop apps to integrate, optionally enable Start with Windows, and press **`Alt + A`** anywhere.
4. You can manage AI integrations anytime from the tray icon (**AI Integrations...**) or the Start Menu (**Configure AI Integrations**).

### Option 2: Portable release package

1. Download the latest `screen-snip-vX.X.X-windows.zip` from [Releases](https://github.com/shdajshdjk/antigravity-screen-snip/releases).
2. Unzip and double-click **`ScreenSnip.exe`** to start in standalone mode (`Alt + A`).
3. To wire up MCP integrations (Antigravity, DeepSeek Harness, Claude, Cursor, Windsurf), right-click the tray icon → **AI Integrations...** and restart your AI app.

### Option 3: Build from source

Download this repository (**Code** → **Download ZIP**), unzip, and run:
- `scripts\build.ps1` to build the portable app into `dist\screen-snip\`, or
- `scripts\build-installer.ps1` (with Inno Setup 6) to build `dist\ScreenSnip-Setup-vX.X.X.exe`.

### Uninstall

- **Installer:** Uninstall **Screen Snip** from Windows **Settings → Apps → Installed apps** (automatically removes MCP registrations and asks before deleting saved screenshots).
- **Portable:** Run `ScreenSnip.exe --remove-all-integrations`, exit the tray app, and delete the unzipped folder.

---

## Shortcuts & Usage

### Global & Chat

| Action | Description |
| :--- | :--- |
| `Alt + A` | Start region capture from anywhere |
| Right-click blue tray icon | Switch Paste Target, change hotkey, toggle auto-paste, or exit |
| `/snip` or *"take a screenshot"* | Have the AI trigger a region capture and inspect the image directly via MCP |

### Capture Overlay & Inline Markup

| Key / Action | Description |
| :--- | :--- |
| Drag on frozen screen | Select capture region (drag handles or interior to resize / move) |
| `A` / `1` | Toggle **Arrow** tool (hold `Shift` to snap to 45°) |
| `R` / `2` | Toggle **Rectangle** tool (hold `Shift` for a square) |
| `P` / `3` | Toggle **Freehand Pen** tool |
| `T` / `4` | Toggle **Text** callout tool |
| `B` / `5` | Toggle **Mosaic** blur tool (great for redacting API keys & secrets) |
| `N` | Toggle **Chat Note** input (links note to screenshot via matching `#TAG` badge on the image and `[#TAG]` prefix in chat) |
| `Ctrl + Z` | Undo last annotation |
| `Ctrl + Y` or `Ctrl + Shift + Z` | Redo annotation |
| `Enter` or `Ctrl + C` | Confirm capture, copy flattened PNG to clipboard, and auto-paste |
| `Esc` or Right-click | Layered cancel: dismiss text → cancel stroke → exit tool → cancel capture |

> [!TIP]
> The floating toolbar is never included in the exported screenshot — only your selected region and annotations are flattened into the final PNG.

---

## Manual Setup for Other MCP Clients

`server/index.mjs` is a standard stdio MCP server. Passing `--generic` (or `--host=deepseek-harness`) exposes the two core tools: `snip_region` (open region selector) and `get_screenshot` (read screenshot).

<details>
<summary><strong>DeepSeek Harness</strong> manual config (<code>~/.dsh/profiles/desktop/cordis.patch.yml</code>)</summary>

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
<summary><strong>Claude Desktop / Cursor / Codex</strong> generic MCP config</summary>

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

---

## FAQ

<details>
<summary><strong><code>Alt + A</code> does nothing?</strong></summary>

Another app (such as WeChat or QQ) may already own `Alt + A`. Screen Snip automatically switches to a fallback shortcut (`Alt + Q`, `Ctrl + Shift + X`, or `F1`). Right-click the blue tray icon → **Change Hotkey** to view or switch it.

</details>

<details>
<summary><strong>Antivirus false positive?</strong></summary>

Registering a global hotkey, simulating `Ctrl + V`, and hiding windows can trigger heuristic alerts on unsigned binaries. All source code is in [`src/`](src/) and you can compile locally with [Option 2](#option-2-build-from-source).

</details>

<details>
<summary><strong>Where are screenshots saved?</strong></summary>

Locally in `%LOCALAPPDATA%\Screen Snip\captures\`. Nothing is uploaded unless you send it to your AI chat.

</details>

<details>
<summary><strong>macOS / Linux support?</strong></summary>

Windows 10 / 11 only for now.

</details>

---

## Disclaimer

This is a community open-source project and is not affiliated with Google or DeepSeek.
