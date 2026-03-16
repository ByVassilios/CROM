// Signature: CROM-Reviewed-2026-03-14
namespace Crom.Common;

public static class Logger
{
    // Guards all file operations so writes/rotation are thread-safe.
    private static readonly object SyncRoot = new();

    // Main log file next to the app executable.
    private static readonly string LogPath = Path.Combine(
        AppDomain.CurrentDomain.BaseDirectory,
        "app.log"
    );

    // Rotate when current log reaches this size (~1 MB).
    private const long MaxLogSizeBytes = 1_000_000;

    // Keep app.log.1 .. app.log.3
    private const int MaxArchiveFiles = 3;

    public static void Reset()
    {
        lock (SyncRoot)
        {
            EnsureLogDirectoryExists();
            File.WriteAllText(LogPath, string.Empty);
        }
    }

    public static void Log(string message)
    {
        // Defensive fallback so logging never throws on null message input.
        string safeMessage = message ?? string.Empty;
        string line = FormatLogLine(safeMessage);

        lock (SyncRoot)
        {
            EnsureLogDirectoryExists();
            RotateIfNeeded();
            File.AppendAllText(LogPath, line + Environment.NewLine);
        }
    }

    private static string FormatLogLine(string message)
    {
        return $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}";
    }

    private static void EnsureLogDirectoryExists()
    {
        string? directoryPath = Path.GetDirectoryName(LogPath);
        if (!string.IsNullOrWhiteSpace(directoryPath))
        {
            Directory.CreateDirectory(directoryPath);
        }
    }

    private static void RotateIfNeeded()
    {
        if (!File.Exists(LogPath))
        {
            return;
        }

        long currentSize = new FileInfo(LogPath).Length;
        if (currentSize < MaxLogSizeBytes)
        {
            return;
        }

        // 1) Remove the oldest archive if present (app.log.3).
        string oldestArchivePath = $"{LogPath}.{MaxArchiveFiles}";
        if (File.Exists(oldestArchivePath))
        {
            File.Delete(oldestArchivePath);
        }

        // 2) Shift archives upward:
        //    app.log.2 -> app.log.3
        //    app.log.1 -> app.log.2
        for (int i = MaxArchiveFiles - 1; i >= 1; i--)
        {
            string source = $"{LogPath}.{i}";
            if (!File.Exists(source))
            {
                continue;
            }

            string target = $"{LogPath}.{i + 1}";
            File.Move(source, target, overwrite: true);
        }

        // 3) Archive current file as app.log.1; a new app.log is created on next append.
        File.Move(LogPath, $"{LogPath}.1", overwrite: true);
    }
}
