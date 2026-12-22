using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using ScreenSnip.Capture.Rendering;
using ScreenSnip.Capture.Windows;
using ScreenSnip.Core;
using SystemInformation = System.Windows.Forms.SystemInformation;
using WpfApplication = System.Windows.Application;
using WpfClipboard = System.Windows.Clipboard;

namespace ScreenSnip.Capture;

public partial class App : WpfApplication
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        int exitCode = RunCapture(e.Args);
        Shutdown(exitCode);
    }

    private static void WriteStdout(string line)
    {
        try
        {
            byte[] bytes = Encoding.UTF8.GetBytes(line + "\n");
            using Stream stdout = Console.OpenStandardOutput();
            stdout.Write(bytes, 0, bytes.Length);
            stdout.Flush();
        }
        catch { }
    }

    private static bool IsAppMainWindowSize(IntPtr hWnd)
    {
        if (!NativeMethods.GetWindowRect(hWnd, out NativeMethods.RECT r)) return false;
        return (r.Right - r.Left) >= 200 && (r.Bottom - r.Top) >= 150;
    }

    private static List<IntPtr> FindHostWindows(string? processKeyword)
    {
        var result = new List<IntPtr>();
        string kw = (processKeyword ?? "antigravity").ToLowerInvariant();
        NativeMethods.EnumWindows((hWnd, _) =>
        {
            try
            {
                if (!NativeMethods.IsWindowVisible(hWnd) || NativeMethods.IsIconic(hWnd))
                    return true;
                if (!IsAppMainWindowSize(hWnd))
                    return true;
                NativeMethods.GetWindowThreadProcessId(hWnd, out uint pid);
                if (pid == 0) return true;
                using Process proc = Process.GetProcessById((int)pid);
                string pname = (proc.ProcessName ?? "").ToLowerInvariant();
                if (pname.Contains(kw))
                {
                    result.Add(hWnd);
                }
            }
            catch { }
            return true;
        }, IntPtr.Zero);

        return result;
    }

    private static int RunCapture(string[] args)
    {
        NativeMethods.EnablePerMonitorDpiAwareness();

        string? outPath = null;
        int delayMs = 0;
        bool copyClipboard = true;
        bool selfTest = false;
        bool hideHost = false;
        string hideProcess = "antigravity";
        long hideHwndVal = 0;
        int initialNoteNumber = 1;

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
            else if (args[i] == "--note-number" && i + 1 < args.Length)
            {
                if (int.TryParse(args[++i], out int parsedNum) && parsedNum > 0)
                {
                    initialNoteNumber = parsedNum;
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
            WriteStdout(JsonSerializer.Serialize(new
            {
                status = "self-test-ok",
                virtualWidth = vb.Width,
                virtualHeight = vb.Height,
                hostWindows = found.Count
            }));
            return 0;
        }

        if (string.IsNullOrEmpty(outPath))
        {
            outPath = Path.Combine(Path.GetTempPath(), "snip_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ".png");
        }

        var hiddenWindows = new List<IntPtr>();
        IntPtr prevForeground = NativeMethods.GetForegroundWindow();

        try
        {
            if (hideHost)
            {
                if (hideHwndVal != 0)
                {
                    var specific = new IntPtr(hideHwndVal);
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
                    NativeMethods.ShowWindowAsync(hWnd, NativeMethods.SW_MINIMIZE);
                }

                // Wait for async minimize to take effect and DWM animation to settle before grabbing the screen
                if (hiddenWindows.Count > 0)
                {
                    var sw = Stopwatch.StartNew();
                    while (sw.ElapsedMilliseconds < 250)
                    {
                        bool allMinimized = true;
                        foreach (IntPtr hWnd in hiddenWindows)
                        {
                            if (NativeMethods.IsWindow(hWnd) && !NativeMethods.IsIconic(hWnd))
                            {
                                allMinimized = false;
                                break;
                            }
                        }
                        if (allMinimized) break;
                        Thread.Sleep(25);
                    }
                    int settleMs = delayMs > 0 ? Math.Min(delayMs, 15000) : 180;
                    Thread.Sleep(settleMs);
                }
                else if (delayMs > 0)
                {
                    Thread.Sleep(Math.Min(delayMs, 15000));
                }
            }
            else if (delayMs > 0)
            {
                Thread.Sleep(Math.Min(delayMs, 15000));
            }

            Rectangle virtualBounds = SystemInformation.VirtualScreen;
            using var screenBmp = new Bitmap(virtualBounds.Width, virtualBounds.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(screenBmp))
            {
                g.CopyFromScreen(virtualBounds.Left, virtualBounds.Top, 0, 0, virtualBounds.Size, CopyPixelOperation.SourceCopy);
            }

            var overlay = new SnipOverlayWindow(screenBmp, virtualBounds, initialNoteNumber);
            overlay.ShowDialog();

            if (!overlay.Captured || overlay.SelectedRect.Width < 5 || overlay.SelectedRect.Height < 5)
            {
                WriteStdout("{\"status\":\"cancelled\"}");
                return 2;
            }

            string? dir = Path.GetDirectoryName(outPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            using Bitmap exported = overlay.CreateExportBitmap();
            exported.Save(outPath, ImageFormat.Png);

            bool copied = false;
            if (copyClipboard)
            {
                try
                {
                    WpfClipboard.SetImage(MarkupRenderer.CreateBitmapSource(exported));
                    copied = true;
                }
                catch
                {
                    copied = false;
                }
            }

            string? note = string.IsNullOrEmpty(overlay.ChatNote) ? null : overlay.ChatNote;
            int? noteNumber = overlay.ChatNoteNumber;
            var jsonOptions = new JsonSerializerOptions
            {
                DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
            };

            WriteStdout(JsonSerializer.Serialize(new
            {
                status = "ok",
                path = outPath,
                width = exported.Width,
                height = exported.Height,
                clipboard = copied,
                note,
                noteNumber
            }, jsonOptions));
            return 0;
        }
        catch (Exception ex)
        {
            WriteStdout(JsonSerializer.Serialize(new
            {
                status = "error",
                message = ex.Message
            }));
            return 1;
        }
        finally
        {
            if (hiddenWindows.Count > 0)
            {
                foreach (IntPtr hWnd in hiddenWindows)
                {
                    try
                    {
                        if (NativeMethods.IsWindow(hWnd) && NativeMethods.IsIconic(hWnd))
                        {
                            NativeMethods.ShowWindowAsync(hWnd, NativeMethods.SW_RESTORE);
                        }
                    }
                    catch { }
                }
                try
                {
                    IntPtr target = hiddenWindows.Contains(prevForeground) ? prevForeground : hiddenWindows[0];
                    if (NativeMethods.IsWindow(target))
                    {
                        NativeMethods.SetForegroundWindow(target);
                    }
                }
                catch { }
            }
        }
    }
}
