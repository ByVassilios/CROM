using Crom.Common;

namespace Crom.Configuration;

/// <summary>
/// Represents the runtime configuration used by the relay.
/// The class is immutable after loading.
/// </summary>
public sealed class AppConfig
{
    public string ListenUrl { get; }
    public IReadOnlyList<string> DiscordWebhooks { get; }
    public IReadOnlyDictionary<string, int> NameColors { get; }
    public IReadOnlyDictionary<string, IReadOnlyList<string>> SenderWebhooks { get; }
    public bool StartWithWindows { get; }

    /// <summary>
    /// True when required relay settings are present.
    /// </summary>
    public bool IsConfigured => !string.IsNullOrWhiteSpace(ListenUrl) && DiscordWebhooks.Count > 0;

    private AppConfig(
        string listenUrl,
        IReadOnlyList<string> discordWebhooks,
        IReadOnlyDictionary<string, int> nameColors,
        IReadOnlyDictionary<string, IReadOnlyList<string>> senderWebhooks,
        bool startWithWindows
    )
    {
        ListenUrl = EnsureTrailingSlash(listenUrl);
        DiscordWebhooks = discordWebhooks;
        NameColors = nameColors;
        SenderWebhooks = senderWebhooks;
        StartWithWindows = startWithWindows;
    }

    /// <summary>
    /// Loads and normalizes app config from INI file.
    /// </summary>
    public static AppConfig Load(string path)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("The runtime config file does not exist.", path);
        }

        IniConfig ini = IniConfig.Load(path);

        // Backward-compatible key lookup for listener URL.
        string listenUrl = FirstNonEmpty(
            ini.Get("Webhooks", "ListenUrl"),
            ini.Get("Webhooks", "ConanWebhookURL")
        );

        // Supports both single and plural webhook keys, and comma/semicolon separators.
        List<string> discordWebhooks = ParseWebhookUrls(
            ini.Get("Webhooks", "DiscordWebhookURLs"),
            ini.Get("Webhooks", "DiscordWebhookURL")
        );

        Dictionary<string, int> nameColors = ParseNameColors(ini);
        Dictionary<string, IReadOnlyList<string>> senderWebhooks = ParseSenderWebhooks(ini);

        bool startWithWindows = string.Equals(
            ini.Get("General", "StartWithWindows"),
            "true",
            StringComparison.OrdinalIgnoreCase
        );

        Logger.Log(
            $"Config loaded. ListenUrl='{listenUrl}', webhooks={discordWebhooks.Count}, colorOverrides={nameColors.Count}, senderOverrides={senderWebhooks.Count}, startWithWindows={startWithWindows}"
        );

        return new AppConfig(
            listenUrl,
            discordWebhooks,
            nameColors,
            senderWebhooks,
            startWithWindows
        );
    }

    private static Dictionary<string, int> ParseNameColors(IniConfig ini)
    {
        var result = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (KeyValuePair<string, string> pair in ini.GetSection("NameColors"))
        {
            if (ColorHelper.TryParseColor(pair.Value, out int parsedColor))
            {
                result[pair.Key] = parsedColor;
                continue;
            }

            Logger.Log($"Ignoring invalid name color for '{pair.Key}': {pair.Value}");
        }

        return result;
    }

    private static Dictionary<string, IReadOnlyList<string>> ParseSenderWebhooks(IniConfig ini)
    {
        var result = new Dictionary<string, IReadOnlyList<string>>(
            StringComparer.OrdinalIgnoreCase
        );

        foreach (KeyValuePair<string, string> pair in ini.GetSection("SenderWebhooks"))
        {
            List<string> urls = ParseWebhookUrls(pair.Value);
            if (urls.Count > 0)
            {
                result[pair.Key] = urls;
            }
        }

        return result;
    }

    /// <summary>
    /// Parses one or more webhook value strings into unique URLs.
    /// - Splits by comma/semicolon
    /// - Trims entries
    /// - Skips empty values and known placeholders
    /// - Deduplicates case-insensitively
    /// </summary>
    private static List<string> ParseWebhookUrls(params string[] values)
    {
        var urls = new List<string>();

        foreach (string raw in values)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                continue;
            }

            string[] parts = raw.Split(
                [',', ';'],
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries
            );

            foreach (string candidate in parts)
            {
                if (string.IsNullOrWhiteSpace(candidate))
                {
                    continue;
                }

                if (IsPlaceholderWebhook(candidate))
                {
                    Logger.Log("Ignoring placeholder webhook URL from configuration.");
                    continue;
                }

                urls.Add(candidate);
            }
        }

        return urls.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static string FirstNonEmpty(params string[] values)
    {
        return values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value)) ?? string.Empty;
    }

    private static string EnsureTrailingSlash(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return string.Empty;
        }

        return url.EndsWith("/", StringComparison.Ordinal) ? url : url + "/";
    }

    private static bool IsPlaceholderWebhook(string url)
    {
        return url.Contains("TEST_WEBHOOK_ID", StringComparison.OrdinalIgnoreCase)
            || url.Contains("TEST_WEBHOOK_TOKEN", StringComparison.OrdinalIgnoreCase);
    }
}
