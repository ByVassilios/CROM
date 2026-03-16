using Crom.Common;

namespace Crom.Configuration;

/// <summary>
/// Resolves where the app should read/write its runtime configuration.
///
/// Current location:
/// %LocalAppData%\CROM\config.ini
///
/// Legacy location (old versions):
/// <app folder>\config.ini
/// </summary>
public static class ConfigPaths
{
    private const string AppFolderName = "CROM";
    private const string ConfigFileName = "config.ini";

    /// <summary>
    /// Returns the runtime config path in LocalAppData.
    /// If a legacy config exists in the executable folder, it is migrated once.
    /// </summary>
    public static string GetRuntimeConfigPath()
    {
        string runtimePath = GetAppDataConfigPath();

        if (File.Exists(runtimePath))
        {
            return runtimePath;
        }

        TryMigrateLegacyConfig(runtimePath);
        return runtimePath;
    }

    private static string GetAppDataConfigPath()
    {
        string localAppData = Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData
        );

        return Path.Combine(localAppData, AppFolderName, ConfigFileName);
    }

    private static string GetLegacyConfigPath()
    {
        return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ConfigFileName);
    }

    /// <summary>
    /// Copies legacy config into LocalAppData when present.
    /// Failures are logged and ignored so startup can continue.
    /// </summary>
    private static void TryMigrateLegacyConfig(string runtimePath)
    {
        string legacyPath = GetLegacyConfigPath();
        if (!File.Exists(legacyPath))
        {
            return;
        }

        try
        {
            EnsureParentDirectoryExists(runtimePath);
            File.Copy(legacyPath, runtimePath, overwrite: true);

            Logger.Log($"Migrated config from legacy path '{legacyPath}' to '{runtimePath}'.");
        }
        catch (Exception ex)
        {
            Logger.Log(
                $"Failed to migrate legacy config from '{legacyPath}' to '{runtimePath}': {ex.Message}"
            );
        }
    }

    private static void EnsureParentDirectoryExists(string filePath)
    {
        string? directory = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }
    }
}
