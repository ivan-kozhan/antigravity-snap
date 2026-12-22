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
  note?: string;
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

const app = new App({ name: 'Screen Snip', version: '1.0.0' }, {});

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
    return d.toLocaleTimeString('en-US', { hour: '2-digit', minute: '2-digit', second: '2-digit' });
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
        ? `Preparing capture (freezing screen in ${selectedDelayMs / 1000}s)…`
        : 'Drag to select region (Esc / right-click to cancel)…';
  } else {
    el.snipBtnText.textContent = 'Start Region Capture';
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
    el.metaTime.textContent = `${formatTime(activeCapture.createdAt)}${activeCapture.clipboard ? ' · Copied to clipboard' : ''}`;

    // Context attachment bar
    el.attachRow.hidden = !canUpdateContext;
    const isAttached = attachedId === activeCapture.id;
    el.attachBadge.textContent = isAttached
      ? 'Attached to next message (just type and send)'
      : 'Not attached to next message';
    el.attachBadge.dataset.attached = isAttached ? 'true' : 'false';
    el.attachToggleBtn.textContent = isAttached ? 'Detach' : 'Attach to next message';

    // Direct send bar
    el.sendRow.hidden = !canMessage;
    el.sendBtn.disabled = isSending || isCapturing;
    el.sendBtn.textContent = isSending ? 'Sending…' : 'Send to Current Chat';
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
      const notePart = capture.note ? ` User note: ${capture.note}` : '';
      await app.updateModelContext({
        content: [
          {
            type: 'text',
            text: `The user attached a region screenshot (ID: ${capture.id}, size: ${capture.width}×${capture.height}).${notePart} Please call the screen-snip plugin's get_screenshot tool (with id: "${capture.id}") to view it.`,
          },
          {
            type: 'resource_link',
            uri: `snip://captures/${capture.id}`,
            name: `Screen Snip (${capture.width}×${capture.height})`,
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
      if (sc.capture.note && !el.noteInput.value.trim()) {
        el.noteInput.value = sc.capture.note;
      }
      render();
    }
  } catch (err) {
    setStatus(`Failed to load screenshot: ${err instanceof Error ? err.message : String(err)}`, 'error');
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
    ? `${note}\n\n[Attached region screenshot ID: ${activeCapture.id}, size ${activeCapture.width}×${activeCapture.height}. Please call get_screenshot to view the image.]`
    : `Please view the region screenshot I just captured (ID: ${activeCapture.id}, size ${activeCapture.width}×${activeCapture.height}). Call get_screenshot to inspect it and describe what you see or help with the issue.`;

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
    setStatus('Sent to current chat!', 'success');
  } catch (err) {
    setStatus(`Failed to send: ${err instanceof Error ? err.message : String(err)}`, 'error');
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
      ? `Freezing screen in ${selectedDelayMs / 1000}s${hideHost ? ' (host window hidden)' : ''}…`
      : 'Drag to select any region, release to capture (Esc or right-click to cancel)',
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
      setStatus('Region capture cancelled', 'info');
    } else if (sc?.capture) {
      activeCapture = sc.capture;
      if (sc.captures) captures = sc.captures;
      if (sc.capture.note) {
        el.noteInput.value = sc.capture.note;
      }
      setStatus(
        `Captured (${sc.capture.width}×${sc.capture.height})${sc.capture.clipboard ? ' · copied to clipboard' : ''}`,
        'success',
      );
      if (autoSend && canMessage) {
        shouldAutoSend = true;
      } else {
        await attachCaptureToContext(sc.capture);
      }
    } else {
      setStatus('No screenshot result returned. Please try again.', 'error');
    }
  } catch (err) {
    setStatus(`Capture failed: ${err instanceof Error ? err.message : String(err)}`, 'error');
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
      setStatus('Screenshot deleted', 'info');
      render();
    }
  } catch (err) {
    setStatus(`Delete failed: ${err instanceof Error ? err.message : String(err)}`, 'error');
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
