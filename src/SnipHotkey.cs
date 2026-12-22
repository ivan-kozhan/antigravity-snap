using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace ScreenSnipHotkey
{
    static class Native
    {
        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll")]
        public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        public static extern IntPtr GetAncestor(IntPtr hWnd, uint gaFlags);

        [DllImport("user32.dll")]
        public static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

        [DllImport("kernel32.dll")]
        public static extern uint GetCurrentThreadId();

        [DllImport("user32.dll")]
        public static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll")]
        public static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

        [DllImport("user32.dll")]
        public static extern bool DestroyIcon(IntPtr hIcon);

        public const int WM_HOTKEY = 0x0312;
        public const uint MOD_ALT = 0x0001;
        public const uint MOD_CONTROL = 0x0002;
        public const uint MOD_SHIFT = 0x0004;
        public const uint MOD_NOREPEAT = 0x4000;

        public const int SW_SHOW = 5;
        public const int SW_RESTORE = 9;
        public const uint GA_ROOT = 2;

        public const byte VK_CONTROL = 0x11;
        public const byte VK_MENU = 0x12;
        public const byte VK_V = 0x56;
        public const uint KEYEVENTF_KEYUP = 0x0002;
    }

    class HotkeyPreset
    {
        public string Id;
        public string Label;
        public uint Modifiers;
        public uint Vk;

        public HotkeyPreset(string id, string label, uint modifiers, uint vk)
        {
            Id = id;
            Label = label;
            Modifiers = modifiers;
            Vk = vk;
        }
    }

    class TargetPreset
    {
        public string Id;
        public string Label;
        public string ProcessKeyword;

        public TargetPreset(string id, string label, string processKeyword)
        {
            Id = id;
            Label = label;
            ProcessKeyword = processKeyword;
        }
    }

    class HotkeyMessageWindow : NativeWindow
    {
        public event Action HotkeyPressed;

        public HotkeyMessageWindow()
        {
            CreateParams cp = new CreateParams();
            this.CreateHandle(cp);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_HOTKEY)
            {
                if (HotkeyPressed != null)
                {
                    HotkeyPressed();
                }
            }
            base.WndProc(ref m);
        }
    }

    class TrayAppContext : ApplicationContext
    {
        private const int HOTKEY_ID = 0x51A1;
        private readonly string _dataDir;
        private readonly string _hostsDir;
        private readonly string _captureExe;
        private readonly string _statusPath;
        private readonly string _settingsPath;
        private readonly HotkeyMessageWindow _msgWindow;
        private readonly NotifyIcon _trayIcon;
        private readonly EventWaitHandle _quitEvent;
        private readonly int _parentPid;
        private readonly bool _standalone;
        private readonly System.Windows.Forms.Timer _pollTimer;

        private readonly HotkeyPreset[] _presets = new HotkeyPreset[]
        {
            new HotkeyPreset("alt+a", "Alt + A", Native.MOD_ALT | Native.MOD_NOREPEAT, (uint)Keys.A),
            new HotkeyPreset("alt+q", "Alt + Q", Native.MOD_ALT | Native.MOD_NOREPEAT, (uint)Keys.Q),
            new HotkeyPreset("ctrl+shift+x", "Ctrl + Shift + X", Native.MOD_CONTROL | Native.MOD_SHIFT | Native.MOD_NOREPEAT, (uint)Keys.X),
            new HotkeyPreset("f1", "F1", Native.MOD_NOREPEAT, (uint)Keys.F1)
        };

        private readonly TargetPreset[] _targetPresets = new TargetPreset[]
        {
            new TargetPreset("auto", "Auto-detect AI window (recommended)", ""),
            new TargetPreset("antigravity", "Pinned: Antigravity", "antigravity"),
            new TargetPreset("deepseek", "Pinned: DeepSeek Harness", "deepseek harness"),
            new TargetPreset("active", "Active window (universal / web AI)", ""),
            new TargetPreset("clipboard", "Clipboard only", "")
        };

        private static readonly string[] KNOWN_AI_PROCESS_KEYWORDS = new string[]
        {
            "antigravity",
            "deepseek harness",
            "claude",
            "cursor",
            "windsurf",
            "doubao",
            "chatgpt",
            "workbuddy",
            "codebuddy"
        };

        private HotkeyPreset _activePreset;
        private TargetPreset _activeTarget;
        private bool _registered = false;
        private bool _autoPaste = true;
        private bool _hideHost = true;
        private bool _isCapturing = false;
        private IntPtr _lastKnownAiHwnd = IntPtr.Zero;
        private string _lastKnownAiName = "";

        private ToolStripMenuItem _snipItem;
        private ToolStripMenuItem _autoPasteItem;
        private ToolStripMenuItem _hideHostItem;
        private Dictionary<string, ToolStripMenuItem> _presetMenuItems = new Dictionary<string, ToolStripMenuItem>();
        private Dictionary<string, ToolStripMenuItem> _targetMenuItems = new Dictionary<string, ToolStripMenuItem>();

        public TrayAppContext(string dataDir, string captureExe, EventWaitHandle quitEvent, int parentPid, bool standalone)
        {
            _dataDir = dataDir;
            _hostsDir = Path.Combine(dataDir, "hosts");
            _captureExe = captureExe;
            _statusPath = Path.Combine(dataDir, "hotkey-status.json");
            _settingsPath = Path.Combine(dataDir, "settings.json");
            _quitEvent = quitEvent;
            _parentPid = parentPid;
            _standalone = standalone;

            LoadPreferences();

            _msgWindow = new HotkeyMessageWindow();
            _msgWindow.HotkeyPressed += OnHotkeyPressed;

            _trayIcon = new NotifyIcon();
            _trayIcon.Icon = CreateTrayIcon();
            _trayIcon.Text = "Screen Snip";
            _trayIcon.Visible = true;
            _trayIcon.DoubleClick += delegate { TriggerSnip(); };

            BuildContextMenu();
            RegisterPreferredOrFallback();

            _pollTimer = new System.Windows.Forms.Timer();
            _pollTimer.Interval = 500;
            _pollTimer.Tick += delegate
            {
                if (_quitEvent != null && _quitEvent.WaitOne(0))
                {
                    ExitCleanly();
                    return;
                }
                TrackForegroundAiWindow();
                if (!_standalone && ShouldAutoExitWithHosts())
                {
                    ExitCleanly();
                }
            };
            _pollTimer.Start();
        }

        private Icon CreateTrayIcon()
        {
            try
            {
                Icon embedded = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (embedded != null)
                {
                    return embedded;
                }
            }
            catch { }

            using (Bitmap bmp = new Bitmap(32, 32))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (LinearGradientBrush bg = new LinearGradientBrush(
                        new Rectangle(2, 2, 28, 28),
                        Color.FromArgb(14, 165, 233),
                        Color.FromArgb(37, 99, 235),
                        45f))
                    {
                        g.FillEllipse(bg, 2, 2, 28, 28);
                    }
                    using (Pen pen = new Pen(Color.White, 2.2f))
                    {
                        g.DrawRectangle(pen, 9, 9, 14, 14);
                    }
                    using (SolidBrush dot = new SolidBrush(Color.White))
                    {
                        g.FillEllipse(dot, 14, 14, 4, 4);
                    }
                }
                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    return (Icon)Icon.FromHandle(hIcon).Clone();
                }
                finally
                {
                    Native.DestroyIcon(hIcon);
                }
            }
        }

        private void BuildContextMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip();

            _snipItem = new ToolStripMenuItem("Snip Region (Alt + A)");
            _snipItem.Click += delegate { TriggerSnip(); };
            menu.Items.Add(_snipItem);

            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem targetSub = new ToolStripMenuItem("Paste Target");
            foreach (TargetPreset t in _targetPresets)
            {
                TargetPreset tp = t;
                ToolStripMenuItem item = new ToolStripMenuItem(tp.Label);
                item.Click += delegate
                {
                    _activeTarget = tp;
                    SaveHotkeyConfig();
                    UpdateMenuLabels();
                    WriteStatus("target_changed");
                };
                _targetMenuItems[tp.Id] = item;
                targetSub.DropDownItems.Add(item);
            }
            menu.Items.Add(targetSub);

            _autoPasteItem = new ToolStripMenuItem("Auto-paste into target chat after capture");
            _autoPasteItem.Checked = _autoPaste;
            _autoPasteItem.Click += delegate
            {
                _autoPaste = !_autoPaste;
                _autoPasteItem.Checked = _autoPaste;
                SaveHotkeyConfig();
                WriteStatus("config_updated");
            };
            menu.Items.Add(_autoPasteItem);

            _hideHostItem = new ToolStripMenuItem("Hide target AI window while snipping");
            _hideHostItem.Checked = _hideHost;
            _hideHostItem.Click += delegate
            {
                _hideHost = !_hideHost;
                _hideHostItem.Checked = _hideHost;
                SaveHotkeyConfig();
                WriteStatus("config_updated");
            };
            menu.Items.Add(_hideHostItem);

            ToolStripMenuItem hotkeySub = new ToolStripMenuItem("Change Hotkey");
            foreach (HotkeyPreset p in _presets)
            {
                HotkeyPreset preset = p;
                ToolStripMenuItem item = new ToolStripMenuItem(preset.Label);
                item.Click += delegate { SwitchHotkey(preset); };
                _presetMenuItems[preset.Id] = item;
                hotkeySub.DropDownItems.Add(item);
            }
            menu.Items.Add(hotkeySub);

            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem integrationsItem = new ToolStripMenuItem("AI Integrations...");
            integrationsItem.Click += delegate
            {
                using (IntegrationsDialog dlg = new IntegrationsDialog(Program.ResolveAppRoot(), _dataDir))
                {
                    dlg.ShowDialog();
                }
            };
            menu.Items.Add(integrationsItem);

            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem exitItem = new ToolStripMenuItem("Exit Screen Snip");
            exitItem.Click += delegate { ExitCleanly(); };
            menu.Items.Add(exitItem);

            _trayIcon.ContextMenuStrip = menu;
        }

        private string GetHotkeyConfigPath()
        {
            return Path.Combine(_dataDir, "hotkey-config.json");
        }

        private void LoadPreferences()
        {
            _activePreset = _presets[0];
            _activeTarget = _targetPresets[0];
            try
            {
                if (File.Exists(_settingsPath))
                {
                    string s = File.ReadAllText(_settingsPath, Encoding.UTF8);
                    if (s.Contains("\"hideHost\": false") || s.Contains("\"hideHost\":false"))
                        _hideHost = false;
                    else if (s.Contains("\"hideHost\": true") || s.Contains("\"hideHost\":true"))
                        _hideHost = true;
                }
                string cfgPath = GetHotkeyConfigPath();
                if (File.Exists(cfgPath))
                {
                    string c = File.ReadAllText(cfgPath, Encoding.UTF8);
                    if (c.Contains("\"autoPaste\": false") || c.Contains("\"autoPaste\":false"))
                        _autoPaste = false;
                    if (c.Contains("\"hideHost\": false") || c.Contains("\"hideHost\":false"))
                        _hideHost = false;
                    foreach (HotkeyPreset p in _presets)
                    {
                        if (c.Contains("\"hotkey\": \"" + p.Id + "\"") || c.Contains("\"hotkey\":\"" + p.Id + "\""))
                        {
                            _activePreset = p;
                            break;
                        }
                    }
                    foreach (TargetPreset t in _targetPresets)
                    {
                        if (c.Contains("\"targetMode\": \"" + t.Id + "\"") || c.Contains("\"targetMode\":\"" + t.Id + "\""))
                        {
                            _activeTarget = t;
                            break;
                        }
                    }
                }
            }
            catch { }
        }

        private void SaveHotkeyConfig()
        {
            try
            {
                Directory.CreateDirectory(_dataDir);
                string json = string.Format(
                    "{{\n  \"hotkey\": \"{0}\",\n  \"targetMode\": \"{1}\",\n  \"autoPaste\": {2},\n  \"hideHost\": {3}\n}}\n",
                    _activePreset != null ? _activePreset.Id : "alt+a",
                    _activeTarget != null ? _activeTarget.Id : "auto",
                    _autoPaste ? "true" : "false",
                    _hideHost ? "true" : "false"
                );
                File.WriteAllText(GetHotkeyConfigPath(), json, Encoding.UTF8);
            }
            catch { }
        }

        private void WriteStatus(string note)
        {
            try
            {
                Directory.CreateDirectory(_dataDir);
                string json = string.Format(
                    "{{\n  \"registered\": {0},\n  \"hotkey\": \"{1}\",\n  \"hotkeyId\": \"{2}\",\n  \"targetMode\": \"{3}\",\n  \"standalone\": {4},\n  \"pid\": {5},\n  \"autoPaste\": {6},\n  \"hideHost\": {7},\n  \"note\": \"{8}\",\n  \"updatedAt\": \"{9}\"\n}}\n",
                    _registered ? "true" : "false",
                    _activePreset != null ? _activePreset.Label : "",
                    _activePreset != null ? _activePreset.Id : "",
                    _activeTarget != null ? _activeTarget.Id : "auto",
                    _standalone ? "true" : "false",
                    Process.GetCurrentProcess().Id,
                    _autoPaste ? "true" : "false",
                    _hideHost ? "true" : "false",
                    (note ?? "").Replace("\\", "\\\\").Replace("\"", "\\\""),
                    DateTime.UtcNow.ToString("o")
                );
                File.WriteAllText(_statusPath, json, Encoding.UTF8);
            }
            catch { }
        }

        private void UpdateMenuLabels()
        {
            string label = _registered && _activePreset != null ? _activePreset.Label : "Unregistered";
            _snipItem.Text = "Snip Region (" + label + ")";
            _trayIcon.Text = "AI Screen Snip (" + label + ")";
            foreach (KeyValuePair<string, ToolStripMenuItem> kv in _presetMenuItems)
            {
                kv.Value.Checked = (_registered && _activePreset != null && kv.Key == _activePreset.Id);
            }
            foreach (KeyValuePair<string, ToolStripMenuItem> kv in _targetMenuItems)
            {
                kv.Value.Checked = (_activeTarget != null && kv.Key == _activeTarget.Id);
            }
        }

        private bool TryRegister(HotkeyPreset preset)
        {
            try { Native.UnregisterHotKey(_msgWindow.Handle, HOTKEY_ID); } catch { }
            bool ok = Native.RegisterHotKey(_msgWindow.Handle, HOTKEY_ID, preset.Modifiers, preset.Vk);
            if (ok)
            {
                _activePreset = preset;
                _registered = true;
            }
            else
            {
                _registered = false;
            }
            UpdateMenuLabels();
            return ok;
        }

        private void RegisterPreferredOrFallback()
        {
            HotkeyPreset preferred = _activePreset ?? _presets[0];
            if (TryRegister(preferred))
            {
                WriteStatus("ok");
                return;
            }

            foreach (HotkeyPreset candidate in _presets)
            {
                if (candidate.Id == preferred.Id) continue;
                if (TryRegister(candidate))
                {
                    SaveHotkeyConfig();
                    WriteStatus("fallback_from_" + preferred.Id);
                    _trayIcon.ShowBalloonTip(
                        4000,
                        "Hotkey already in use",
                        preferred.Label + " is used by another app. Switched to " + candidate.Label + " (right-click tray icon to change).",
                        ToolTipIcon.Info
                    );
                    return;
                }
            }

            WriteStatus("register_failed");
            _trayIcon.ShowBalloonTip(
                4000,
                "Failed to register snip hotkey",
                "All preset hotkeys are in use by other apps. Right-click the tray icon to trigger a snip manually.",
                ToolTipIcon.Warning
            );
        }

        private void SwitchHotkey(HotkeyPreset preset)
        {
            HotkeyPreset prev = _activePreset;
            if (TryRegister(preset))
            {
                SaveHotkeyConfig();
                WriteStatus("switched");
                _trayIcon.ShowBalloonTip(2000, "Hotkey updated", "Current snip hotkey: " + preset.Label, ToolTipIcon.Info);
            }
            else
            {
                if (prev != null) TryRegister(prev);
                _trayIcon.ShowBalloonTip(3000, "Switch failed", preset.Label + " is used by another app. Please choose a different hotkey.", ToolTipIcon.Warning);
            }
        }

        private static bool IsProcessAlive(int pid)
        {
            if (pid <= 0) return false;
            try
            {
                using (Process p = Process.GetProcessById(pid))
                {
                    return !p.HasExited;
                }
            }
            catch
            {
                return false;
            }
        }

        private bool HasActiveRegisteredHost()
        {
            int aliveCount = 0;
            bool sawAnyHostFile = false;

            try
            {
                if (Directory.Exists(_hostsDir))
                {
                    string[] files = Directory.GetFiles(_hostsDir, "*.json");
                    foreach (string f in files)
                    {
                        sawAnyHostFile = true;
                        string baseName = Path.GetFileNameWithoutExtension(f);
                        int pid;
                        if (int.TryParse(baseName, out pid))
                        {
                            if (IsProcessAlive(pid))
                            {
                                aliveCount++;
                            }
                            else
                            {
                                try { File.Delete(f); } catch { }
                            }
                        }
                    }
                }
            }
            catch { }

            if (aliveCount > 0) return true;
            if (!sawAnyHostFile && _parentPid > 0 && IsProcessAlive(_parentPid)) return true;
            return false;
        }

        private bool ShouldAutoExitWithHosts()
        {
            if (_isCapturing) return false;
            if (HasActiveRegisteredHost()) return false;
            return true;
        }

        private static string GetProcessNameLower(IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero) return "";
            try
            {
                uint pid;
                Native.GetWindowThreadProcessId(hWnd, out pid);
                if (pid == 0) return "";
                using (Process p = Process.GetProcessById((int)pid))
                {
                    return (p.ProcessName ?? "").ToLowerInvariant();
                }
            }
            catch
            {
                return "";
            }
        }

        private static bool IsKnownAiProcessName(string lowerName)
        {
            if (string.IsNullOrEmpty(lowerName)) return false;
            foreach (string kw in KNOWN_AI_PROCESS_KEYWORDS)
            {
                if (lowerName.Contains(kw)) return true;
            }
            return false;
        }

        private static IntPtr GetRootWindow(IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero) return IntPtr.Zero;
            IntPtr root = Native.GetAncestor(hWnd, Native.GA_ROOT);
            return root != IntPtr.Zero ? root : hWnd;
        }

        private void TrackForegroundAiWindow()
        {
            if (_isCapturing) return;
            try
            {
                IntPtr fg = GetRootWindow(Native.GetForegroundWindow());
                if (fg == IntPtr.Zero || !Native.IsWindowVisible(fg) || Native.IsIconic(fg)) return;
                string pname = GetProcessNameLower(fg);
                if (IsKnownAiProcessName(pname))
                {
                    _lastKnownAiHwnd = fg;
                    _lastKnownAiName = pname;
                }
            }
            catch { }
        }

        private static IntPtr FindWindowByProcessKeyword(string keyword)
        {
            if (string.IsNullOrEmpty(keyword)) return IntPtr.Zero;
            string kw = keyword.ToLowerInvariant();
            IntPtr bestVisible = IntPtr.Zero;
            IntPtr bestMinimized = IntPtr.Zero;

            Native.EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
            {
                try
                {
                    if (!Native.IsWindowVisible(hWnd)) return true;
                    string pname = GetProcessNameLower(hWnd);
                    if (!pname.Contains(kw)) return true;

                    if (Native.IsIconic(hWnd))
                    {
                        if (bestMinimized == IntPtr.Zero) bestMinimized = hWnd;
                        return true;
                    }

                    Native.RECT r;
                    if (Native.GetWindowRect(hWnd, out r) && (r.Right - r.Left) >= 200 && (r.Bottom - r.Top) >= 150)
                    {
                        bestVisible = hWnd;
                        return false;
                    }
                }
                catch { }
                return true;
            }, IntPtr.Zero);

            return bestVisible != IntPtr.Zero ? bestVisible : bestMinimized;
        }

        private IntPtr ResolveTargetWindow(IntPtr fgBeforeSnip, out bool shouldHideTarget)
        {
            shouldHideTarget = false;
            string mode = _activeTarget != null ? _activeTarget.Id : "auto";

            if (mode == "clipboard")
            {
                return IntPtr.Zero;
            }

            if (mode == "active")
            {
                shouldHideTarget = _hideHost;
                return fgBeforeSnip;
            }

            if (mode == "antigravity" || mode == "deepseek")
            {
                IntPtr pinned = FindWindowByProcessKeyword(_activeTarget.ProcessKeyword);
                if (pinned != IntPtr.Zero)
                {
                    shouldHideTarget = _hideHost;
                }
                return pinned;
            }

            // mode == "auto": prefer current foreground if it's a known AI app,
            // else last active AI window, else any running known AI app.
            string fgName = GetProcessNameLower(fgBeforeSnip);
            if (fgBeforeSnip != IntPtr.Zero && IsKnownAiProcessName(fgName))
            {
                _lastKnownAiHwnd = fgBeforeSnip;
                _lastKnownAiName = fgName;
                shouldHideTarget = _hideHost;
                return fgBeforeSnip;
            }

            if (_lastKnownAiHwnd != IntPtr.Zero && Native.IsWindow(_lastKnownAiHwnd))
            {
                shouldHideTarget = _hideHost;
                return _lastKnownAiHwnd;
            }

            foreach (string kw in KNOWN_AI_PROCESS_KEYWORDS)
            {
                IntPtr found = FindWindowByProcessKeyword(kw);
                if (found != IntPtr.Zero)
                {
                    shouldHideTarget = _hideHost;
                    return found;
                }
            }

            return IntPtr.Zero;
        }

        private void OnHotkeyPressed()
        {
            TriggerSnip();
        }

        private void TriggerSnip()
        {
            if (_isCapturing) return;
            _isCapturing = true;

            IntPtr fgBeforeSnip = GetRootWindow(Native.GetForegroundWindow());

            Thread worker = new Thread(delegate()
            {
                try
                {
                    RunCaptureAndPaste(fgBeforeSnip);
                }
                catch { }
                finally
                {
                    _isCapturing = false;
                }
            });
            worker.IsBackground = true;
            worker.SetApartmentState(ApartmentState.STA);
            worker.Start();
        }

        private static void FocusWindowReliably(IntPtr target)
        {
            if (target == IntPtr.Zero || !Native.IsWindow(target)) return;

            if (Native.IsIconic(target))
            {
                Native.ShowWindow(target, Native.SW_RESTORE);
            }
            else
            {
                Native.ShowWindow(target, Native.SW_SHOW);
            }

            IntPtr fg = Native.GetForegroundWindow();
            uint fgThread = 0;
            uint dummyPid;
            if (fg != IntPtr.Zero)
            {
                fgThread = Native.GetWindowThreadProcessId(fg, out dummyPid);
            }
            uint targetThread = Native.GetWindowThreadProcessId(target, out dummyPid);
            uint currentThread = Native.GetCurrentThreadId();

            bool attachedFg = false;
            bool attachedTarget = false;
            try
            {
                if (fgThread != 0 && fgThread != currentThread)
                    attachedFg = Native.AttachThreadInput(currentThread, fgThread, true);
                if (targetThread != 0 && targetThread != currentThread)
                    attachedTarget = Native.AttachThreadInput(currentThread, targetThread, true);

                Native.SetForegroundWindow(target);
            }
            finally
            {
                if (attachedTarget) Native.AttachThreadInput(currentThread, targetThread, false);
                if (attachedFg) Native.AttachThreadInput(currentThread, fgThread, false);
            }
        }

        private static void SendCtrlV()
        {
            for (int i = 0; i < 10; i++)
            {
                if ((Native.GetAsyncKeyState(Native.VK_MENU) & 0x8000) == 0) break;
                Thread.Sleep(25);
            }

            Native.keybd_event(Native.VK_CONTROL, 0, 0, UIntPtr.Zero);
            Thread.Sleep(20);
            Native.keybd_event(Native.VK_V, 0, 0, UIntPtr.Zero);
            Thread.Sleep(20);
            Native.keybd_event(Native.VK_V, 0, Native.KEYEVENTF_KEYUP, UIntPtr.Zero);
            Thread.Sleep(20);
            Native.keybd_event(Native.VK_CONTROL, 0, Native.KEYEVENTF_KEYUP, UIntPtr.Zero);
        }

        private void RunCaptureAndPaste(IntPtr fgBeforeSnip)
        {
            if (!File.Exists(_captureExe)) return;

            bool shouldHideTarget;
            IntPtr targetWindow = ResolveTargetWindow(fgBeforeSnip, out shouldHideTarget);

            string capturesDir = Path.Combine(_dataDir, "captures");
            Directory.CreateDirectory(capturesDir);
            string outPath = Path.Combine(capturesDir, "hotkey_latest.png");

            StringBuilder args = new StringBuilder();
            args.Append("--out \"").Append(outPath).Append("\" --delay 0");
            if (shouldHideTarget && targetWindow != IntPtr.Zero && Native.IsWindowVisible(targetWindow) && !Native.IsIconic(targetWindow))
            {
                args.Append(" --hide-hwnd ").Append(targetWindow.ToInt64());
            }

            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = _captureExe;
            psi.Arguments = args.ToString();
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;

            int exitCode = -1;
            using (Process p = Process.Start(psi))
            {
                if (p == null) return;
                p.WaitForExit();
                exitCode = p.ExitCode;
            }

            if (exitCode != 0)
            {
                return;
            }

            if (_autoPaste && targetWindow != IntPtr.Zero && Native.IsWindow(targetWindow))
            {
                FocusWindowReliably(targetWindow);
                Thread.Sleep(220);
                SendCtrlV();
            }
        }

        private void ExitCleanly()
        {
            try { _pollTimer.Stop(); } catch { }
            try { Native.UnregisterHotKey(_msgWindow.Handle, HOTKEY_ID); } catch { }
            try { _msgWindow.DestroyHandle(); } catch { }
            try
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
            }
            catch { }
            ExitThread();
        }
    }

    static class Program
    {
        private const string MUTEX_NAME = "Local\\AntigravityScreenSnipHotkey_v1";
        private const string QUIT_EVENT_NAME = "Local\\AntigravityScreenSnipHotkey_Quit_v1";

        internal static string ResolveAppRoot()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\', '/');
            string leaf = Path.GetFileName(baseDir);
            if (string.Equals(leaf, "bin", StringComparison.OrdinalIgnoreCase))
            {
                string parent = Path.GetDirectoryName(baseDir);
                if (!string.IsNullOrEmpty(parent))
                {
                    return parent;
                }
            }
            return baseDir;
        }

        private static string ResolveDefaultCaptureExe()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string inBin = Path.Combine(Path.Combine(baseDir, "bin"), "snip-capture.exe");
            if (File.Exists(inBin))
            {
                return inBin;
            }
            return Path.Combine(baseDir, "snip-capture.exe");
        }

        [STAThread]
        static int Main(string[] args)
        {
            string dataDir = IntegrationsManager.GetDefaultDataDir();
            string captureExe = ResolveDefaultCaptureExe();
            bool replace = false;
            bool explicitStandalone = false;
            bool hasParentPid = false;
            int parentPid = 0;

            bool quitOnly = false;
            bool configureIntegrations = false;
            bool removeAllIntegrations = false;
            string applyIntegrationsCsv = null;

            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--data-dir" && i + 1 < args.Length)
                {
                    dataDir = args[++i];
                }
                else if (args[i] == "--capture-exe" && i + 1 < args.Length)
                {
                    captureExe = args[++i];
                }
                else if (args[i] == "--parent-pid" && i + 1 < args.Length)
                {
                    if (int.TryParse(args[++i], out parentPid) && parentPid > 0)
                    {
                        hasParentPid = true;
                    }
                }
                else if (args[i] == "--replace")
                {
                    replace = true;
                }
                else if (args[i] == "--standalone")
                {
                    explicitStandalone = true;
                }
                else if (args[i] == "--quit")
                {
                    quitOnly = true;
                }
                else if (args[i] == "--configure-integrations")
                {
                    configureIntegrations = true;
                }
                else if (args[i] == "--apply-integrations" && i + 1 < args.Length)
                {
                    applyIntegrationsCsv = args[++i];
                }
                else if (args[i] == "--remove-all-integrations")
                {
                    removeAllIntegrations = true;
                }
            }

            if (quitOnly)
            {
                try
                {
                    using (EventWaitHandle oldQuit = EventWaitHandle.OpenExisting(QUIT_EVENT_NAME))
                    {
                        oldQuit.Set();
                    }
                }
                catch { }
                return 0;
            }

            if (removeAllIntegrations)
            {
                try
                {
                    IntegrationsManager.RemoveAll();
                }
                catch { }
                return 0;
            }

            if (applyIntegrationsCsv != null)
            {
                try
                {
                    string[] ids = applyIntegrationsCsv.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                    IntegrationsManager.ApplyMany(ids, ResolveAppRoot(), dataDir);
                }
                catch { }
                return 0;
            }

            if (configureIntegrations)
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using (IntegrationsDialog dlg = new IntegrationsDialog(ResolveAppRoot(), dataDir))
                {
                    dlg.ShowDialog();
                }
                return 0;
            }

            bool standalone = !hasParentPid || explicitStandalone;

            if (replace)
            {
                try
                {
                    using (EventWaitHandle oldQuit = EventWaitHandle.OpenExisting(QUIT_EVENT_NAME))
                    {
                        oldQuit.Set();
                    }
                    Thread.Sleep(700);
                }
                catch { }
            }

            bool createdNew;
            using (Mutex mutex = new Mutex(true, MUTEX_NAME, out createdNew))
            {
                if (!createdNew)
                {
                    return 0;
                }

                bool createdEvent;
                using (EventWaitHandle quitEvent = new EventWaitHandle(false, EventResetMode.ManualReset, QUIT_EVENT_NAME, out createdEvent))
                {
                    quitEvent.Reset();
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    Application.Run(new TrayAppContext(dataDir, captureExe, quitEvent, parentPid, standalone));
                }
            }
            return 0;
        }
    }
}
