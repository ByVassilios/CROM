using Crom.App;
using Crom.Common;

namespace Crom;

/// <summary>
/// Application entry point.
/// Initializes WinForms and runs the tray-based app context.
/// </summary>
internal static class Program
{
    private const string SingleInstanceMutexName = "Local\\CROM.TrayApp.SingleInstance";
    private static Mutex? _singleInstanceMutex;

    [STAThread]
    private static void Main()
    {
        if (!TryAcquireSingleInstance())
        {
            return;
        }

        Logger.Reset();
        Logger.Log("CROM starting.");

        // Subscribe once so shutdown is always logged, even if exceptions occur later.
        Application.ApplicationExit += OnApplicationExit;

        ApplicationConfiguration.Initialize();
        Application.SetColorMode(SystemColorMode.Dark);
        Application.Run(new TrayAppContext());
    }

    private static bool TryAcquireSingleInstance()
    {
        _singleInstanceMutex = new Mutex(
            initiallyOwned: true,
            SingleInstanceMutexName,
            out bool createdNew
        );

        if (createdNew)
        {
            return true;
        }

        _singleInstanceMutex.Dispose();
        _singleInstanceMutex = null;
        return false;
    }

    /// <summary>
    /// Final process-exit hook for diagnostics/logging.
    /// </summary>
    private static void OnApplicationExit(object? sender, EventArgs e)
    {
        Logger.Log("CROM shutting down.");

        if (_singleInstanceMutex is not null)
        {
            _singleInstanceMutex.ReleaseMutex();
            _singleInstanceMutex.Dispose();
            _singleInstanceMutex = null;
        }

        // Startup entry is intentionally NOT removed here.
        // If removed on each exit, "Start with Windows" would effectively never persist.
        // Cleanup is handled explicitly (e.g., uninstall/cleanup flow) when needed.
    }
}
