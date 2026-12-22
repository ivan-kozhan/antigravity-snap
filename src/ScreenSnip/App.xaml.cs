using System.IO;
using System.Windows;
using ScreenSnip.Core;
using ScreenSnip.Windows;
using WpfApplication = System.Windows.Application;

namespace ScreenSnip;

public partial class App : WpfApplication
{
    private const string MutexName = "Local\\AntigravityScreenSnipHotkey_v1";
    private const string QuitEventName = "Local\\AntigravityScreenSnipHotkey_Quit_v1";

    private Mutex? _instanceMutex;
    private EventWaitHandle? _quitEvent;
    private TrayHost? _trayHost;

    internal static string ResolveAppRoot()
    {
        string baseDir = AppContext.BaseDirectory.TrimEnd('\\', '/');
        string leaf = Path.GetFileName(baseDir);
        if (string.Equals(leaf, "bin", StringComparison.OrdinalIgnoreCase))
        {
            string? parent = Path.GetDirectoryName(baseDir);
            if (!string.IsNullOrEmpty(parent))
            {
                return parent;
            }
        }
        return baseDir;
    }

    private static string ResolveDefaultCaptureExe()
    {
        string baseDir = AppContext.BaseDirectory;
        string inBin = Path.Combine(baseDir, "bin", "snip-capture.exe");
        if (File.Exists(inBin))
        {
            return inBin;
        }
        return Path.Combine(baseDir, "snip-capture.exe");
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        NativeMethods.EnablePerMonitorDpiAwareness();

        string[] args = e.Args;
        string dataDir = IntegrationsManager.GetDefaultDataDir();
        string captureExe = ResolveDefaultCaptureExe();
        bool replace = false;
        bool explicitStandalone = false;
        bool hasParentPid = false;
        int parentPid = 0;

        bool quitOnly = false;
        bool configureIntegrations = false;
        bool removeAllIntegrations = false;
        string? applyIntegrationsCsv = null;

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
                using EventWaitHandle oldQuit = EventWaitHandle.OpenExisting(QuitEventName);
                oldQuit.Set();
            }
            catch { }
            Shutdown(0);
            return;
        }

        if (removeAllIntegrations)
        {
            try { IntegrationsManager.RemoveAll(); } catch { }
            Shutdown(0);
            return;
        }

        if (applyIntegrationsCsv != null)
        {
            try
            {
                string[] ids = applyIntegrationsCsv.Split(',', StringSplitOptions.RemoveEmptyEntries);
                IntegrationsManager.ApplyMany(ids, ResolveAppRoot(), dataDir);
            }
            catch { }
            Shutdown(0);
            return;
        }

        if (configureIntegrations)
        {
            var dlg = new IntegrationsWindow(ResolveAppRoot(), dataDir);
            dlg.ShowDialog();
            Shutdown(0);
            return;
        }

        bool standalone = !hasParentPid || explicitStandalone;

        if (replace)
        {
            try
            {
                using EventWaitHandle oldQuit = EventWaitHandle.OpenExisting(QuitEventName);
                oldQuit.Set();
                Thread.Sleep(700);
            }
            catch { }
        }

        _instanceMutex = new Mutex(true, MutexName, out bool createdNew);
        if (!createdNew)
        {
            Shutdown(0);
            return;
        }

        _quitEvent = new EventWaitHandle(false, EventResetMode.ManualReset, QuitEventName);
        _quitEvent.Reset();

        _trayHost = new TrayHost(
            dataDir,
            captureExe,
            _quitEvent,
            parentPid,
            standalone,
            () => Shutdown(0));
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _trayHost?.Dispose();
        _quitEvent?.Dispose();
        _instanceMutex?.Dispose();
        base.OnExit(e);
    }
}
