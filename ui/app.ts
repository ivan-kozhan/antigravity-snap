import {
  App,
  applyDocumentTheme,
  applyHostStyleVariables,
} from '@modelcontextprotocol/ext-apps';

interface CaptureMeta {
  id: string;
  width: number;
  height: number;
  createdAt: string;
  clipboard?: boolean;
}

interface CaptureDetail extends CaptureMeta {
  dataUrl: string;
}

interface PanelSettings {
  autoCaptureOnOpen: boolean;
  autoSend: boolean;
  hideHost: boolean;
  delayMs: number;
}

interface PanelLaunchPayload {
  launchNonce?: string;
  captures?: CaptureMeta[];
  settings?: Partial<PanelSettings>;
}

const app = new App({ name: '框选截图', version: '1.0.0' }, {});

let captures: CaptureMeta[] = [];
let activeCapture: CaptureDetail | null = null;
let selectedDelayMs = 0;
let autoCaptureOnOpen = true;
let autoSend = false;
let hideHost = false;
let isCapturing = false;
let isSending = false;
let attachedId: string | null = null;
let statusMessage = '';
let statusKind: 'info' | 'success' | 'error' = 'info';

let canMessage = false;
let canUpdateContext = false;
let isInitialized = false;
let pendingLaunch: PanelLaunchPayload | null = null;
let lastHandledNonce: string | null = null;
let initialAutoCaptureTriggered = false;

const el = {
  snipBtn: document.getElementById('snip-btn') as HTMLButtonElement,
  snipBtnText: document.getElementById('snip-btn-text') as HTMLSpanElement,
  delayButtons: Array.from(document.querySelectorAll<HTMLButtonElement>('[data-delay]')),
  autoOpenToggle: document.getElementById('toggle-auto-open') as HTMLInputElement,
  hideHostToggle: document.getElementById('toggle-hide-host') as HTMLInputElement,
  autoSendRow: document.getElementById('auto-send-row') as HTMLLabelElement,
  autoSendToggle: document.getElementById('toggle-auto-send') as HTMLInputElement,
  statusBar: document.getElementById('status-bar') as HTMLDivElement,
  previewSection: document.getElementById('preview-section') as HTMLDivElement,
  emptyState: document.getElementById('empty-state') as HTMLDivElement,
  previewImg: document.getElementById('preview-img') as HTMLImageElement,
  metaSize: document.getElementById('meta-size') as HTMLSpanElement,
  metaTime: document.getElementById('meta-time') as HTMLSpanElement,
  attachRow: document.getElementById('attach-row') as HTMLDivElement,
  attachBadge: document.getElementById('attach-badge') as HTMLSpanElement,
  attachToggleBtn: document.getElementById('attach-toggle-btn') as HTMLButtonElement,
  sendRow: document.getElementById('send-row') as HTMLDivElement,
  noteInput: document.getElementById('note-input') as HTMLInputElement,
  sendBtn: document.getElementById('send-btn') as HTMLButtonElement,
  deleteBtn: document.getElementById('delete-btn') as HTMLButtonElement,
  historySection: document.getElementById('history-section') as HTMLDivElement,
  historyList: document.getElementById('history-list') as HTMLDivElement,
};

function formatTime(iso: string): string {
  try {
    const d = new Date(iso);
    return d.toLocaleTimeString('zh-CN', { hour: '2-digit', minute: '2-digit', second: '2-digit' });
  } catch {
    return '';
  }
}

function setStatus(msg: string, kind: 'info' | 'success' | 'error' = 'info') {
  statusMessage = msg;
  statusKind = kind;
  renderStatus();
}

function renderStatus() {
  if (!statusMessage) {
    el.statusBar.hidden = true;
    return;
  }
  el.statusBar.hidden = false;
  el.statusBar.textContent = statusMessage;
  el.statusBar.dataset.kind = statusKind;
}

function applySettings(s?: Partial<PanelSettings>) {
  if (!s) return;
  if (typeof s.autoCaptureOnOpen === 'boolean') autoCaptureOnOpen = s.autoCaptureOnOpen;
  if (typeof s.autoSend === 'boolean') autoSend = s.autoSend;
  if (typeof s.hideHost === 'boolean') hideHost = s.hideHost;
  if (typeof s.delayMs === 'number' && [0, 2000, 4000].includes(s.delayMs)) {
    selectedDelayMs = s.delayMs;
  }
}

async function persistSettings(partial: Partial<PanelSettings>) {
  try {
    await app.callServerTool({
      name: 'app_save_settings',
      arguments: partial as Record<string, unknown>,
    });
  } catch {
    // Non-fatal
  }
}

function render() {
  // Capture button state
  el.snipBtn.disabled = isCapturing;
  if (isCapturing) {
    el.snipBtnText.textContent =
      selectedDelayMs > 0
        ? `准备截图中（${selectedDelayMs / 1000}秒后冻结屏幕）…`
        : '请拖动鼠标框选区域（Esc / 右键取消）…';
  } else {
    el.snipBtnText.textContent = '开始框选截图';
  }

  for (const btn of el.delayButtons) {
    const val = Number(btn.dataset.delay || '0');
    btn.classList.toggle('active', val === selectedDelayMs);
    btn.disabled = isCapturing;
  }

  el.autoOpenToggle.checked = autoCaptureOnOpen;
  el.autoOpenToggle.disabled = isCapturing;

  el.hideHostToggle.checked = hideHost;
  el.hideHostToggle.disabled = isCapturing;

  el.autoSendRow.hidden = !canMessage;
  el.autoSendToggle.checked = autoSend;
  el.autoSendToggle.disabled = isCapturing;

  renderStatus();

  // Preview section
  if (activeCapture) {
    el.emptyState.hidden = true;
    el.previewSection.hidden = false;
    el.previewImg.src = activeCapture.dataUrl;
    el.metaSize.textContent = `${activeCapture.width} × ${activeCapture.height}`;
    el.metaTime.textContent = `${formatTime(activeCapture.createdAt)}${activeCapture.clipboard ? ' · 已复制剪贴板' : ''}`;

    // Context attachment bar
    el.attachRow.hidden = !canUpdateContext;
    const isAttached = attachedId === activeCapture.id;
    el.attachBadge.textContent = isAttached
      ? '已附加到下一条消息（直接打字发送即可）'
      : '未附加到下一条消息';
    el.attachBadge.dataset.attached = isAttached ? 'true' : 'false';
    el.attachToggleBtn.textContent = isAttached ? '取消附加' : '附加到下条消息';

    // Direct send bar
    el.sendRow.hidden = !canMessage;
    el.sendBtn.disabled = isSending || isCapturing;
    el.sendBtn.textContent = isSending ? '发送中…' : '发送到当前对话';
  } else {
    el.emptyState.hidden = false;
    el.previewSection.hidden = true;
  }

  // History list
  if (captures.length > 1) {
    el.historySection.hidden = false;
    el.historyList.innerHTML = '';
    for (const item of captures.slice(0, 8)) {
      const btn = document.createElement('button');
      btn.type = 'button';
      btn.className = 'history-item' + (activeCapture?.id === item.id ? ' active' : '');
      btn.innerHTML = `<span class="history-size">${item.width} × ${item.height}</span><span class="history-time">${formatTime(item.createdAt)}</span>`;
      btn.addEventListener('click', () => {
        void selectCapture(item.id);
      });
      el.historyList.appendChild(btn);
    }
  } else {
    el.historySection.hidden = true;
  }
}

async function attachCaptureToContext(capture: CaptureDetail | null) {
  if (!canUpdateContext) return;
  try {
    if (!capture) {
      await app.updateModelContext({ content: [] });
      attachedId = null;
    } else {
      await app.updateModelContext({
        content: [
          {
            type: 'text',
            text: `用户附加了一张框选截图（ID: ${capture.id}，尺寸: ${capture.width}×${capture.height}）。请调用 screen-snip 插件的 get_screenshot 工具（传入 id: "${capture.id}"）查看该截图内容。`,
          },
          {
            type: 'resource_link',
            uri: `snip://captures/${capture.id}`,
            name: `框选截图 (${capture.width}×${capture.height})`,
            mimeType: 'image/png',
          },
        ],
      });
      attachedId = capture.id;
    }
  } catch {
    // Host may disallow context update on some surfaces
  }
  render();
}

async function selectCapture(id: string) {
  try {
    const res = await app.callServerTool({
      name: 'app_get_capture',
      arguments: { id },
    });
    const sc = (res as { structuredContent?: { capture?: CaptureDetail } }).structuredContent;
    if (sc?.capture) {
      activeCapture = sc.capture;
      render();
    }
  } catch (err) {
    setStatus(`加载截图失败：${err instanceof Error ? err.message : String(err)}`, 'error');
  }
}

async function loadInitialState(initialCaptures?: CaptureMeta[], initialSettings?: Partial<PanelSettings>) {
  if (initialSettings) {
    applySettings(initialSettings);
  }
  if (initialCaptures) {
    captures = initialCaptures;
  } else {
    try {
      const res = await app.callServerTool({
        name: 'app_list_captures',
        arguments: {},
      });
      const sc = (res as {
        structuredContent?: { captures?: CaptureMeta[]; settings?: Partial<PanelSettings> };
      }).structuredContent;
      captures = sc?.captures ?? [];
      applySettings(sc?.settings);
    } catch {
      captures = [];
    }
  }
  if (captures.length > 0 && !activeCapture) {
    await selectCapture(captures[0].id);
  } else {
    render();
  }
}

async function handleSendToChat() {
  if (!activeCapture || !canMessage || isSending) return;
  isSending = true;
  render();

  const note = el.noteInput.value.trim();
  const promptText = note
    ? `${note}\n\n[已附框选截图 ID: ${activeCapture.id}，尺寸 ${activeCapture.width}×${activeCapture.height}，请调用 get_screenshot 查看图像]`
    : `请查看我刚框选的屏幕截图（ID: ${activeCapture.id}，尺寸 ${activeCapture.width}×${activeCapture.height}），调用 get_screenshot 查看图像并告诉我上面的内容或问题。`;

  try {
    // Clear any stale attached context pill before sending so old screenshots don't tag along
    if (attachedId !== null) {
      await attachCaptureToContext(null);
    }
    await app.sendMessage({
      role: 'user',
      content: [{ type: 'text', text: promptText }],
    });
    el.noteInput.value = '';
    setStatus('已发送到当前对话！', 'success');
  } catch (err) {
    setStatus(`发送失败：${err instanceof Error ? err.message : String(err)}`, 'error');
  } finally {
    isSending = false;
    render();
  }
}

async function handleSnip() {
  if (isCapturing) return;
  isCapturing = true;
  setStatus(
    selectedDelayMs > 0
      ? `将在 ${selectedDelayMs / 1000} 秒后冻结屏幕${hideHost ? '（已隐藏主窗口）' : ''}…`
      : '拖动鼠标框选任意区域，松开完成（Esc 或右键取消）',
    'info',
  );
  render();

  let shouldAutoSend = false;

  try {
    const res = await app.callServerTool({
      name: 'app_capture_region',
      arguments: {
        delayMs: selectedDelayMs,
        hideHost,
      },
    });
    const sc = (res as {
      structuredContent?: {
        status?: string;
        capture?: CaptureDetail;
        captures?: CaptureMeta[];
      };
    }).structuredContent;

    if (sc?.status === 'cancelled') {
      setStatus('已取消框选截图', 'info');
    } else if (sc?.capture) {
      activeCapture = sc.capture;
      if (sc.captures) captures = sc.captures;
      setStatus(
        `截图成功（${sc.capture.width}×${sc.capture.height}）${sc.capture.clipboard ? '，已复制剪贴板' : ''}`,
        'success',
      );
      if (autoSend && canMessage) {
        shouldAutoSend = true;
      } else {
        await attachCaptureToContext(sc.capture);
      }
    } else {
      setStatus('未获取到截图结果，请重试', 'error');
    }
  } catch (err) {
    setStatus(`截图失败：${err instanceof Error ? err.message : String(err)}`, 'error');
  } finally {
    isCapturing = false;
    render();
  }

  if (shouldAutoSend) {
    await handleSendToChat();
  }
}

async function handleLaunchPayload(sc: PanelLaunchPayload) {
  await loadInitialState(sc.captures, sc.settings);
  const nonce = sc.launchNonce || null;
  if (nonce && nonce === lastHandledNonce) return;
  if (nonce) lastHandledNonce = nonce;

  if (autoCaptureOnOpen && !isCapturing) {
    initialAutoCaptureTriggered = true;
    await handleSnip();
  }
}

async function handleDeleteActive() {
  if (!activeCapture) return;
  const deletingId = activeCapture.id;
  try {
    const res = await app.callServerTool({
      name: 'app_delete_capture',
      arguments: { id: deletingId },
    });
    const sc = (res as { structuredContent?: { captures?: CaptureMeta[] } }).structuredContent;
    captures = sc?.captures ?? [];
    if (attachedId === deletingId) {
      await attachCaptureToContext(null);
    }
    activeCapture = null;
    if (captures.length > 0) {
      await selectCapture(captures[0].id);
    } else {
      setStatus('已删除截图', 'info');
      render();
    }
  } catch (err) {
    setStatus(`删除失败：${err instanceof Error ? err.message : String(err)}`, 'error');
  }
}

// Event listeners
el.snipBtn.addEventListener('click', () => {
  void handleSnip();
});

for (const btn of el.delayButtons) {
  btn.addEventListener('click', () => {
    selectedDelayMs = Number(btn.dataset.delay || '0');
    render();
    void persistSettings({ delayMs: selectedDelayMs });
  });
}

el.autoOpenToggle.addEventListener('change', () => {
  autoCaptureOnOpen = el.autoOpenToggle.checked;
  render();
  void persistSettings({ autoCaptureOnOpen });
});

el.hideHostToggle.addEventListener('change', () => {
  hideHost = el.hideHostToggle.checked;
  render();
  void persistSettings({ hideHost });
});

el.autoSendToggle.addEventListener('change', () => {
  autoSend = el.autoSendToggle.checked;
  render();
  void persistSettings({ autoSend });
});

el.attachToggleBtn.addEventListener('click', () => {
  if (!activeCapture) return;
  if (attachedId === activeCapture.id) {
    void attachCaptureToContext(null);
  } else {
    void attachCaptureToContext(activeCapture);
  }
});

el.sendBtn.addEventListener('click', () => {
  void handleSendToChat();
});

el.noteInput.addEventListener('keydown', (e) => {
  if (e.key === 'Enter' && !e.shiftKey) {
    e.preventDefault();
    void handleSendToChat();
  }
});

el.deleteBtn.addEventListener('click', () => {
  void handleDeleteActive();
});

// Register MCP App handlers BEFORE connect()
app.ontoolresult = (result) => {
  const sc = (result as { structuredContent?: PanelLaunchPayload })?.structuredContent;
  if (!sc) return;
  if (!isInitialized) {
    pendingLaunch = sc;
    return;
  }
  void handleLaunchPayload(sc);
};

app.onhostcontextchanged = (ctx) => {
  if (ctx.theme) applyDocumentTheme(ctx.theme);
  if (ctx.styles?.variables) applyHostStyleVariables(ctx.styles.variables);
};

async function init() {
  render();
  await app.connect();

  const ctx = app.getHostContext();
  if (ctx?.theme) applyDocumentTheme(ctx.theme);
  if (ctx?.styles?.variables) applyHostStyleVariables(ctx.styles.variables);

  const caps = app.getHostCapabilities() as Record<string, unknown> | undefined;
  canMessage = Boolean(caps?.message);
  canUpdateContext = Boolean(caps?.updateModelContext);
  isInitialized = true;
  render();

  if (pendingLaunch) {
    const launch = pendingLaunch;
    pendingLaunch = null;
    await handleLaunchPayload(launch);
  } else {
    await loadInitialState();
    if (autoCaptureOnOpen && !initialAutoCaptureTriggered && !isCapturing) {
      initialAutoCaptureTriggered = true;
      await handleSnip();
    }
  }
}

void init();
