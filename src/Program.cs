using Crom.App;
using Crom.Common;

namespace Crom;

/// <summary>
/// Application entry point.
/// Initializes WinForms and runs the tray-based app context.
/// </summary>
internal static class Program
{
    [STAThread]
    private static void Main()
    {
        Logger.Reset();
        Logger.Log("CROM starting.");

        // Subscribe once so shutdown is always logged, even if exceptions occur later.
        Application.ApplicationExit += OnApplicationExit;

        ApplicationConfiguration.Initialize();
        Application.Run(new TrayAppContext());
    }

    /// <summary>
    /// Final process-exit hook for diagnostics/logging.
    /// </summary>
    private static void OnApplicationExit(object? sender, EventArgs e)
    {
        Logger.Log("CROM shutting down.");

        // Startup entry is intentionally NOT removed here.
        // If removed on each exit, "Start with Windows" would effectively never persist.
        // Cleanup is handled explicitly (e.g., uninstall/cleanup flow) when needed.
    }
}
