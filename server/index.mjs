import { Server } from '@modelcontextprotocol/sdk/server/index.js';
import { StdioServerTransport } from '@modelcontextprotocol/sdk/server/stdio.js';
import {
  CallToolRequestSchema,
  ListResourcesRequestSchema,
  ListResourceTemplatesRequestSchema,
  ListToolsRequestSchema,
  ReadResourceRequestSchema,
} from '@modelcontextprotocol/sdk/types.js';
import { spawn } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import crypto from 'node:crypto';
import { fileURLToPath } from 'node:url';

const __filename = fileURLToPath(import.meta.url);
const __dirname = path.dirname(__filename);

function getArg(prefix, fallback) {
  const found = process.argv.find((a) => a.startsWith(prefix));
  return found ? found.slice(prefix.length) : fallback;
}

const PLUGIN_ROOT = getArg('--plugin-root=', path.resolve(__dirname, '..'));
const DEFAULT_DATA_DIR = path.join(process.env.LOCALAPPDATA || os.tmpdir(), 'Screen Snip');
const DATA_DIR = getArg('--data-dir=', DEFAULT_DATA_DIR);
const HOST_KIND = getArg('--host=', process.argv.includes('--generic') ? 'generic' : 'antigravity').toLowerCase();
const IS_ANTIGRAVITY_HOST = HOST_KIND === 'antigravity';
const REPLACE_HOTKEY = process.argv.includes('--replace-hotkey');
const CAPTURES_DIR = path.join(DATA_DIR, 'captures');
const HOSTS_DIR = path.join(DATA_DIR, 'hosts');
const INDEX_PATH = path.join(DATA_DIR, 'captures.json');
const SETTINGS_PATH = path.join(DATA_DIR, 'settings.json');
const CAPTURE_EXE = path.join(PLUGIN_ROOT, 'bin', 'snip-capture.exe');
const ROOT_HOTKEY_EXE = path.join(PLUGIN_ROOT, 'ScreenSnip.exe');
const HOTKEY_EXE = fs.existsSync(ROOT_HOTKEY_EXE)
  ? ROOT_HOTKEY_EXE
  : path.join(PLUGIN_ROOT, 'bin', 'snip-hotkey.exe');
const APP_HTML_PATH = path.join(PLUGIN_ROOT, 'ui', 'dist', 'app.html');
const APP_URI = 'ui://screen-snip/app.html';
const MAX_CAPTURES = 20;

const HOST_HIDE_PROCESS_MAP = {
  antigravity: 'antigravity',
  'deepseek-harness': 'deepseek harness',
  claude: 'claude',
  cursor: 'cursor',
  windsurf: 'windsurf',
  doubao: 'doubao',
};

const DEFAULT_SETTINGS = {
  autoCaptureOnOpen: true,
  autoSend: false,
  hideHost: false,
  delayMs: 0,
};

fs.mkdirSync(CAPTURES_DIR, { recursive: true });
fs.mkdirSync(HOSTS_DIR, { recursive: true });

const HOST_REG_FILE = path.join(HOSTS_DIR, `${process.pid}.json`);

function registerHostPid() {
  try {
    fs.mkdirSync(HOSTS_DIR, { recursive: true });
    fs.writeFileSync(
      HOST_REG_FILE,
      JSON.stringify({ pid: process.pid, host: HOST_KIND, startedAt: new Date().toISOString() }),
      'utf8',
    );
  } catch {
    // Non-fatal
  }
}

function unregisterHostPid() {
  try {
    if (fs.existsSync(HOST_REG_FILE)) fs.unlinkSync(HOST_REG_FILE);
  } catch {
    // Ignore
  }
}

registerHostPid();
process.on('exit', unregisterHostPid);
process.on('SIGINT', () => {
  unregisterHostPid();
  process.exit(0);
});
process.on('SIGTERM', () => {
  unregisterHostPid();
  process.exit(0);
});

function ensureHotkeyDaemon() {
  try {
    if (process.env.SCREEN_SNIP_NO_HOTKEY === '1') return;
    if (!fs.existsSync(HOTKEY_EXE)) return;
    const daemonArgs = [
      '--data-dir',
      DATA_DIR,
      '--capture-exe',
      CAPTURE_EXE,
      '--parent-pid',
      String(process.pid),
    ];
    if (REPLACE_HOTKEY) {
      daemonArgs.push('--replace');
    }
    const child = spawn(HOTKEY_EXE, daemonArgs, {
      detached: true,
      windowsHide: true,
      stdio: 'ignore',
    });
    child.unref();
  } catch {
    // Non-fatal
  }
}

ensureHotkeyDaemon();

function loadSettings() {
  try {
    if (!fs.existsSync(SETTINGS_PATH)) return { ...DEFAULT_SETTINGS };
    const raw = JSON.parse(fs.readFileSync(SETTINGS_PATH, 'utf8'));
    return {
      autoCaptureOnOpen: raw?.autoCaptureOnOpen !== undefined ? Boolean(raw.autoCaptureOnOpen) : true,
      autoSend: Boolean(raw?.autoSend),
      hideHost: Boolean(raw?.hideHost),
      delayMs: [0, 2000, 4000].includes(Number(raw?.delayMs)) ? Number(raw.delayMs) : 0,
    };
  } catch {
    return { ...DEFAULT_SETTINGS };
  }
}

function saveSettings(partial) {
  const merged = {
    ...loadSettings(),
    ...(partial?.autoCaptureOnOpen !== undefined ? { autoCaptureOnOpen: Boolean(partial.autoCaptureOnOpen) } : {}),
    ...(partial?.autoSend !== undefined ? { autoSend: Boolean(partial.autoSend) } : {}),
    ...(partial?.hideHost !== undefined ? { hideHost: Boolean(partial.hideHost) } : {}),
    ...(partial?.delayMs !== undefined && [0, 2000, 4000].includes(Number(partial.delayMs))
      ? { delayMs: Number(partial.delayMs) }
      : {}),
  };
  fs.mkdirSync(DATA_DIR, { recursive: true });
  fs.writeFileSync(SETTINGS_PATH, JSON.stringify(merged, null, 2), 'utf8');
  return merged;
}

function loadIndex() {
  try {
    if (!fs.existsSync(INDEX_PATH)) return [];
    const raw = JSON.parse(fs.readFileSync(INDEX_PATH, 'utf8'));
    if (!Array.isArray(raw)) return [];
    return raw.filter((item) => item && item.id && item.path && fs.existsSync(item.path));
  } catch {
    return [];
  }
}

function saveIndex(items) {
  fs.mkdirSync(DATA_DIR, { recursive: true });
  fs.writeFileSync(INDEX_PATH, JSON.stringify(items, null, 2), 'utf8');
}

function pruneCaptures(items) {
  const kept = items.slice(0, MAX_CAPTURES);
  const removed = items.slice(MAX_CAPTURES);
  for (const item of removed) {
    try {
      if (item.path && fs.existsSync(item.path)) fs.unlinkSync(item.path);
    } catch {
      // ignore cleanup error
    }
  }
  saveIndex(kept);
  return kept;
}

function readPngDimensions(buf) {
  if (buf.length >= 24 && buf.readUInt32BE(0) === 0x89504e47) {
    return {
      width: buf.readUInt32BE(16),
      height: buf.readUInt32BE(20),
    };
  }
  return { width: 0, height: 0 };
}

function readCaptureBase64(item) {
  const buf = fs.readFileSync(item.path);
  return buf.toString('base64');
}

function runRegionCapture(delayMs = 0, hideHost = false) {
  return new Promise((resolve, reject) => {
    if (!fs.existsSync(CAPTURE_EXE)) {
      reject(new Error(`Capture executable not found: ${CAPTURE_EXE}`));
      return;
    }

    const safeDelay = Math.max(0, Math.min(10000, Math.round(Number(delayMs) || 0)));
    const id = `snip_${Date.now()}_${crypto.randomBytes(2).toString('hex')}`;
    const outPath = path.join(CAPTURES_DIR, `${id}.png`);
    const cliArgs = ['--out', outPath, '--delay', String(safeDelay)];
    if (hideHost) {
      const procKeyword = HOST_HIDE_PROCESS_MAP[HOST_KIND];
      if (procKeyword) {
        cliArgs.push('--hide-process', procKeyword);
      } else {
        cliArgs.push('--hide-host');
      }
    }

    const child = spawn(CAPTURE_EXE, cliArgs, {
      windowsHide: true,
      stdio: ['ignore', 'pipe', 'pipe'],
    });

    let stdout = '';
    let stderr = '';
    child.stdout.on('data', (chunk) => {
      stdout += chunk.toString('utf8');
    });
    child.stderr.on('data', (chunk) => {
      stderr += chunk.toString('utf8');
    });
    child.on('error', (err) => {
      reject(err);
    });
    child.on('close', (code) => {
      let parsed = null;
      const trimmed = stdout.trim();
      if (trimmed) {
        try {
          parsed = JSON.parse(trimmed.split(/\r?\n/).pop());
        } catch {
          parsed = null;
        }
      }

      if (code === 2 || parsed?.status === 'cancelled') {
        resolve({ status: 'cancelled' });
        return;
      }

      if (code !== 0) {
        reject(new Error(parsed?.message || stderr.trim() || `Capture process exited unexpectedly (code ${code})`));
        return;
      }

      const finalPath = parsed?.path || outPath;
      if (!fs.existsSync(finalPath)) {
        resolve({ status: 'cancelled' });
        return;
      }

      const buf = fs.readFileSync(finalPath);
      const dims = readPngDimensions(buf);
      const note = typeof parsed?.note === 'string' && parsed.note.trim() ? parsed.note.trim() : undefined;
      const item = {
        id,
        path: finalPath,
        width: parsed?.width || dims.width,
        height: parsed?.height || dims.height,
        clipboard: parsed?.clipboard ?? true,
        ...(note ? { note } : {}),
        createdAt: new Date().toISOString(),
      };

      const existing = loadIndex();
      pruneCaptures([item, ...existing]);

      resolve({
        status: 'ok',
        item,
        base64: buf.toString('base64'),
      });
    });
  });
}

const server = new Server(
  {
    name: 'screen-snip',
    version: '1.0.0',
  },
  {
    capabilities: {
      tools: {},
      resources: {},
    },
  },
);

server.setRequestHandler(ListResourcesRequestSchema, async () => {
  const captures = loadIndex();
  return {
    resources: [
      {
        uri: APP_URI,
        name: 'Screen Snip Panel',
        description: 'Screen Snip side-panel UI',
        mimeType: 'text/html;profile=mcp-app',
        _meta: {
          ui: {
            prefersBorder: false,
          },
        },
      },
      ...captures.slice(0, 10).map((c) => ({
        uri: `snip://captures/${c.id}`,
        name: `Screen Snip ${c.width}×${c.height} (${c.id})`,
        description: `Region screenshot, ${c.width}×${c.height}`,
        mimeType: 'image/png',
      })),
    ],
  };
});

server.setRequestHandler(ListResourceTemplatesRequestSchema, async () => {
  return {
    resourceTemplates: [
      {
        uriTemplate: 'snip://captures/{id}',
        name: 'Screen Snip Image',
        description: 'Read a saved region screenshot PNG image by ID',
        mimeType: 'image/png',
      },
    ],
  };
});

server.setRequestHandler(ReadResourceRequestSchema, async (request) => {
  const { uri } = request.params;

  if (uri === APP_URI) {
    const html = fs.readFileSync(APP_HTML_PATH, 'utf8');
    return {
      contents: [
        {
          uri: APP_URI,
          mimeType: 'text/html;profile=mcp-app',
          text: html,
          _meta: {
            ui: {
              prefersBorder: false,
            },
          },
        },
      ],
    };
  }

  if (uri.startsWith('snip://captures/')) {
    const id = uri.slice('snip://captures/'.length);
    const item = loadIndex().find((c) => c.id === id);
    if (!item) {
      throw new Error(`Screenshot resource not found: ${id}`);
    }
    return {
      contents: [
        {
          uri,
          mimeType: 'image/png',
          blob: readCaptureBase64(item),
        },
      ],
    };
  }

  throw new Error(`Unknown resource URI: ${uri}`);
});

server.setRequestHandler(ListToolsRequestSchema, async () => {
  const universalTools = [
    {
      name: 'snip_region',
      title: 'Capture Screen Region',
      description: 'Immediately (or after a delay) opens the Windows region capture overlay. Once the user drags to select a region, returns the captured image directly.',
      inputSchema: {
        type: 'object',
        properties: {
          delayMs: {
            type: 'number',
            description: 'Milliseconds to wait before capturing (0–10000, default 0). Set to 2000 or 3000 if the user needs to switch windows first.',
            minimum: 0,
            maximum: 10000,
          },
          hideHost: {
            type: 'boolean',
            description: 'Whether to temporarily hide the current AI main window before capturing and restore it afterwards (defaults to saved setting).',
          },
        },
        additionalProperties: false,
      },
    },
    {
      name: 'get_screenshot',
      title: 'Get Captured Screenshot',
      description: 'Read a recently captured screenshot (returns the actual image). Omit id to return the latest screenshot.',
      inputSchema: {
        type: 'object',
        properties: {
          id: {
            type: 'string',
            description: 'Screenshot ID (e.g. snip_...). Omit to return the latest screenshot.',
          },
        },
        additionalProperties: false,
      },
    },
  ];

  if (!IS_ANTIGRAVITY_HOST) {
    return { tools: universalTools };
  }

  return {
    tools: [
      {
        name: 'open_snip_panel',
        title: 'Screen Snip',
        description: 'Open the Screen Snip UI in the right side panel so the user can capture a screen region and send it to the current chat.',
        inputSchema: {
          type: 'object',
          properties: {},
          additionalProperties: false,
        },
        _meta: {
          ui: {
            resourceUri: APP_URI,
          },
          'com.google.antigravity/ui': {
            entrypoints: [
              {
                type: 'aux_pane',
                title: 'Screen Snip',
              },
            ],
          },
        },
      },
      ...universalTools,
      {
        name: 'app_capture_region',
        title: 'App: Capture Region',
        description: 'Panel internal tool: open the region capture overlay and return preview image and metadata.',
        inputSchema: {
          type: 'object',
          properties: {
            delayMs: {
              type: 'number',
              minimum: 0,
              maximum: 10000,
            },
            hideHost: {
              type: 'boolean',
            },
          },
          additionalProperties: false,
        },
        _meta: {
          ui: {
            visibility: ['app'],
          },
        },
      },
      {
        name: 'app_save_settings',
        title: 'App: Save Panel Settings',
        description: 'Panel internal tool: persist auto-capture on open, auto-send, hide host window, and default delay settings.',
        inputSchema: {
          type: 'object',
          properties: {
            autoCaptureOnOpen: { type: 'boolean' },
            autoSend: { type: 'boolean' },
            hideHost: { type: 'boolean' },
            delayMs: { type: 'number' },
          },
          additionalProperties: false,
        },
        _meta: {
          ui: {
            visibility: ['app'],
          },
        },
      },
      {
        name: 'app_list_captures',
        title: 'App: List Captures',
        description: 'Panel internal tool: return the list of recent screenshots.',
        inputSchema: {
          type: 'object',
          properties: {},
          additionalProperties: false,
        },
        _meta: {
          ui: {
            visibility: ['app'],
          },
        },
      },
      {
        name: 'app_get_capture',
        title: 'App: Get Capture Preview',
        description: 'Panel internal tool: return the Data URL for a specific screenshot.',
        inputSchema: {
          type: 'object',
          properties: {
            id: { type: 'string' },
          },
          required: ['id'],
          additionalProperties: false,
        },
        _meta: {
          ui: {
            visibility: ['app'],
          },
        },
      },
      {
        name: 'app_delete_capture',
        title: 'App: Delete Capture',
        description: 'Panel internal tool: delete a saved screenshot from history.',
        inputSchema: {
          type: 'object',
          properties: {
            id: { type: 'string' },
          },
          required: ['id'],
          additionalProperties: false,
        },
        _meta: {
          ui: {
            visibility: ['app'],
          },
        },
      },
    ],
  };
});

server.setRequestHandler(CallToolRequestSchema, async (request) => {
  const { name, arguments: args = {} } = request.params;

  if (name === 'open_snip_panel') {
    const captures = loadIndex();
    const settings = loadSettings();
    return {
      content: [
        {
          type: 'text',
          text: `Opened Screen Snip panel (${captures.length} recent screenshot${captures.length === 1 ? '' : 's'} saved). Click "Capture Region" in the panel to select any screen area.`,
        },
      ],
      structuredContent: {
        launchNonce: `${Date.now()}_${crypto.randomBytes(3).toString('hex')}`,
        settings,
        captures: captures.map(({ id, width, height, createdAt, clipboard, note }) => ({
          id,
          width,
          height,
          createdAt,
          clipboard,
          ...(note ? { note } : {}),
        })),
      },
    };
  }

  if (name === 'snip_region') {
    const settings = loadSettings();
    const hideHost = args?.hideHost !== undefined ? Boolean(args.hideHost) : settings.hideHost;
    const result = await runRegionCapture(args?.delayMs ?? 0, hideHost);
    if (result.status === 'cancelled') {
      return {
        content: [{ type: 'text', text: 'User cancelled region capture.' }],
        structuredContent: { status: 'cancelled' },
      };
    }

    const { item, base64 } = result;
    const noteSuffix = item.note ? `\nUser note: ${item.note}` : '';
    return {
      content: [
        {
          type: 'text',
          text: `Region capture complete (ID: ${item.id}, size: ${item.width}×${item.height}${item.clipboard ? ', copied to clipboard' : ''}).${noteSuffix}`,
        },
        {
          type: 'image',
          data: base64,
          mimeType: 'image/png',
        },
      ],
      structuredContent: {
        status: 'ok',
        id: item.id,
        width: item.width,
        height: item.height,
        createdAt: item.createdAt,
        clipboard: item.clipboard,
        ...(item.note ? { note: item.note } : {}),
      },
    };
  }

  if (name === 'get_screenshot') {
    const captures = loadIndex();
    const item = args?.id ? captures.find((c) => c.id === args.id) : captures[0];
    if (!item) {
      return {
        isError: true,
        content: [
          {
            type: 'text',
            text: args?.id
              ? `Screenshot with ID ${args.id} was not found. Please take a new screenshot.`
              : 'No saved screenshots found yet. Please take a screenshot first.',
          },
        ],
      };
    }

    const base64 = readCaptureBase64(item);
    const noteSuffix = item.note ? `\nUser note: ${item.note}` : '';
    return {
      content: [
        {
          type: 'text',
          text: `Loaded screenshot (ID: ${item.id}, size: ${item.width}×${item.height}, created: ${item.createdAt}).${noteSuffix}`,
        },
        {
          type: 'image',
          data: base64,
          mimeType: 'image/png',
        },
      ],
    };
  }

  if (name === 'app_capture_region') {
    const settings = loadSettings();
    const hideHost = args?.hideHost !== undefined ? Boolean(args.hideHost) : settings.hideHost;
    const result = await runRegionCapture(args?.delayMs ?? settings.delayMs, hideHost);
    if (result.status === 'cancelled') {
      return {
        content: [{ type: 'text', text: 'cancelled' }],
        structuredContent: { status: 'cancelled' },
      };
    }
    const { item, base64 } = result;
    const captures = loadIndex();
    return {
      content: [{ type: 'text', text: `captured ${item.id}` }],
      structuredContent: {
        status: 'ok',
        capture: {
          id: item.id,
          width: item.width,
          height: item.height,
          createdAt: item.createdAt,
          clipboard: item.clipboard,
          ...(item.note ? { note: item.note } : {}),
          dataUrl: `data:image/png;base64,${base64}`,
        },
        captures: captures.map(({ id, width, height, createdAt, clipboard, note }) => ({
          id,
          width,
          height,
          createdAt,
          clipboard,
          ...(note ? { note } : {}),
        })),
      },
    };
  }

  if (name === 'app_save_settings') {
    const settings = saveSettings(args);
    return {
      content: [{ type: 'text', text: 'settings_saved' }],
      structuredContent: { settings },
    };
  }

  if (name === 'app_list_captures') {
    const captures = loadIndex();
    const settings = loadSettings();
    return {
      content: [{ type: 'text', text: `count=${captures.length}` }],
      structuredContent: {
        settings,
        captures: captures.map(({ id, width, height, createdAt, clipboard, note }) => ({
          id,
          width,
          height,
          createdAt,
          clipboard,
          ...(note ? { note } : {}),
        })),
      },
    };
  }

  if (name === 'app_get_capture') {
    const item = loadIndex().find((c) => c.id === args?.id);
    if (!item) {
      return {
        isError: true,
        content: [{ type: 'text', text: 'not_found' }],
      };
    }
    const base64 = readCaptureBase64(item);
    return {
      content: [{ type: 'text', text: `loaded ${item.id}` }],
      structuredContent: {
        capture: {
          id: item.id,
          width: item.width,
          height: item.height,
          createdAt: item.createdAt,
          clipboard: item.clipboard,
          ...(item.note ? { note: item.note } : {}),
          dataUrl: `data:image/png;base64,${base64}`,
        },
      },
    };
  }

  if (name === 'app_delete_capture') {
    const captures = loadIndex();
    const target = captures.find((c) => c.id === args?.id);
    const remaining = captures.filter((c) => c.id !== args?.id);
    if (target && target.path && fs.existsSync(target.path)) {
      try {
        fs.unlinkSync(target.path);
      } catch {
        // ignore
      }
    }
    saveIndex(remaining);
    return {
      content: [{ type: 'text', text: `deleted ${args?.id}` }],
      structuredContent: {
        captures: remaining.map(({ id, width, height, createdAt, clipboard, note }) => ({
          id,
          width,
          height,
          createdAt,
          clipboard,
          ...(note ? { note } : {}),
        })),
      },
    };
  }

  throw new Error(`Unknown tool: ${name}`);
});

const transport = new StdioServerTransport();
await server.connect(transport);
