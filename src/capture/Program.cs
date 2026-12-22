using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace ScreenSnip
{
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

                        using (Bitmap exported = overlay.CreateExportBitmap())
                        {
                            exported.Save(outPath, ImageFormat.Png);

                            bool copied = false;
                            if (copyClipboard)
                            {
                                try
                                {
                                    Clipboard.SetImage(exported);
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
                                exported.Width,
                                exported.Height,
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
