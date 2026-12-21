---
name: snip
description: Trigger a Windows region screenshot and pass it directly to the AI, or open the Screen Snip side panel. Use when the user asks to take a region screenshot, snip the screen, mentions Alt + A screenshot capture, or uses /snip.
---

# Screen Snip

This skill works with the `screen-snip_snip` MCP server.

## 0. Most Common Method: Alt + A (No AI Needed)

Once the plugin starts, a hotkey helper runs in the system tray. Pressing `Alt + A` anywhere lets the user drag to select a region, and the screenshot is pasted automatically into the Antigravity chat input box.
If the user asks how to take a screenshot, tell them to press `Alt + A` first. If `Alt + A` is already taken by another app (such as WeChat), the helper automatically falls back to `Alt + Q` or another backup key; they can view or change it by right-clicking the tray icon.

## 1. Trigger a Region Screenshot Directly

When the user asks for an immediate screenshot (e.g. `/snip`, "take a region screenshot", "snip in 3 seconds"):

1. Call the MCP tool `snip_region` (pass `delayMs`, e.g. `3000`, if the user needs time to switch windows first).
2. The screen freezes with a selection overlay. The user drags to select a region and releases to finish (`Esc` or right-click cancels).
3. The tool returns the captured image directly. Analyze it according to the user's request. If cancelled, reply briefly that it was cancelled.

## 2. Open the Visual Snip Panel

When the user says "open the Screen Snip panel", call `open_snip_panel` (with `{}`) to open the Screen Snip UI in the right side panel.

## 3. View a Screenshot from the Panel

When a message references a screenshot ID (e.g. `snip_...`), call `get_screenshot` (pass `id`, or omit it for the latest capture) to retrieve the image and answer.
