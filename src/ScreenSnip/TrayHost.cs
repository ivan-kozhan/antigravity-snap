using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows.Forms;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ScreenSnip.Core;
using ScreenSnip.Windows;

namespace ScreenSnip;

public sealed record HotkeyPreset(string Id, string Label, uint Modifiers, uint Vk);

public sealed record TargetPreset(string Id, string Label, string ProcessKeyword);

public sealed class TrayHost : IDisposable
{
    private const int HotkeyId = 0x51A1;

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly string _dataDir;
    private readonly string _hostsDir;
    private readonly string _captureExe;
    private readonly string _statusPath;
    private readonly string _settingsPath;
    private readonly EventWaitHandle? _quitEvent;
    private readonly int _parentPid;
    private readonly bool _standalone;
    private readonly Action _onExitRequested;

    private readonly HwndSource _hotkeySource;
    private readonly NotifyIcon _trayIcon;
    private readonly DispatcherTimer _pollTimer;

    private readonly HotkeyPreset[] _presets =
    [
        new("alt+a", "Alt + A", NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT, (uint)Keys.A),
        new("alt+q", "Alt + Q", NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT, (uint)Keys.Q),
        new("ctrl+shift+x", "Ctrl + Shift + X", NativeMethods.MOD_CONTROL | NativeMethods.MOD_SHIFT | NativeMethods.MOD_NOREPEAT, (uint)Keys.X),
        new("f1", "F1", NativeMethods.MOD_NOREPEAT, (uint)Keys.F1)
    ];

    private readonly TargetPreset[] _targetPresets =
    [
        new("auto", "Auto-detect AI window (recommended)", ""),
        new("antigravity", "Pinned: Antigravity", "antigravity"),
        new("deepseek", "Pinned: DeepSeek Harness", "deepseek harness"),
        new("active", "Active window (universal / web AI)", ""),
        new("clipboard", "Clipboard only", "")
    ];

    private static readonly string[] KnownAiProcessKeywords =
    [
        "antigravity",
        "deepseek harness",
        "claude",
        "cursor",
        "windsurf",
        "doubao",
        "chatgpt",
        "workbuddy",
        "codebuddy"
    ];

    private HotkeyPreset _activePreset;
    private TargetPreset _activeTarget;
    private bool _registered;
    private bool _autoPaste = true;
    private bool _hideHost = true;
    private volatile bool _isCapturing;
    private IntPtr _lastKnownAiHwnd = IntPtr.Zero;
    private bool _disposed;

    private ToolStripMenuItem _snipItem = null!;
    private ToolStripMenuItem _autoPasteItem = null!;
    private ToolStripMenuItem _hideHostItem = null!;
    private readonly Dictionary<string, ToolStripMenuItem> _presetMenuItems = new();
    private readonly Dictionary<string, ToolStripMenuItem> _targetMenuItems = new();

    public TrayHost(
        string dataDir,
        string captureExe,
        EventWaitHandle? quitEvent,
        int parentPid,
        bool standalone,
        Action onExitRequested)
    {
        _dataDir = dataDir;
        _hostsDir = Path.Combine(dataDir, "hosts");
        _captureExe = captureExe;
        _statusPath = Path.Combine(dataDir, "hotkey-status.json");
        _settingsPath = Path.Combine(dataDir, "settings.json");
        _quitEvent = quitEvent;
        _parentPid = parentPid;
        _standalone = standalone;
        _onExitRequested = onExitRequested;

        _activePreset = _presets[0];
        _activeTarget = _targetPresets[0];
        LoadPreferences();

        // Message-only HWND for global WM_HOTKEY handling
        var parameters = new HwndSourceParameters("ScreenSnipHotkeyWindow")
        {
            Width = 0,
            Height = 0,
            PositionX = 0,
            PositionY = 0,
            WindowStyle = 0
        };
        _hotkeySource = new HwndSource(parameters);
        _hotkeySource.AddHook(WndProc);

        _trayIcon = new NotifyIcon
        {
            Icon = CreateTrayIcon(),
            Text = "Screen Snip",
            Visible = true
        };
        _trayIcon.DoubleClick += (_, _) => TriggerSnip();

        BuildContextMenu();
        RegisterPreferredOrFallback();

        _pollTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _pollTimer.Tick += (_, _) =>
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

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_HOTKEY && wParam.ToInt32() == HotkeyId)
        {
            TriggerSnip();
            handled = true;
        }
        return IntPtr.Zero;
    }

    private static Icon CreateTrayIcon()
    {
        try
        {
            string? exePath = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exePath))
            {
                Icon? embedded = Icon.ExtractAssociatedIcon(exePath);
                if (embedded != null) return embedded;
            }
        }
        catch { }

        using var bmp = new Bitmap(32, 32);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var bg = new LinearGradientBrush(
                new Rectangle(2, 2, 28, 28),
                Color.FromArgb(14, 165, 233),
                Color.FromArgb(37, 99, 235),
                45f))
            {
                g.FillEllipse(bg, 2, 2, 28, 28);
            }
            using (var pen = new Pen(Color.White, 2.2f))
            {
                g.DrawRectangle(pen, 9, 9, 14, 14);
            }
            using (var dot = new SolidBrush(Color.White))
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
            NativeMethods.DestroyIcon(hIcon);
        }
    }

    private void BuildContextMenu()
    {
        var menu = new ContextMenuStrip();

        _snipItem = new ToolStripMenuItem("Snip Region (Alt + A)");
        _snipItem.Click += (_, _) => TriggerSnip();
        menu.Items.Add(_snipItem);

        menu.Items.Add(new ToolStripSeparator());

        var targetSub = new ToolStripMenuItem("Paste Target");
        foreach (TargetPreset tp in _targetPresets)
        {
            TargetPreset captured = tp;
            var item = new ToolStripMenuItem(captured.Label);
            item.Click += (_, _) =>
            {
                _activeTarget = captured;
                SaveHotkeyConfig();
                UpdateMenuLabels();
                WriteStatus("target_changed");
            };
            _targetMenuItems[captured.Id] = item;
            targetSub.DropDownItems.Add(item);
        }
        menu.Items.Add(targetSub);

        _autoPasteItem = new ToolStripMenuItem("Auto-paste into target chat after capture") { Checked = _autoPaste };
        _autoPasteItem.Click += (_, _) =>
        {
            _autoPaste = !_autoPaste;
            _autoPasteItem.Checked = _autoPaste;
            SaveHotkeyConfig();
            WriteStatus("config_updated");
        };
        menu.Items.Add(_autoPasteItem);

        _hideHostItem = new ToolStripMenuItem("Hide target AI window while snipping") { Checked = _hideHost };
        _hideHostItem.Click += (_, _) =>
        {
            _hideHost = !_hideHost;
            _hideHostItem.Checked = _hideHost;
            SaveHotkeyConfig();
            WriteStatus("config_updated");
        };
        menu.Items.Add(_hideHostItem);

        var hotkeySub = new ToolStripMenuItem("Change Hotkey");
        foreach (HotkeyPreset p in _presets)
        {
            HotkeyPreset captured = p;
            var item = new ToolStripMenuItem(captured.Label);
            item.Click += (_, _) => SwitchHotkey(captured);
            _presetMenuItems[captured.Id] = item;
            hotkeySub.DropDownItems.Add(item);
        }
        menu.Items.Add(hotkeySub);

        menu.Items.Add(new ToolStripSeparator());

        var integrationsItem = new ToolStripMenuItem("AI Integrations...");
        integrationsItem.Click += (_, _) =>
        {
            var dlg = new IntegrationsWindow(App.ResolveAppRoot(), _dataDir);
            dlg.ShowDialog();
        };
        menu.Items.Add(integrationsItem);

        menu.Items.Add(new ToolStripSeparator());

        var exitItem = new ToolStripMenuItem("Exit Screen Snip");
        exitItem.Click += (_, _) => ExitCleanly();
        menu.Items.Add(exitItem);

        _trayIcon.ContextMenuStrip = menu;
    }

    private string GetHotkeyConfigPath() => Path.Combine(_dataDir, "hotkey-config.json");

    private void LoadPreferences()
    {
        try
        {
            if (File.Exists(_settingsPath))
            {
                var node = JsonNode.Parse(File.ReadAllText(_settingsPath, Encoding.UTF8)) as JsonObject;
                if (node?["hideHost"]?.GetValue<bool>() is bool hh)
                {
                    _hideHost = hh;
                }
            }

            string cfgPath = GetHotkeyConfigPath();
            if (File.Exists(cfgPath))
            {
                var cfg = JsonNode.Parse(File.ReadAllText(cfgPath, Encoding.UTF8)) as JsonObject;
                if (cfg != null)
                {
                    if (cfg["autoPaste"]?.GetValue<bool>() is bool ap) _autoPaste = ap;
                    if (cfg["hideHost"]?.GetValue<bool>() is bool hh) _hideHost = hh;

                    string? hotkeyId = cfg["hotkey"]?.GetValue<string>();
                    if (!string.IsNullOrEmpty(hotkeyId))
                    {
                        HotkeyPreset? matched = _presets.FirstOrDefault(p => p.Id == hotkeyId);
                        if (matched != null) _activePreset = matched;
                    }

                    string? targetId = cfg["targetMode"]?.GetValue<string>();
                    if (!string.IsNullOrEmpty(targetId))
                    {
                        TargetPreset? matched = _targetPresets.FirstOrDefault(t => t.Id == targetId);
                        if (matched != null) _activeTarget = matched;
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
            string json = JsonSerializer.Serialize(new
            {
                hotkey = _activePreset.Id,
                targetMode = _activeTarget.Id,
                autoPaste = _autoPaste,
                hideHost = _hideHost
            }, JsonOptions) + "\n";
            File.WriteAllText(GetHotkeyConfigPath(), json, Encoding.UTF8);
        }
        catch { }
    }

    private void WriteStatus(string note)
    {
        try
        {
            Directory.CreateDirectory(_dataDir);
            string json = JsonSerializer.Serialize(new
            {
                registered = _registered,
                hotkey = _activePreset.Label,
                hotkeyId = _activePreset.Id,
                targetMode = _activeTarget.Id,
                standalone = _standalone,
                pid = Environment.ProcessId,
                autoPaste = _autoPaste,
                hideHost = _hideHost,
                note = note ?? "",
                updatedAt = DateTime.UtcNow.ToString("o")
            }, JsonOptions) + "\n";
            File.WriteAllText(_statusPath, json, Encoding.UTF8);
        }
        catch { }
    }

    private void UpdateMenuLabels()
    {
        string label = _registered ? _activePreset.Label : "Unregistered";
        _snipItem.Text = $"Snip Region ({label})";
        _trayIcon.Text = $"AI Screen Snip ({label})";
        foreach (var kv in _presetMenuItems)
        {
            kv.Value.Checked = _registered && kv.Key == _activePreset.Id;
        }
        foreach (var kv in _targetMenuItems)
        {
            kv.Value.Checked = kv.Key == _activeTarget.Id;
        }
    }

    private bool TryRegister(HotkeyPreset preset)
    {
        try { NativeMethods.UnregisterHotKey(_hotkeySource.Handle, HotkeyId); } catch { }
        bool ok = NativeMethods.RegisterHotKey(_hotkeySource.Handle, HotkeyId, preset.Modifiers, preset.Vk);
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
        HotkeyPreset preferred = _activePreset;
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
                    $"{preferred.Label} is used by another app. Switched to {candidate.Label} (right-click tray icon to change).",
                    ToolTipIcon.Info);
                return;
            }
        }

        WriteStatus("register_failed");
        _trayIcon.ShowBalloonTip(
            4000,
            "Failed to register snip hotkey",
            "All preset hotkeys are in use by other apps. Right-click the tray icon to trigger a snip manually.",
            ToolTipIcon.Warning);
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
            TryRegister(prev);
            _trayIcon.ShowBalloonTip(3000, "Switch failed", preset.Label + " is used by another app. Please choose a different hotkey.", ToolTipIcon.Warning);
        }
    }

    private static bool IsProcessAlive(int pid)
    {
        if (pid <= 0) return false;
        try
        {
            using Process p = Process.GetProcessById(pid);
            return !p.HasExited;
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
                foreach (string f in Directory.GetFiles(_hostsDir, "*.json"))
                {
                    sawAnyHostFile = true;
                    string baseName = Path.GetFileNameWithoutExtension(f);
                    if (int.TryParse(baseName, out int pid))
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

    private bool ShouldAutoExitWithHosts() => !_isCapturing && !HasActiveRegisteredHost();

    private static string GetProcessNameLower(IntPtr hWnd)
    {
        if (hWnd == IntPtr.Zero) return "";
        try
        {
            NativeMethods.GetWindowThreadProcessId(hWnd, out uint pid);
            if (pid == 0) return "";
            using Process p = Process.GetProcessById((int)pid);
            return (p.ProcessName ?? "").ToLowerInvariant();
        }
        catch
        {
            return "";
        }
    }

    private static bool IsKnownAiProcessName(string lowerName)
    {
        if (string.IsNullOrEmpty(lowerName)) return false;
        foreach (string kw in KnownAiProcessKeywords)
        {
            if (lowerName.Contains(kw)) return true;
        }
        return false;
    }

    private static IntPtr GetRootWindow(IntPtr hWnd)
    {
        if (hWnd == IntPtr.Zero) return IntPtr.Zero;
        IntPtr root = NativeMethods.GetAncestor(hWnd, NativeMethods.GA_ROOT);
        return root != IntPtr.Zero ? root : hWnd;
    }

    private void TrackForegroundAiWindow()
    {
        if (_isCapturing) return;
        try
        {
            IntPtr fg = GetRootWindow(NativeMethods.GetForegroundWindow());
            if (fg == IntPtr.Zero || !NativeMethods.IsWindowVisible(fg) || NativeMethods.IsIconic(fg)) return;
            string pname = GetProcessNameLower(fg);
            if (IsKnownAiProcessName(pname))
            {
                _lastKnownAiHwnd = fg;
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

        NativeMethods.EnumWindows((hWnd, _) =>
        {
            try
            {
                if (!NativeMethods.IsWindowVisible(hWnd)) return true;
                string pname = GetProcessNameLower(hWnd);
                if (!pname.Contains(kw)) return true;

                if (NativeMethods.IsIconic(hWnd))
                {
                    if (bestMinimized == IntPtr.Zero) bestMinimized = hWnd;
                    return true;
                }

                if (NativeMethods.GetWindowRect(hWnd, out NativeMethods.RECT r) &&
                    (r.Right - r.Left) >= 200 &&
                    (r.Bottom - r.Top) >= 150)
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
        string mode = _activeTarget.Id;

        if (mode == "clipboard") return IntPtr.Zero;

        if (mode == "active")
        {
            shouldHideTarget = _hideHost;
            return fgBeforeSnip;
        }

        if (mode is "antigravity" or "deepseek")
        {
            IntPtr pinned = FindWindowByProcessKeyword(_activeTarget.ProcessKeyword);
            if (pinned != IntPtr.Zero) shouldHideTarget = _hideHost;
            return pinned;
        }

        string fgName = GetProcessNameLower(fgBeforeSnip);
        if (fgBeforeSnip != IntPtr.Zero && IsKnownAiProcessName(fgName))
        {
            _lastKnownAiHwnd = fgBeforeSnip;
            shouldHideTarget = _hideHost;
            return fgBeforeSnip;
        }

        if (_lastKnownAiHwnd != IntPtr.Zero && NativeMethods.IsWindow(_lastKnownAiHwnd))
        {
            shouldHideTarget = _hideHost;
            return _lastKnownAiHwnd;
        }

        foreach (string kw in KnownAiProcessKeywords)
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

    private void TriggerSnip()
    {
        if (_isCapturing) return;
        _isCapturing = true;

        IntPtr fgBeforeSnip = GetRootWindow(NativeMethods.GetForegroundWindow());

        var worker = new Thread(() =>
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
        })
        {
            IsBackground = true
        };
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
    }

    private static void FocusWindowReliably(IntPtr target)
    {
        if (target == IntPtr.Zero || !NativeMethods.IsWindow(target)) return;

        if (NativeMethods.IsIconic(target))
        {
            NativeMethods.ShowWindowAsync(target, NativeMethods.SW_RESTORE);
            Thread.Sleep(80);
        }

        IntPtr fg = NativeMethods.GetForegroundWindow();
        uint fgThread = fg != IntPtr.Zero ? NativeMethods.GetWindowThreadProcessId(fg, out _) : 0;
        uint targetThread = NativeMethods.GetWindowThreadProcessId(target, out _);
        uint currentThread = NativeMethods.GetCurrentThreadId();

        bool attachedFg = false;
        bool attachedTarget = false;
        try
        {
            if (fgThread != 0 && fgThread != currentThread)
                attachedFg = NativeMethods.AttachThreadInput(currentThread, fgThread, true);
            if (targetThread != 0 && targetThread != currentThread)
                attachedTarget = NativeMethods.AttachThreadInput(currentThread, targetThread, true);

            NativeMethods.SetForegroundWindow(target);
        }
        finally
        {
            if (attachedTarget) NativeMethods.AttachThreadInput(currentThread, targetThread, false);
            if (attachedFg) NativeMethods.AttachThreadInput(currentThread, fgThread, false);
        }
    }

    private static void PressKey(byte vk, bool keyUp = false, bool extended = false)
    {
        byte scan = (byte)NativeMethods.MapVirtualKey(vk, NativeMethods.MAPVK_VK_TO_VSC);
        uint flags = (extended ? NativeMethods.KEYEVENTF_EXTENDEDKEY : 0u) |
                     (keyUp ? NativeMethods.KEYEVENTF_KEYUP : 0u);
        NativeMethods.keybd_event(vk, scan, flags, UIntPtr.Zero);
    }

    private static void SendKeyCombo(byte modifierVk, byte keyVk, bool extendedKey = false)
    {
        PressKey(modifierVk);
        Thread.Sleep(20);
        PressKey(keyVk, extended: extendedKey);
        Thread.Sleep(20);
        PressKey(keyVk, keyUp: true, extended: extendedKey);
        Thread.Sleep(20);
        PressKey(modifierVk, keyUp: true);
    }

    private static void SendSingleKey(byte keyVk, bool extended = false)
    {
        PressKey(keyVk, extended: extended);
        Thread.Sleep(20);
        PressKey(keyVk, keyUp: true, extended: extended);
    }

    private static void WaitForKeysReleased()
    {
        for (int i = 0; i < 12; i++)
        {
            bool anyDown =
                (NativeMethods.GetAsyncKeyState(NativeMethods.VK_MENU) & 0x8000) != 0 ||
                (NativeMethods.GetAsyncKeyState(NativeMethods.VK_CONTROL) & 0x8000) != 0 ||
                (NativeMethods.GetAsyncKeyState(NativeMethods.VK_SHIFT) & 0x8000) != 0 ||
                (NativeMethods.GetAsyncKeyState(NativeMethods.VK_RETURN) & 0x8000) != 0;
            if (!anyDown) break;
            Thread.Sleep(25);
        }
    }

    private static void SendCtrlV()
    {
        WaitForKeysReleased();
        SendKeyCombo(NativeMethods.VK_CONTROL, NativeMethods.VK_V);
    }

    private static void SendShiftEnter()
    {
        SendKeyCombo(NativeMethods.VK_SHIFT, NativeMethods.VK_RETURN);
    }

    private static bool TryClearClipboard()
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                System.Windows.Clipboard.Clear();
                return true;
            }
            catch
            {
                Thread.Sleep(30);
            }
        }
        return false;
    }

    private static string? TryGetClipboardText()
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                return System.Windows.Clipboard.ContainsText()
                    ? System.Windows.Clipboard.GetText()
                    : string.Empty;
            }
            catch
            {
                Thread.Sleep(30);
            }
        }
        return null;
    }

    /// <summary>
    /// Non-destructively probes the last character in the focused chat input by moving to the end,
    /// selecting 1 character backward, copying it, and moving right to restore the caret at the end.
    /// Works across Electron/Chromium webviews, browsers, and native Win32/WPF inputs without UIA.
    /// </summary>
    private static string? ProbeTrailingChatChar()
    {
        if (!TryClearClipboard()) return null;

        // Move caret to very end of input
        SendKeyCombo(NativeMethods.VK_CONTROL, NativeMethods.VK_END, extendedKey: true);
        Thread.Sleep(40);

        // Select 1 character backward
        SendKeyCombo(NativeMethods.VK_SHIFT, NativeMethods.VK_LEFT, extendedKey: true);
        Thread.Sleep(40);

        // Copy selected character (clipboard stays empty if input is empty)
        SendKeyCombo(NativeMethods.VK_CONTROL, NativeMethods.VK_C);
        Thread.Sleep(70);

        string? copied = TryGetClipboardText();

        // Deselect and place caret cleanly back at the end if anything was selected
        if (!string.IsNullOrEmpty(copied))
        {
            SendSingleKey(NativeMethods.VK_RIGHT, extended: true);
            Thread.Sleep(40);
        }

        return copied;
    }

    private static bool TrySetClipboardText(string text)
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                System.Windows.Clipboard.SetText(text);
                return true;
            }
            catch
            {
                Thread.Sleep(30);
            }
        }
        return false;
    }

    private static void RestoreImageToClipboard(string imagePath)
    {
        try
        {
            if (!File.Exists(imagePath)) return;
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.UriSource = new Uri(imagePath);
            bmp.EndInit();
            bmp.Freeze();

            for (int attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    System.Windows.Clipboard.SetImage(bmp);
                    return;
                }
                catch
                {
                    Thread.Sleep(30);
                }
            }
        }
        catch { }
    }

    private void RunCaptureAndPaste(IntPtr fgBeforeSnip)
    {
        if (!File.Exists(_captureExe)) return;

        IntPtr targetWindow = ResolveTargetWindow(fgBeforeSnip, out bool shouldHideTarget);

        string capturesDir = Path.Combine(_dataDir, "captures");
        Directory.CreateDirectory(capturesDir);
        string outPath = Path.Combine(capturesDir, "hotkey_latest.png");

        var args = new StringBuilder();
        args.Append("--out \"").Append(outPath).Append("\" --delay 0");
        if (shouldHideTarget &&
            targetWindow != IntPtr.Zero &&
            NativeMethods.IsWindowVisible(targetWindow) &&
            !NativeMethods.IsIconic(targetWindow))
        {
            args.Append(" --hide-hwnd ").Append(targetWindow.ToInt64());
        }

        var psi = new ProcessStartInfo
        {
            FileName = _captureExe,
            Arguments = args.ToString(),
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = false
        };

        int exitCode;
        string stdout;
        using (Process? p = Process.Start(psi))
        {
            if (p == null) return;
            stdout = p.StandardOutput.ReadToEnd();
            p.WaitForExit();
            exitCode = p.ExitCode;
        }

        if (exitCode != 0) return;

        string? chatNote = ChatPasteHelper.ParseCaptureNote(stdout);

        if (_autoPaste && targetWindow != IntPtr.Zero && NativeMethods.IsWindow(targetWindow))
        {
            FocusWindowReliably(targetWindow);
            Thread.Sleep(240);
            SendCtrlV();

            if (!string.IsNullOrEmpty(chatNote))
            {
                // Give Electron/Chromium enough time to finish reading the PNG from clipboard
                Thread.Sleep(400);

                string? trailingChar = ProbeTrailingChatChar();
                ChatPastePlan? plan = ChatPasteHelper.FormatNoteForPaste(chatNote, trailingChar);
                if (plan != null)
                {
                    if (plan.NeedsNewline)
                    {
                        SendShiftEnter();
                        Thread.Sleep(60);
                    }

                    if (TrySetClipboardText(plan.TextToPaste))
                    {
                        Thread.Sleep(60);
                        SendCtrlV();
                        // Give target app enough time to read pasted text before restoring PNG
                        Thread.Sleep(350);
                        RestoreImageToClipboard(outPath);
                    }
                }
                else
                {
                    RestoreImageToClipboard(outPath);
                }
            }
        }
    }

    private void ExitCleanly()
    {
        Dispose();
        _onExitRequested();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        try { _pollTimer.Stop(); } catch { }
        try { NativeMethods.UnregisterHotKey(_hotkeySource.Handle, HotkeyId); } catch { }
        try { _hotkeySource.RemoveHook(WndProc); } catch { }
        try { _hotkeySource.Dispose(); } catch { }
        try
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
        }
        catch { }
    }
}
