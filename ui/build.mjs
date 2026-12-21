import * as esbuild from 'esbuild';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const __filename = fileURLToPath(import.meta.url);
const __dirname = path.dirname(__filename);

const built = await esbuild.build({
  entryPoints: [path.join(__dirname, 'app.ts')],
  bundle: true,
  format: 'iife',
  target: ['es2022'],
  minify: true,
  write: false,
});

const jsCode = built.outputFiles[0].text;

const html = `<!DOCTYPE html>
<html lang="zh-CN">
<head>
<meta charset="UTF-8" />
<meta name="viewport" content="width=device-width, initial-scale=1.0" />
<title>框选截图</title>
<style>
  *, *::before, *::after { box-sizing: border-box; }
  html, body {
    margin: 0;
    padding: 0;
    height: 100%;
    background: var(--color-background-primary, #111318);
    color: var(--color-text-primary, #f1f5f9);
    font-family: var(--font-sans, "Microsoft YaHei UI", system-ui, -apple-system, sans-serif);
    font-size: 13px;
    line-height: 1.45;
  }
  .container {
    display: flex;
    flex-direction: column;
    gap: 12px;
    padding: 14px;
    min-height: 100%;
  }
  .card {
    background: var(--color-background-secondary, rgba(255,255,255,0.04));
    border: 1px solid var(--color-border-primary, rgba(255,255,255,0.1));
    border-radius: 12px;
    padding: 12px;
    display: flex;
    flex-direction: column;
    gap: 10px;
  }
  .primary-btn {
    width: 100%;
    display: inline-flex;
    align-items: center;
    justify-content: center;
    gap: 8px;
    padding: 11px 16px;
    border: none;
    border-radius: 10px;
    background: linear-gradient(135deg, #0ea5e9, #2563eb);
    color: #ffffff;
    font-size: 14px;
    font-weight: 600;
    cursor: pointer;
    transition: transform 0.12s ease, opacity 0.15s ease, box-shadow 0.15s ease;
    box-shadow: 0 2px 10px rgba(37, 99, 235, 0.28);
  }
  .primary-btn:hover:not(:disabled) {
    opacity: 0.95;
    transform: translateY(-1px);
  }
  .primary-btn:active:not(:disabled) {
    transform: translateY(0);
  }
  .primary-btn:disabled {
    opacity: 0.65;
    cursor: wait;
  }
  .delay-row {
    display: flex;
    align-items: center;
    justify-content: space-between;
    gap: 8px;
  }
  .delay-label {
    color: var(--color-text-secondary, #94a3b8);
    font-size: 12px;
  }
  .segmented {
    display: inline-flex;
    background: var(--color-background-tertiary, rgba(0,0,0,0.2));
    border: 1px solid var(--color-border-primary, rgba(255,255,255,0.08));
    border-radius: 8px;
    padding: 2px;
    gap: 2px;
  }
  .seg-btn {
    border: none;
    background: transparent;
    color: var(--color-text-secondary, #94a3b8);
    padding: 4px 10px;
    border-radius: 6px;
    font-size: 12px;
    cursor: pointer;
    transition: background 0.12s, color 0.12s;
  }
  .seg-btn.active {
    background: var(--color-background-primary, #1e293b);
    color: var(--color-text-primary, #f8fafc);
    font-weight: 600;
  }
  .toggles-group {
    display: flex;
    flex-direction: column;
    gap: 8px;
    padding-top: 8px;
    border-top: 1px solid var(--color-border-primary, rgba(255,255,255,0.08));
  }
  .toggle-row {
    display: flex;
    align-items: center;
    justify-content: space-between;
    gap: 10px;
    cursor: pointer;
    user-select: none;
  }
  .toggle-text {
    display: flex;
    flex-direction: column;
    gap: 1px;
  }
  .toggle-title {
    font-size: 12.5px;
    color: var(--color-text-primary, #f1f5f9);
  }
  .toggle-sub {
    font-size: 11px;
    color: var(--color-text-secondary, #94a3b8);
  }
  .switch {
    position: relative;
    display: inline-block;
    width: 36px;
    height: 20px;
    flex-shrink: 0;
  }
  .switch input {
    opacity: 0;
    width: 0;
    height: 0;
    position: absolute;
  }
  .slider {
    position: absolute;
    inset: 0;
    border-radius: 999px;
    background: var(--color-background-tertiary, rgba(148,163,184,0.28));
    border: 1px solid var(--color-border-primary, rgba(255,255,255,0.12));
    transition: background 0.16s ease, border-color 0.16s ease;
  }
  .slider::before {
    content: "";
    position: absolute;
    width: 14px;
    height: 14px;
    left: 2px;
    top: 2px;
    border-radius: 50%;
    background: #ffffff;
    transition: transform 0.16s ease;
    box-shadow: 0 1px 2px rgba(0,0,0,0.3);
  }
  .switch input:checked + .slider {
    background: #0ea5e9;
    border-color: #0ea5e9;
  }
  .switch input:checked + .slider::before {
    transform: translateX(16px);
  }
  .switch input:disabled + .slider {
    opacity: 0.5;
    cursor: not-allowed;
  }
  .status-bar {
    padding: 8px 10px;
    border-radius: 8px;
    font-size: 12px;
    border: 1px solid var(--color-border-primary, rgba(255,255,255,0.1));
    background: var(--color-background-secondary, rgba(255,255,255,0.04));
    color: var(--color-text-secondary, #cbd5e1);
  }
  .status-bar[data-kind="success"] {
    border-color: var(--color-border-success, rgba(34,197,94,0.4));
    color: var(--color-text-success, #4ade80);
  }
  .status-bar[data-kind="error"] {
    border-color: var(--color-border-danger, rgba(239,68,68,0.45));
    color: var(--color-text-danger, #f87171);
  }
  .empty-state {
    text-align: center;
    padding: 28px 16px;
    border: 1px dashed var(--color-border-primary, rgba(255,255,255,0.14));
    border-radius: 12px;
    color: var(--color-text-secondary, #94a3b8);
    font-size: 12.5px;
  }
  .empty-state strong {
    display: block;
    color: var(--color-text-primary, #f1f5f9);
    margin-bottom: 6px;
    font-size: 13.5px;
  }
  .preview-frame {
    position: relative;
    border-radius: 10px;
    overflow: hidden;
    border: 1px solid var(--color-border-primary, rgba(255,255,255,0.12));
    background: repeating-conic-gradient(rgba(128,128,128,0.12) 0% 25%, transparent 0% 50%) 50% / 14px 14px;
    display: flex;
    align-items: center;
    justify-content: center;
    max-height: 320px;
  }
  .preview-frame img {
    display: block;
    max-width: 100%;
    max-height: 320px;
    object-fit: contain;
  }
  .meta-row {
    display: flex;
    align-items: center;
    justify-content: space-between;
    gap: 8px;
    font-size: 12px;
    color: var(--color-text-secondary, #94a3b8);
  }
  .meta-left {
    display: flex;
    align-items: center;
    gap: 8px;
    flex-wrap: wrap;
  }
  .size-tag {
    padding: 2px 7px;
    border-radius: 6px;
    background: var(--color-background-tertiary, rgba(255,255,255,0.08));
    color: var(--color-text-primary, #f1f5f9);
    font-weight: 600;
    font-variant-numeric: tabular-nums;
  }
  .ghost-btn {
    border: 1px solid var(--color-border-primary, rgba(255,255,255,0.14));
    background: transparent;
    color: var(--color-text-secondary, #cbd5e1);
    padding: 4px 9px;
    border-radius: 7px;
    font-size: 12px;
    cursor: pointer;
  }
  .ghost-btn:hover {
    color: var(--color-text-primary, #ffffff);
    background: var(--color-background-tertiary, rgba(255,255,255,0.08));
  }
  .attach-row {
    display: flex;
    align-items: center;
    justify-content: space-between;
    gap: 8px;
    padding: 8px 10px;
    border-radius: 8px;
    background: var(--color-background-tertiary, rgba(255,255,255,0.05));
    font-size: 12px;
  }
  .attach-badge[data-attached="true"] {
    color: var(--color-text-success, #4ade80);
    font-weight: 500;
  }
  .attach-badge[data-attached="false"] {
    color: var(--color-text-secondary, #94a3b8);
  }
  .send-row {
    display: flex;
    flex-direction: column;
    gap: 8px;
  }
  .note-input {
    width: 100%;
    padding: 8px 10px;
    border-radius: 8px;
    border: 1px solid var(--color-border-primary, rgba(255,255,255,0.14));
    background: var(--color-background-primary, #0f172a);
    color: var(--color-text-primary, #f8fafc);
    font-size: 12.5px;
    font-family: inherit;
    outline: none;
  }
  .note-input:focus {
    border-color: #38bdf8;
  }
  .send-btn {
    width: 100%;
    padding: 9px 14px;
    border-radius: 9px;
    border: 1px solid rgba(56, 189, 248, 0.35);
    background: rgba(14, 165, 233, 0.16);
    color: var(--color-text-primary, #f8fafc);
    font-size: 13px;
    font-weight: 600;
    cursor: pointer;
    transition: background 0.12s;
  }
  .send-btn:hover:not(:disabled) {
    background: rgba(14, 165, 233, 0.26);
  }
  .send-btn:disabled {
    opacity: 0.55;
    cursor: not-allowed;
  }
  .history-title {
    font-size: 12px;
    font-weight: 600;
    color: var(--color-text-secondary, #94a3b8);
  }
  .history-list {
    display: flex;
    flex-wrap: wrap;
    gap: 6px;
  }
  .history-item {
    display: inline-flex;
    align-items: center;
    gap: 6px;
    padding: 5px 9px;
    border-radius: 8px;
    border: 1px solid var(--color-border-primary, rgba(255,255,255,0.1));
    background: var(--color-background-primary, rgba(0,0,0,0.15));
    color: var(--color-text-secondary, #cbd5e1);
    font-size: 11.5px;
    cursor: pointer;
  }
  .history-item.active {
    border-color: #38bdf8;
    color: var(--color-text-primary, #ffffff);
  }
  .history-size { font-weight: 600; }
  .history-time { opacity: 0.75; }
  [hidden] { display: none !important; }
</style>
</head>
<body>
  <div class="container">
    <div class="card">
      <button id="snip-btn" class="primary-btn" type="button">
        <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">
          <path d="M6 2v14a2 2 0 0 0 2 2h14"/>
          <path d="M18 22V8a2 2 0 0 0-2-2H2"/>
        </svg>
        <span id="snip-btn-text">开始框选截图</span>
      </button>

      <div class="delay-row">
        <span class="delay-label">截屏延时（方便切窗口）</span>
        <div class="segmented" role="group" aria-label="截屏延时">
          <button type="button" class="seg-btn active" data-delay="0">立即</button>
          <button type="button" class="seg-btn" data-delay="2000">2 秒</button>
          <button type="button" class="seg-btn" data-delay="4000">4 秒</button>
        </div>
      </div>

      <div class="toggles-group">
        <label class="toggle-row" for="toggle-auto-open">
          <span class="toggle-text">
            <span class="toggle-title">打开面板时立即开始框选</span>
            <span class="toggle-sub">点“框选截图”直接截屏，按 Esc 取消即可留在面板</span>
          </span>
          <span class="switch">
            <input id="toggle-auto-open" type="checkbox" checked />
            <span class="slider"></span>
          </span>
        </label>

        <label class="toggle-row" for="toggle-hide-host">
          <span class="toggle-text">
            <span class="toggle-title">截屏时隐藏 Antigravity 窗口</span>
            <span class="toggle-sub">方便截取背后软件，截完或取消自动恢复</span>
          </span>
          <span class="switch">
            <input id="toggle-hide-host" type="checkbox" />
            <span class="slider"></span>
          </span>
        </label>

        <label id="auto-send-row" class="toggle-row" for="toggle-auto-send">
          <span class="toggle-text">
            <span class="toggle-title">截完自动发送到当前对话</span>
            <span class="toggle-sub">框选松手后立即发送，免去再点一次按钮</span>
          </span>
          <span class="switch">
            <input id="toggle-auto-send" type="checkbox" />
            <span class="slider"></span>
          </span>
        </label>
      </div>
    </div>

    <div id="status-bar" class="status-bar" hidden></div>

    <div id="empty-state" class="empty-state">
      <strong>点击上方按钮开始框选屏幕</strong>
      拖动鼠标选择任意区域，松开即完成截图。<br/>
      截完会自动复制到剪贴板，也可直接一键发送到当前对话。
    </div>

    <div id="preview-section" class="card" hidden>
      <div class="preview-frame">
        <img id="preview-img" alt="框选截图预览" />
      </div>

      <div class="meta-row">
        <div class="meta-left">
          <span id="meta-size" class="size-tag"></span>
          <span id="meta-time"></span>
        </div>
        <button id="delete-btn" type="button" class="ghost-btn">删除</button>
      </div>

      <div id="attach-row" class="attach-row" hidden>
        <span id="attach-badge" class="attach-badge"></span>
        <button id="attach-toggle-btn" type="button" class="ghost-btn"></button>
      </div>

      <div id="send-row" class="send-row" hidden>
        <input id="note-input" class="note-input" type="text" placeholder="附带说明（可选，例如：帮我看看这个报错）" />
        <button id="send-btn" type="button" class="send-btn">发送到当前对话</button>
      </div>
    </div>

    <div id="history-section" class="card" hidden>
      <div class="history-title">最近截图</div>
      <div id="history-list" class="history-list"></div>
    </div>
  </div>
  <script>${jsCode}</script>
</body>
</html>
`;

const outDir = path.join(__dirname, 'dist');
fs.mkdirSync(outDir, { recursive: true });
const outFile = path.join(outDir, 'app.html');
fs.writeFileSync(outFile, html, 'utf8');
console.log(`Built ${outFile} (${Buffer.byteLength(html, 'utf8')} bytes)`);
