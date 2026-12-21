<div align="center">

<img src="assets/logo.svg" width="96" alt="Screen Snip logo" />

# Screen Snip for Antigravity & Multi-AI

### 按 `Alt + A` → 框选 → 截图自动贴进 Antigravity / DeepSeek Harness 等 AI 对话框
### Press `Alt + A` → drag a box → the screenshot lands in Antigravity, DeepSeek Harness, or any AI app

**中文** · [English](#english)

</div>

<!-- 演示动图：录好后放到 docs/demo.gif，再删掉这行注释两侧的符号 -->
<!-- ![demo](docs/demo.gif) -->

---

## 为什么做这个

以前想把屏幕内容发给 AI，要这样：

> 按截图键 → 保存到「屏幕截图」文件夹 → 回到对话框 → 点选择文件 → 找到那张图 → 发送

装了这个插件以后：

> **按 `Alt + A` → 拖一个框 → 松手。** 截图已经贴在输入框里了，直接回车发送。

## 功能亮点（v1.1.0 多 AI 通用版）

| | |
| :--- | :--- |
| ⌨️ **`Alt + A` 全局快捷键** | 在任何软件里都能用，不需要先切回 AI 窗口 |
| 🤖 **智能适配多款 AI 软件** | 自动识别当前或最近使用的 **Antigravity、DeepSeek Harness、Claude、Cursor、Windsurf、豆包、ChatGPT** 等桌面客户端；也支持「贴回任意当前窗口（网页 AI 也能用）」 |
| 🖱️ **原生无损框选** | 屏幕冻结后拖动鼠标框选，`Esc` 或右键取消，支持多显示器和高分屏 DPI 缩放 |
| 📋 **自动贴进对话框** | 松手后自动切回目标 AI 窗口并 `Ctrl + V` 粘贴，同时保留在剪贴板 |
| 🙈 **精准隐藏目标 AI 窗口** | 截被挡住的软件时只隐藏正在使用的 AI 窗口，截完或取消立刻恢复 |
| 🔁 **快捷键冲突自动处理** | `Alt + A` 被微信/QQ 占用时自动切换 `Alt + Q` 等备用键，右键托盘可随时改键 |
| 🧹 **多宿主智能退出** | 随 Antigravity / DeepSeek Harness 自动启动，所有已连接的 AI 关闭后 1 秒内自动退出 |
| 🔌 **标准 MCP 工具支持** | 支持在 Antigravity（`/snip`）和 DeepSeek Harness / Claude / Cursor 等 MCP 客户端中让 AI 主动调用 `snip_region` 截屏看图 |

## 安装

**需要：** Windows 10 / 11、[Node.js](https://nodejs.org) 18 或更高版本

### 方式一：下载安装包（推荐）

1. 到 [Releases](https://github.com/shdajshdjk/antigravity-screen-snip/releases) 下载最新的 `screen-snip-vX.X.X-windows.zip`
2. 解压，双击 **`install.cmd`**（会自动安装到 Antigravity；如果检测到本机装了 **DeepSeek Harness**，也会一并自动接入）
3. 重启 Antigravity 或 DeepSeek Harness，按 **`Alt + A`** 试试

### 方式二：从源码安装

下载本仓库（绿色 **Code** 按钮 → **Download ZIP**），解压后双击 **`install.cmd`**，脚本会自动编译并安装。

### 方式三：独立模式（给其他 AI 或网页版 AI 使用）

如果你不用 Antigravity / DeepSeek Harness，想直接配合 **豆包、Claude Desktop、Cursor、浏览器网页版 ChatGPT / DeepSeek / Gemini** 使用：

- 下载安装包解压后，直接双击 **`start-standalone.cmd`** 启动托盘助手；
- 右键托盘蓝色小图标 → **「截图粘贴目标」**，选择 **「自动识别 AI 窗口」** 或 **「贴回当前所在窗口（通用/网页 AI）」** 即可随时按 `Alt + A` 框选贴图。

### 卸载

双击 **`uninstall.cmd`**，然后重启 Antigravity / DeepSeek Harness。

## 其他 MCP 客户端手动接入

本插件的 `server/index.mjs` 是标准 stdio MCP 服务器。传入 `--generic`（或 `--host=deepseek-harness`）时，仅暴露精简的两个工具：`snip_region`（弹出框选截图）和 `get_screenshot`（读取截图）。

<details>
<summary>DeepSeek Harness 手动配置示例（<code>~/.dsh/profiles/desktop/cordis.patch.yml</code>）</summary>

```yaml
- id: mcp-screen-snip
  name: "@deepseek-ai/dsh-mcp-client"
  config:
    serverName: screen_snip
    transport: stdio
    command: node
    args:
      - C:/Users/<你的用户名>/.gemini/config/plugins/screen-snip/server/index.mjs
      - --data-dir=C:/Users/<你的用户名>/.gemini/antigravity/plugin_data/screen-snip
      - --plugin-root=C:/Users/<你的用户名>/.gemini/config/plugins/screen-snip
      - --host=deepseek-harness
```

</details>

<details>
<summary>Claude Desktop / Cursor / Codex 等通用 MCP 客户端配置示例</summary>

```json
{
  "mcpServers": {
    "screen-snip": {
      "command": "node",
      "args": [
        "C:/Users/<你的用户名>/.gemini/config/plugins/screen-snip/server/index.mjs",
        "--plugin-root=C:/Users/<你的用户名>/.gemini/config/plugins/screen-snip",
        "--generic"
      ]
    }
  }
}
```

</details>

## 使用

| 操作 | 说明 |
| :--- | :--- |
| `Alt + A` | 开始框选截图 |
| 拖动鼠标后松开 | 完成截图，自动贴进当前/最近使用的 AI 输入框 |
| `Esc` 或鼠标右键 | 取消截图 |
| 右键托盘蓝色图标 | 切换粘贴目标 AI、换快捷键、开关自动粘贴/隐藏窗口、退出 |
| 在对话中输入 `/snip` 或说“帮我框选截图” | 让 AI 主动触发框选并直接看图 |

## 常见问题

**按 `Alt + A` 没反应？**
可能被微信/QQ 等软件占用了。插件会自动换成备用键，右键托盘图标就能看到当前用的是哪个键，也可以在那里手动切换。

**杀毒软件报毒？**
插件会注册全局快捷键、模拟按 `Ctrl + V`、临时隐藏窗口，这些行为容易被误判，而且 exe 没有代码签名。所有源码都在 [`src/`](src/) 目录里，你可以自行检查或用「方式二」本地编译。

**截图存在哪里？**
`%USERPROFILE%\.gemini\antigravity\plugin_data\screen-snip\captures\`，只在本地保存，不会上传到任何地方。

**支持 macOS / Linux 吗？**
目前只支持 Windows。

## 项目结构

```text
src/SnipCapture.cs      框选截图程序（屏幕冻结、框选遮罩、精准隐藏窗口、保存 PNG）
src/SnipHotkey.cs       多 AI 托盘快捷键助手（Alt + A、智能目标识别、自动粘贴、多宿主退出）
server/index.mjs        标准 MCP 服务（支持 Antigravity 完整模式 & 通用精简模式）
ui/                     Antigravity 右侧面板界面
skills/snip/            Antigravity 技能说明
scripts/                构建、安装（自动适配多宿主）、卸载、打包脚本
start-standalone.cmd    独立运行入口（无需 MCP 宿主也可使用 Alt + A）
```

## 声明

本项目是社区制作的开源插件，与 Google、DeepSeek 等官方无关。

## 许可证

[MIT](LICENSE)

---

<a id="english"></a>

<div align="center">

## English

</div>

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

Download this repo (**Code** → **Download ZIP**), unzip, and double-click **`install.cmd`**.

### Option 3: Standalone mode (for Claude, Cursor, web ChatGPT/Gemini, etc.)

Unzip the release package and double-click **`start-standalone.cmd`**. Right-click the blue tray icon to choose your target mode (**Auto-detect AI**, **Active Window**, or **Clipboard only**).

### Uninstall

Double-click **`uninstall.cmd`**, then restart Antigravity / DeepSeek Harness.

## FAQ

**`Alt + A` does nothing?**
Another app (like WeChat) may own `Alt + A`. Screen Snip automatically switches to a fallback key; right-click the blue tray icon to check or change it.

**Antivirus false positive?**
Registering a global hotkey, simulating `Ctrl + V`, and hiding windows can trigger heuristic alerts on unsigned binaries. All source code is in [`src/`](src/) and you can compile locally with Option 2.

**Where are screenshots saved?**
Locally in `%USERPROFILE%\.gemini\antigravity\plugin_data\screen-snip\captures\`. Nothing is uploaded.

**macOS / Linux?**
Windows only for now.

## Disclaimer

This is a community open-source project and is not affiliated with Google or DeepSeek.

## License

[MIT](LICENSE)
