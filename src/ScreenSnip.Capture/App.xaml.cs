using System.Collections.Specialized;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using ScreenSnip.Capture.Models;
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

            var overlay = new SnipOverlayWindow(screenBmp, virtualBounds);
            overlay.ShowDialog();

            if (!overlay.Captured || overlay.CapturedAreas.Count == 0)
            {
                WriteStdout("{\"status\":\"cancelled\"}");
                return 2;
            }

            string? dir = Path.GetDirectoryName(outPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string baseDir = string.IsNullOrEmpty(dir) ? Path.GetTempPath() : dir;
            string baseName = Path.GetFileNameWithoutExtension(outPath);
            string ext = Path.GetExtension(outPath);
            if (string.IsNullOrEmpty(ext)) ext = ".png";

            var exportedCaptures = new List<object>();
            var exportedPaths = new List<string>();
            var allFormattedNotes = new List<string?>();
            Bitmap? singleExportedBitmap = null;
            int firstWidth = 0;
            int firstHeight = 0;

            try
            {
                IReadOnlyList<SnapArea> areas = overlay.CapturedAreas;
                for (int i = 0; i < areas.Count; i++)
                {
                    SnapArea area = areas[i];
                    string itemPath = areas.Count == 1
                        ? outPath
                        : Path.Combine(baseDir, $"{baseName}_{i + 1}{ext}");

                    Bitmap exported = overlay.CreateExportBitmap(area);
                    try
                    {
                        exported.Save(itemPath, ImageFormat.Png);
                        if (i == 0)
                        {
                            firstWidth = exported.Width;
                            firstHeight = exported.Height;
                        }

                        string? formattedNote = ChatPasteHelper.FormatNoteWithTag(area.NoteText, area.NoteTag);
                        allFormattedNotes.Add(formattedNote);
                        exportedPaths.Add(itemPath);
                        exportedCaptures.Add(new
                        {
                            path = itemPath,
                            width = exported.Width,
                            height = exported.Height,
                            tag = area.NoteTag,
                            note = formattedNote
                        });

                        if (areas.Count == 1)
                        {
                            singleExportedBitmap = exported;
                            exported = null!;
                        }
                    }
                    finally
                    {
                        exported?.Dispose();
                    }
                }

                bool copied = false;
                if (copyClipboard)
                {
                    try
                    {
                        if (singleExportedBitmap != null)
                        {
                            WpfClipboard.SetImage(MarkupRenderer.CreateBitmapSource(singleExportedBitmap));
                            copied = true;
                        }
                        else if (exportedPaths.Count > 1)
                        {
                            var files = new StringCollection();
                            foreach (string p in exportedPaths)
                            {
                                files.Add(p);
                            }
                            WpfClipboard.SetFileDropList(files);
                            copied = true;
                        }
                    }
                    catch
                    {
                        copied = false;
                    }
                }

                string? combinedNote = ChatPasteHelper.FormatNotesBlock(allFormattedNotes);
                var jsonOptions = new JsonSerializerOptions
                {
                    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
                };

                WriteStdout(JsonSerializer.Serialize(new
                {
                    status = "ok",
                    path = exportedPaths[0],
                    width = firstWidth,
                    height = firstHeight,
                    clipboard = copied,
                    note = combinedNote,
                    captures = exportedCaptures
                }, jsonOptions));
                return 0;
            }
            finally
            {
                singleExportedBitmap?.Dispose();
            }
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
