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
const DATA_DIR = getArg('--data-dir=', path.join(os.tmpdir(), 'screen-snip-data'));
const HOST_KIND = getArg('--host=', process.argv.includes('--generic') ? 'generic' : 'antigravity').toLowerCase();
const IS_ANTIGRAVITY_HOST = HOST_KIND === 'antigravity';
const REPLACE_HOTKEY = process.argv.includes('--replace-hotkey');
const CAPTURES_DIR = path.join(DATA_DIR, 'captures');
const HOSTS_DIR = path.join(DATA_DIR, 'hosts');
const INDEX_PATH = path.join(DATA_DIR, 'captures.json');
const SETTINGS_PATH = path.join(DATA_DIR, 'settings.json');
const CAPTURE_EXE = path.join(PLUGIN_ROOT, 'bin', 'snip-capture.exe');
const HOTKEY_EXE = path.join(PLUGIN_ROOT, 'bin', 'snip-hotkey.exe');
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
      reject(new Error(`找不到截图程序：${CAPTURE_EXE}`));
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
        reject(new Error(parsed?.message || stderr.trim() || `截图程序异常退出 (code ${code})`));
        return;
      }

      const finalPath = parsed?.path || outPath;
      if (!fs.existsSync(finalPath)) {
        resolve({ status: 'cancelled' });
        return;
      }

      const buf = fs.readFileSync(finalPath);
      const dims = readPngDimensions(buf);
      const item = {
        id,
        path: finalPath,
        width: parsed?.width || dims.width,
        height: parsed?.height || dims.height,
        clipboard: parsed?.clipboard ?? true,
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
        name: '框选截图面板',
        description: '框选截图侧边面板 UI',
        mimeType: 'text/html;profile=mcp-app',
        _meta: {
          ui: {
            prefersBorder: false,
          },
        },
      },
      ...captures.slice(0, 10).map((c) => ({
        uri: `snip://captures/${c.id}`,
        name: `框选截图 ${c.width}×${c.height} (${c.id})`,
        description: `框选截图，尺寸 ${c.width}×${c.height}`,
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
        name: '框选截图图像',
        description: '按 ID 读取已保存的框选截图 PNG 图像',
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
      throw new Error(`未找到截图资源：${id}`);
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

  throw new Error(`未知资源 URI：${uri}`);
});

server.setRequestHandler(ListToolsRequestSchema, async () => {
  const universalTools = [
    {
      name: 'snip_region',
      title: '框选屏幕截图',
      description: '立即（或延时后）弹出 Windows 框选截图遮罩，用户拖动鼠标框选屏幕任意区域后直接返回截图图片内容。',
      inputSchema: {
        type: 'object',
        properties: {
          delayMs: {
            type: 'number',
            description: '截图前等待的毫秒数（0~10000，默认 0）。如果用户需要先切换窗口，可设为 2000 或 3000。',
            minimum: 0,
            maximum: 10000,
          },
          hideHost: {
            type: 'boolean',
            description: '截屏前是否临时隐藏当前 AI 主窗口，截完自动恢复（默认读取配置）。',
          },
        },
        additionalProperties: false,
      },
    },
    {
      name: 'get_screenshot',
      title: '读取已截取的屏幕图片',
      description: '读取最近截取的屏幕图片（返回真实图像内容）。不传 id 时默认返回最新一张截图。',
      inputSchema: {
        type: 'object',
        properties: {
          id: {
            type: 'string',
            description: '截图 ID（例如 snip_...），省略则返回最新一张截图。',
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
        title: '框选截图',
        description: '在右侧辅助面板打开「框选截图」界面，用户可点击按钮框选屏幕区域并一键发给当前对话。',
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
                title: '框选截图',
              },
            ],
          },
        },
      },
      ...universalTools,
      {
        name: 'app_capture_region',
        title: 'App: 框选截图',
        description: '仅供框选截图面板调用：弹出框选遮罩并返回预览图与元数据。',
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
        title: 'App: 保存面板设置',
        description: '仅供框选截图面板调用：保存打开即截屏、自动发送、隐藏主窗口、默认延时等开关设置。',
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
        title: 'App: 列出历史截图',
        description: '仅供框选截图面板调用：返回最近截图列表。',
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
        title: 'App: 获取单张截图预览',
        description: '仅供框选截图面板调用：返回指定截图的 Data URL。',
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
        title: 'App: 删除截图',
        description: '仅供框选截图面板调用：删除指定历史截图。',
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
          text: `已打开「框选截图」面板（当前保存了 ${captures.length} 张最近截图）。点击面板中的“框选截图”按钮即可框选屏幕任意区域。`,
        },
      ],
      structuredContent: {
        launchNonce: `${Date.now()}_${crypto.randomBytes(3).toString('hex')}`,
        settings,
        captures: captures.map(({ id, width, height, createdAt, clipboard }) => ({
          id,
          width,
          height,
          createdAt,
          clipboard,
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
        content: [{ type: 'text', text: '用户取消了框选截图。' }],
        structuredContent: { status: 'cancelled' },
      };
    }

    const { item, base64 } = result;
    return {
      content: [
        {
          type: 'text',
          text: `框选截图已完成（ID: ${item.id}，尺寸: ${item.width}×${item.height}${item.clipboard ? '，已同时复制到剪贴板' : ''}）。`,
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
              ? `找不到 ID 为 ${args.id} 的截图，请重新框选截图。`
              : '当前还没有保存的框选截图，请先框选一张截图。',
          },
        ],
      };
    }

    const base64 = readCaptureBase64(item);
    return {
      content: [
        {
          type: 'text',
          text: `已读取框选截图（ID: ${item.id}，尺寸: ${item.width}×${item.height}，时间: ${item.createdAt}）。`,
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
          dataUrl: `data:image/png;base64,${base64}`,
        },
        captures: captures.map(({ id, width, height, createdAt, clipboard }) => ({
          id,
          width,
          height,
          createdAt,
          clipboard,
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
        captures: captures.map(({ id, width, height, createdAt, clipboard }) => ({
          id,
          width,
          height,
          createdAt,
          clipboard,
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
        captures: remaining.map(({ id, width, height, createdAt, clipboard }) => ({
          id,
          width,
          height,
          createdAt,
          clipboard,
        })),
      },
    };
  }

  throw new Error(`未知工具：${name}`);
});

const transport = new StdioServerTransport();
await server.connect(transport);
