---
name: snip
description: Trigger a Windows region screenshot (single or multiple snap areas) and pass it directly to the AI. Use when the user asks to take a region screenshot, snip the screen, mentions Alt + A screenshot capture, or uses /snip.
---

# Screen Snip

This skill works with the `screen-snip_snip` MCP server.

## 0. Most Common Method: Alt + A (No AI Needed)

Once the plugin starts, a hotkey helper runs in the system tray. Pressing `Alt + A` anywhere lets the user drag to select one or more regions, and the screenshots are pasted automatically into the Antigravity chat input box.
If the user asks how to take a screenshot, tell them to press `Alt + A` first. If `Alt + A` is already taken by another app (such as WeChat), the helper automatically falls back to `Alt + Q` or another backup key; they can view or change it by right-clicking the tray icon.

## 1. Trigger a Region Screenshot Directly

When the user asks for an immediate screenshot (e.g. `/snip`, "take a region screenshot", "snip in 3 seconds"):

1. Call the MCP tool `snip_region` (pass `delayMs`, e.g. `3000`, if the user needs time to switch windows first).
2. The screen freezes with a selection overlay. The user drags to select one or more regions (up to 10) and presses `Enter` to confirm (`Esc` or right-click cancels).
3. The tool returns all captured images directly. Analyze them according to the user's request. If cancelled, reply briefly that it was cancelled.

## 2. View a Recent Screenshot

When a message references a screenshot ID (e.g. `snip_...`), call `get_screenshot` (pass `id`, or omit it for the latest capture) to retrieve the image and answer.
