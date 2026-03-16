using Crom.Common;

namespace Crom.Configuration;

/// <summary>
/// Minimal INI reader used by the app configuration layer.
/// Supported format:
/// - Sections: [SectionName]
/// - Key/value: Key=Value
/// - Comments: lines starting with ';' or '#'
/// </summary>
public sealed class IniConfig
{
    private readonly Dictionary<string, Dictionary<string, string>> _data = new(
        StringComparer.OrdinalIgnoreCase
    );

    /// <summary>
    /// Loads and parses an INI file from disk.
    /// Parser behavior is intentionally tolerant:
    /// - unknown/malformed lines are skipped
    /// - values outside any section are ignored
    /// - duplicate keys overwrite earlier values
    /// </summary>
    public static IniConfig Load(string path)
    {
        Logger.Log($"Loading INI file from {path}.");

        var config = new IniConfig();
        string? currentSection = null;

        foreach (string rawLine in File.ReadLines(path))
        {
            string line = rawLine.Trim();

            if (ShouldSkipLine(line))
            {
                continue;
            }

            if (TryParseSectionHeader(line, out string sectionName))
            {
                currentSection = sectionName;
                config.EnsureSectionExists(currentSection);
                continue;
            }

            if (string.IsNullOrWhiteSpace(currentSection))
            {
                // Ignore key/value lines until a valid section header appears.
                continue;
            }

            if (!TryParseKeyValue(line, out string key, out string value))
            {
                continue;
            }

            // Last assignment wins if the same key appears multiple times.
            config._data[currentSection][key] = value;
        }

        Logger.Log("INI file parsed successfully.");
        return config;
    }

    /// <summary>
    /// Returns value for a key, or empty string when missing.
    /// </summary>
    public string Get(string section, string key)
    {
        if (
            _data.TryGetValue(section, out Dictionary<string, string>? sectionValues)
            && sectionValues.TryGetValue(key, out string? value)
        )
        {
            return value;
        }

        return string.Empty;
    }

    /// <summary>
    /// Returns a copy of section key/values (case-insensitive), or an empty dictionary.
    /// </summary>
    public IReadOnlyDictionary<string, string> GetSection(string section)
    {
        if (_data.TryGetValue(section, out Dictionary<string, string>? sectionValues))
        {
            return new Dictionary<string, string>(sectionValues, StringComparer.OrdinalIgnoreCase);
        }

        return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    private static bool ShouldSkipLine(string line)
    {
        return string.IsNullOrWhiteSpace(line)
            || line.StartsWith(";", StringComparison.Ordinal)
            || line.StartsWith("#", StringComparison.Ordinal);
    }

    private static bool TryParseSectionHeader(string line, out string sectionName)
    {
        sectionName = string.Empty;

        if (
            !line.StartsWith("[", StringComparison.Ordinal)
            || !line.EndsWith("]", StringComparison.Ordinal)
        )
        {
            return false;
        }

        sectionName = line[1..^1].Trim();
        return !string.IsNullOrWhiteSpace(sectionName);
    }

    private static bool TryParseKeyValue(string line, out string key, out string value)
    {
        key = string.Empty;
        value = string.Empty;

        string[] parts = line.Split('=', 2);
        if (parts.Length != 2)
        {
            return false;
        }

        key = parts[0].Trim();
        value = parts[1].Trim();

        return key.Length > 0;
    }

    private void EnsureSectionExists(string sectionName)
    {
        if (!_data.ContainsKey(sectionName))
        {
            _data[sectionName] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
    }
}
