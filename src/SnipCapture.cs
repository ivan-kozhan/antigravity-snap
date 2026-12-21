using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace ScreenSnip
{
    static class NativeMethods
    {
        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        [DllImport("user32.dll")]
        public static extern bool SetProcessDpiAwarenessContext(IntPtr dpiFlag);

        [DllImport("user32.dll")]
        public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        public static extern IntPtr GetAncestor(IntPtr hWnd, uint gaFlags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetWindowTextLength(IntPtr hWnd);

        public const int SW_HIDE = 0;
        public const int SW_SHOW = 5;
        public const uint GA_ROOT = 2;

        public static readonly IntPtr DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = new IntPtr(-4);
    }

    public class SnipOverlayForm : Form
    {
        private readonly Bitmap _screenBmp;
        private readonly Rectangle _virtualBounds;
        private readonly Rectangle _primaryRelative;
        private bool _isDragging = false;
        private Point _startPoint;
        private Point _currentPoint;
        public Rectangle SelectedRect { get; private set; }
        public bool Captured { get; private set; }

        public SnipOverlayForm(Bitmap screenBmp, Rectangle virtualBounds)
        {
            SelectedRect = Rectangle.Empty;
            Captured = false;
            _screenBmp = screenBmp;
            _virtualBounds = virtualBounds;

            Rectangle primary = Screen.PrimaryScreen.Bounds;
            _primaryRelative = new Rectangle(
                primary.Left - virtualBounds.Left,
                primary.Top - virtualBounds.Top,
                primary.Width,
                primary.Height
            );

            this.FormBorderStyle = FormBorderStyle.None;
            this.StartPosition = FormStartPosition.Manual;
            this.Bounds = virtualBounds;
            this.TopMost = true;
            this.ShowInTaskbar = false;
            this.DoubleBuffered = true;
            this.KeyPreview = true;
            this.Cursor = Cursors.Cross;
            this.BackColor = Color.Black;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            this.Activate();
            this.Focus();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape)
            {
                Captured = false;
                this.DialogResult = DialogResult.Cancel;
                this.Close();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Right)
            {
                Captured = false;
                this.DialogResult = DialogResult.Cancel;
                this.Close();
                return;
            }
            if (e.Button == MouseButtons.Left)
            {
                _isDragging = true;
                _startPoint = e.Location;
                _currentPoint = e.Location;
                this.Invalidate();
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_isDragging)
            {
                _currentPoint = e.Location;
                this.Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left && _isDragging)
            {
                _isDragging = false;
                _currentPoint = e.Location;
                Rectangle rect = GetSelectionRectangle();
                if (rect.Width >= 5 && rect.Height >= 5)
                {
                    SelectedRect = rect;
                    Captured = true;
                    this.DialogResult = DialogResult.OK;
                }
                else
                {
                    Captured = false;
                    this.DialogResult = DialogResult.Cancel;
                }
                this.Close();
            }
        }

        private Rectangle GetSelectionRectangle()
        {
            int x = Math.Min(_startPoint.X, _currentPoint.X);
            int y = Math.Min(_startPoint.Y, _currentPoint.Y);
            int w = Math.Abs(_currentPoint.X - _startPoint.X);
            int h = Math.Abs(_currentPoint.Y - _startPoint.Y);

            x = Math.Max(0, Math.Min(x, _screenBmp.Width - 1));
            y = Math.Max(0, Math.Min(y, _screenBmp.Height - 1));
            w = Math.Min(w, _screenBmp.Width - x);
            h = Math.Min(h, _screenBmp.Height - y);

            return new Rectangle(x, y, w, h);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // 1. Draw frozen desktop
            g.DrawImageUnscaled(_screenBmp, 0, 0);

            // 2. Dim overlay
            using (SolidBrush dimBrush = new SolidBrush(Color.FromArgb(120, 0, 0, 0)))
            {
                g.FillRectangle(dimBrush, 0, 0, this.Width, this.Height);
            }

            if (_isDragging)
            {
                Rectangle sel = GetSelectionRectangle();
                if (sel.Width > 0 && sel.Height > 0)
                {
                    // Reveal crisp un-dimmed area
                    g.DrawImage(_screenBmp, sel, sel, GraphicsUnit.Pixel);

                    // Crisp accent border
                    using (Pen borderPen = new Pen(Color.FromArgb(56, 189, 248), 2f))
                    {
                        g.DrawRectangle(borderPen, sel);
                    }

                    // Size badge
                    string label = string.Format("{0} x {1}", sel.Width, sel.Height);
                    using (Font font = new Font("Segoe UI", 9.5f, FontStyle.Bold))
                    {
                        SizeF textSize = g.MeasureString(label, font);
                        int padX = 8;
                        int padY = 4;
                        int badgeW = (int)Math.Ceiling(textSize.Width) + padX * 2;
                        int badgeH = (int)Math.Ceiling(textSize.Height) + padY * 2;
                        int badgeX = sel.X;
                        int badgeY = sel.Y - badgeH - 6;
                        if (badgeY < 4)
                        {
                            badgeY = sel.Y + 6;
                        }
                        if (badgeX + badgeW > this.Width - 4)
                        {
                            badgeX = this.Width - badgeW - 4;
                        }

                        Rectangle badgeRect = new Rectangle(badgeX, badgeY, badgeW, badgeH);
                        using (SolidBrush bg = new SolidBrush(Color.FromArgb(215, 15, 23, 42)))
                        using (SolidBrush fg = new SolidBrush(Color.White))
                        {
                            g.FillRectangle(bg, badgeRect);
                            g.DrawString(label, font, fg, badgeX + padX, badgeY + padY);
                        }
                    }
                }
            }
            else
            {
                // Top-center floating hint on primary monitor
                string hint = "Drag to select region  |  Esc or right-click to cancel";
                using (Font font = new Font("Segoe UI", 11f, FontStyle.Regular))
                {
                    SizeF textSize = g.MeasureString(hint, font);
                    int padX = 18;
                    int padY = 10;
                    int boxW = (int)Math.Ceiling(textSize.Width) + padX * 2;
                    int boxH = (int)Math.Ceiling(textSize.Height) + padY * 2;
                    int boxX = _primaryRelative.Left + (_primaryRelative.Width - boxW) / 2;
                    int boxY = _primaryRelative.Top + 28;

                    Rectangle boxRect = new Rectangle(boxX, boxY, boxW, boxH);
                    using (SolidBrush bg = new SolidBrush(Color.FromArgb(220, 15, 23, 42)))
                    using (Pen border = new Pen(Color.FromArgb(140, 56, 189, 248), 1.5f))
                    using (SolidBrush fg = new SolidBrush(Color.White))
                    {
                        g.FillRectangle(bg, boxRect);
                        g.DrawRectangle(border, boxRect);
                        g.DrawString(hint, font, fg, boxX + padX, boxY + padY);
                    }
                }
            }
        }
    }

    static class Program
    {
        static string JsonEscape(string s)
        {
            if (s == null) return "";
            StringBuilder sb = new StringBuilder();
            foreach (char c in s)
            {
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '"': sb.Append("\\\""); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default: sb.Append(c); break;
                }
            }
            return sb.ToString();
        }

        static void WriteStdout(string line)
        {
            try
            {
                byte[] bytes = Encoding.UTF8.GetBytes(line + "\n");
                using (Stream stdout = Console.OpenStandardOutput())
                {
                    stdout.Write(bytes, 0, bytes.Length);
                    stdout.Flush();
                }
            }
            catch { }
        }

        static bool IsAppMainWindowSize(IntPtr hWnd)
        {
            NativeMethods.RECT r;
            if (!NativeMethods.GetWindowRect(hWnd, out r)) return false;
            return (r.Right - r.Left) >= 200 && (r.Bottom - r.Top) >= 150;
        }

        static List<IntPtr> FindHostWindows(string processKeyword)
        {
            List<IntPtr> result = new List<IntPtr>();
            string kw = (processKeyword ?? "antigravity").ToLowerInvariant();
            NativeMethods.EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
            {
                try
                {
                    if (!NativeMethods.IsWindowVisible(hWnd) || NativeMethods.IsIconic(hWnd))
                        return true;
                    if (!IsAppMainWindowSize(hWnd))
                        return true;
                    uint pid;
                    NativeMethods.GetWindowThreadProcessId(hWnd, out pid);
                    if (pid == 0) return true;
                    using (Process proc = Process.GetProcessById((int)pid))
                    {
                        string pname = (proc.ProcessName ?? "").ToLowerInvariant();
                        if (pname.Contains(kw))
                        {
                            result.Add(hWnd);
                        }
                    }
                }
                catch { }
                return true;
            }, IntPtr.Zero);

            return result;
        }

        [STAThread]
        static int Main(string[] args)
        {
            try
            {
                if (!NativeMethods.SetProcessDpiAwarenessContext(NativeMethods.DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2))
                {
                    NativeMethods.SetProcessDPIAware();
                }
            }
            catch
            {
                try { NativeMethods.SetProcessDPIAware(); } catch { }
            }

            string outPath = null;
            int delayMs = 0;
            bool copyClipboard = true;
            bool selfTest = false;
            bool hideHost = false;
            string hideProcess = "antigravity";
            long hideHwndVal = 0;

            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--out" && i + 1 < args.Length)
                {
                    outPath = args[++i];
                }
                else if (args[i] == "--delay" && i + 1 < args.Length)
                {
                    int.TryParse(args[++i], out delayMs);
                }
                else if (args[i] == "--no-clipboard")
                {
                    copyClipboard = false;
                }
                else if (args[i] == "--hide-host")
                {
                    hideHost = true;
                }
                else if (args[i] == "--hide-process" && i + 1 < args.Length)
                {
                    hideHost = true;
                    hideProcess = args[++i];
                }
                else if (args[i] == "--hide-hwnd" && i + 1 < args.Length)
                {
                    if (long.TryParse(args[++i], out hideHwndVal) && hideHwndVal != 0)
                    {
                        hideHost = true;
                    }
                }
                else if (args[i] == "--self-test")
                {
                    selfTest = true;
                }
            }

            if (selfTest)
            {
                Rectangle vb = SystemInformation.VirtualScreen;
                List<IntPtr> found = FindHostWindows(hideProcess);
                WriteStdout(string.Format(
                    "{{\"status\":\"self-test-ok\",\"virtualWidth\":{0},\"virtualHeight\":{1},\"hostWindows\":{2}}}",
                    vb.Width, vb.Height, found.Count
                ));
                return 0;
            }

            if (string.IsNullOrEmpty(outPath))
            {
                outPath = Path.Combine(Path.GetTempPath(), "snip_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ".png");
            }

            List<IntPtr> hiddenWindows = new List<IntPtr>();
            IntPtr prevForeground = NativeMethods.GetForegroundWindow();

            try
            {
                if (hideHost)
                {
                    if (hideHwndVal != 0)
                    {
                        IntPtr specific = new IntPtr(hideHwndVal);
                        if (NativeMethods.IsWindowVisible(specific) && !NativeMethods.IsIconic(specific))
                        {
                            hiddenWindows.Add(specific);
                        }
                    }
                    else
                    {
                        hiddenWindows = FindHostWindows(hideProcess);
                    }
                    foreach (IntPtr hWnd in hiddenWindows)
                    {
                        NativeMethods.ShowWindow(hWnd, NativeMethods.SW_HIDE);
                    }
                    // Wait for DWM compositor to repaint without the hidden window
                    Thread.Sleep(delayMs > 0 ? Math.Min(delayMs, 15000) : 200);
                }
                else if (delayMs > 0)
                {
                    Thread.Sleep(Math.Min(delayMs, 15000));
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                Rectangle virtualBounds = SystemInformation.VirtualScreen;
                using (Bitmap screenBmp = new Bitmap(virtualBounds.Width, virtualBounds.Height, PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(screenBmp))
                    {
                        g.CopyFromScreen(virtualBounds.Left, virtualBounds.Top, 0, 0, virtualBounds.Size, CopyPixelOperation.SourceCopy);
                    }

                    using (SnipOverlayForm overlay = new SnipOverlayForm(screenBmp, virtualBounds))
                    {
                        overlay.ShowDialog();

                        if (!overlay.Captured || overlay.SelectedRect.Width < 5 || overlay.SelectedRect.Height < 5)
                        {
                            WriteStdout("{\"status\":\"cancelled\"}");
                            return 2;
                        }

                        string dir = Path.GetDirectoryName(outPath);
                        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                        {
                            Directory.CreateDirectory(dir);
                        }

                        using (Bitmap cropped = screenBmp.Clone(overlay.SelectedRect, screenBmp.PixelFormat))
                        {
                            cropped.Save(outPath, ImageFormat.Png);

                            bool copied = false;
                            if (copyClipboard)
                            {
                                try
                                {
                                    Clipboard.SetImage(cropped);
                                    copied = true;
                                }
                                catch
                                {
                                    copied = false;
                                }
                            }

                            WriteStdout(string.Format(
                                "{{\"status\":\"ok\",\"path\":\"{0}\",\"width\":{1},\"height\":{2},\"clipboard\":{3}}}",
                                JsonEscape(outPath),
                                cropped.Width,
                                cropped.Height,
                                copied ? "true" : "false"
                            ));
                            return 0;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                WriteStdout(string.Format(
                    "{{\"status\":\"error\",\"message\":\"{0}\"}}",
                    JsonEscape(ex.Message)
                ));
                return 1;
            }
            finally
            {
                if (hiddenWindows.Count > 0)
                {
                    foreach (IntPtr hWnd in hiddenWindows)
                    {
                        try { NativeMethods.ShowWindow(hWnd, NativeMethods.SW_SHOW); } catch { }
                    }
                    try
                    {
                        IntPtr target = hiddenWindows.Contains(prevForeground) ? prevForeground : hiddenWindows[0];
                        NativeMethods.SetForegroundWindow(target);
                    }
                    catch { }
                }
            }
        }
    }
}
