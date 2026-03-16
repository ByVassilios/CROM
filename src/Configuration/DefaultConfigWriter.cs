using System.Text;
using Crom.Common;

namespace Crom.Configuration;

/// <summary>
/// Creates a starter INI config file when none exists yet.
/// </summary>
public static class DefaultConfigWriter
{
    private const string DefaultListenUrl = "http://localhost:6969/message/";
    private const string PlaceholderWebhook =
        "https://discord.com/api/webhooks/TEST_WEBHOOK_ID/TEST_WEBHOOK_TOKEN";

    /// <summary>
    /// Ensures the configuration file exists.
    /// - Returns true if it already exists.
    /// - Creates parent directory + default file when missing.
    /// </summary>
    public static bool EnsureExists(string configPath)
    {
        if (File.Exists(configPath))
        {
            return true;
        }

        try
        {
            EnsureParentDirectoryExists(configPath);
            File.WriteAllLines(configPath, BuildDefaultLines(), Encoding.UTF8);

            Logger.Log($"Created default config at {configPath}.");
            return true;
        }
        catch (Exception ex)
        {
            Logger.Log($"Failed to create default config: {ex}");
            return false;
        }
    }

    /// <summary>
    /// Returns the default INI content shown to first-time users.
    /// </summary>
    public static IReadOnlyList<string> GetDefaultLines()
    {
        // Keep public API name for compatibility.
        return BuildDefaultLines();
    }

    private static void EnsureParentDirectoryExists(string filePath)
    {
        string? directoryPath = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrWhiteSpace(directoryPath))
        {
            Directory.CreateDirectory(directoryPath);
        }
    }

    private static IReadOnlyList<string> BuildDefaultLines()
    {
        return
        [
            // General app settings
            "[General]",
            "StartWithWindows=false",
            string.Empty,
            // Listener + relay targets
            "[Webhooks]",
            $"ListenUrl={DefaultListenUrl}",
            $"ConanWebhookURL={DefaultListenUrl}", // legacy key kept for compatibility
            "DiscordWebhookURLs=",
            "DiscordWebhookURL=",
            string.Empty,
            // Optional sender color overrides
            "[NameColors]",
            "TestUser=#33A1FF",
            "AnotherUser=#FF8844",
            string.Empty,
            // Optional sender-specific webhook routing
            "[SenderWebhooks]",
            $"TestUser={PlaceholderWebhook}",
            $"AnotherUser={PlaceholderWebhook}",
        ];
    }
}
