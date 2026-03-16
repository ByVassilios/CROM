using Microsoft.Win32;

namespace Crom.Common;

/// <summary>
/// Manages the application's "Start with Windows" setting in:
/// HKCU\SOFTWARE\Microsoft\Windows\CurrentVersion\Run
///
/// HKCU is used so admin rights are not required.
/// </summary>
public static class StartupManager
{
    private const string StartupRegistryKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
    private const string ApplicationName = "CROM";

    /// <summary>
    /// True when startup is enabled and the registry entry points to this executable.
    /// </summary>
    public static bool IsStartupEnabled
    {
        get
        {
            try
            {
                using RegistryKey? key = OpenStartupKey(writable: false);
                if (key is null)
                {
                    return false;
                }

                string? registeredExecutable = ReadRegisteredExecutablePath(key);
                if (string.IsNullOrWhiteSpace(registeredExecutable))
                {
                    return false;
                }

                string currentExecutable = Application.ExecutablePath;

                // Compare normalized absolute paths to avoid false mismatches.
                return PathsEqual(registeredExecutable, currentExecutable);
            }
            catch (Exception ex)
            {
                Logger.Log($"Failed to check startup status: {ex.Message}");
                return false;
            }
        }
    }

    /// <summary>
    /// Enables or disables startup for the current executable.
    /// </summary>
    /// <param name="enable">True to enable startup, false to disable.</param>
    /// <returns>True if registry update succeeds, otherwise false.</returns>
    public static bool SetStartupEnabled(bool enable)
    {
        try
        {
            using RegistryKey? key = OpenStartupKey(writable: true);
            if (key is null)
            {
                Logger.Log("Failed to open startup registry key for writing.");
                return false;
            }

            if (enable)
            {
                string currentExecutable = Application.ExecutablePath;
                string registryValue = Quote(currentExecutable);

                key.SetValue(ApplicationName, registryValue, RegistryValueKind.String);
                Logger.Log($"Enabled startup: {ApplicationName} -> {registryValue}");
            }
            else
            {
                // Delete only if present; do nothing if already absent.
                key.DeleteValue(ApplicationName, throwOnMissingValue: false);
                Logger.Log($"Disabled startup for {ApplicationName}");
            }

            return true;
        }
        catch (UnauthorizedAccessException ex)
        {
            Logger.Log($"Access denied when modifying startup registry: {ex.Message}");
            return false;
        }
        catch (Exception ex)
        {
            Logger.Log($"Failed to modify startup setting: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// Removes the startup entry if it exists.
    /// Useful for uninstall/cleanup scenarios.
    /// </summary>
    public static void CleanupStartupEntry()
    {
        try
        {
            using RegistryKey? key = OpenStartupKey(writable: true);
            if (key is null)
            {
                return;
            }

            key.DeleteValue(ApplicationName, throwOnMissingValue: false);
            Logger.Log($"Cleaned up startup entry for {ApplicationName}");
        }
        catch (Exception ex)
        {
            Logger.Log($"Failed to cleanup startup entry: {ex.Message}");
        }
    }

    private static RegistryKey? OpenStartupKey(bool writable)
    {
        return Registry.CurrentUser.OpenSubKey(StartupRegistryKey, writable);
    }

    private static string? ReadRegisteredExecutablePath(RegistryKey key)
    {
        object? rawValue = key.GetValue(ApplicationName);
        if (rawValue is null)
        {
            return null;
        }

        // The Run value is typically quoted. Remove outer quotes only.
        return rawValue.ToString()?.Trim().Trim('"');
    }

    private static bool PathsEqual(string leftPath, string rightPath)
    {
        try
        {
            string fullLeft = Path.GetFullPath(leftPath);
            string fullRight = Path.GetFullPath(rightPath);

            return string.Equals(fullLeft, fullRight, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            // If normalization fails (invalid path), fall back to raw compare.
            return string.Equals(leftPath, rightPath, StringComparison.OrdinalIgnoreCase);
        }
    }

    private static string Quote(string value) => $"\"{value}\"";
}
