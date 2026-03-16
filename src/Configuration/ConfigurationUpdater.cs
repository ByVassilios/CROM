using System.Text;
using Crom.Common;

namespace Crom.Configuration;

/// <summary>
/// Updates targeted INI values without rewriting the full config model.
/// </summary>
public static class ConfigurationUpdater
{
    private const string GeneralSectionName = "General";
    private const string StartWithWindowsKey = "StartWithWindows";

    /// <summary>
    /// Sets [General] StartWithWindows=true/false in the INI file.
    /// Behavior:
    /// 1) If [General] exists and key exists -> update key value.
    /// 2) If [General] exists and key is missing -> insert key inside section.
    /// 3) If [General] is missing -> prepend a new [General] section.
    /// </summary>
    public static bool UpdateStartupSetting(string configPath, bool startWithWindows)
    {
        try
        {
            if (!File.Exists(configPath))
            {
                Logger.Log($"Configuration file not found: {configPath}");
                return false;
            }

            List<string> lines = File.ReadAllLines(configPath, Encoding.UTF8).ToList();
            string newSettingLine = BuildSettingLine(startWithWindows);

            bool updated = UpsertGeneralStartupSetting(lines, newSettingLine);

            if (!updated)
            {
                return false;
            }

            File.WriteAllLines(configPath, lines, Encoding.UTF8);
            Logger.Log($"Updated {StartWithWindowsKey}={startWithWindows} in {configPath}");
            return true;
        }
        catch (Exception ex)
        {
            Logger.Log($"Failed to update startup setting in configuration: {ex.Message}");
            return false;
        }
    }

    private static bool UpsertGeneralStartupSetting(List<string> lines, string settingLine)
    {
        int generalSectionIndex = FindSectionIndex(lines, GeneralSectionName);

        if (generalSectionIndex < 0)
        {
            PrependGeneralSection(lines, settingLine);
            return true;
        }

        if (TryUpdateExistingStartupSetting(lines, generalSectionIndex, settingLine))
        {
            return true;
        }

        InsertStartupSettingIntoGeneralSection(lines, generalSectionIndex, settingLine);
        return true;
    }

    private static int FindSectionIndex(IReadOnlyList<string> lines, string sectionName)
    {
        string expectedHeader = $"[{sectionName}]";

        for (int i = 0; i < lines.Count; i++)
        {
            string trimmed = lines[i].Trim();
            if (string.Equals(trimmed, expectedHeader, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    private static bool TryUpdateExistingStartupSetting(
        List<string> lines,
        int generalSectionIndex,
        string newSettingLine
    )
    {
        int sectionEndIndex = FindSectionEndIndex(lines, generalSectionIndex);

        for (int i = generalSectionIndex + 1; i < sectionEndIndex; i++)
        {
            if (IsSettingLine(lines[i], StartWithWindowsKey))
            {
                lines[i] = newSettingLine;
                return true;
            }
        }

        return false;
    }

    private static void InsertStartupSettingIntoGeneralSection(
        List<string> lines,
        int generalSectionIndex,
        string settingLine
    )
    {
        int sectionEndIndex = FindSectionEndIndex(lines, generalSectionIndex);

        // Insert as the last line inside [General], before the next section header.
        lines.Insert(sectionEndIndex, settingLine);
    }

    private static int FindSectionEndIndex(IReadOnlyList<string> lines, int sectionHeaderIndex)
    {
        for (int i = sectionHeaderIndex + 1; i < lines.Count; i++)
        {
            if (IsSectionHeader(lines[i]))
            {
                return i;
            }
        }

        return lines.Count;
    }

    private static bool IsSectionHeader(string line)
    {
        string trimmed = line.Trim();
        return trimmed.StartsWith("[", StringComparison.Ordinal)
            && trimmed.EndsWith("]", StringComparison.Ordinal);
    }

    private static bool IsSettingLine(string line, string key)
    {
        string trimmed = line.Trim();
        return trimmed.StartsWith($"{key}=", StringComparison.OrdinalIgnoreCase);
    }

    private static void PrependGeneralSection(List<string> lines, string settingLine)
    {
        // Add at file start to keep update deterministic and easy to locate.
        lines.Insert(0, string.Empty);
        lines.Insert(0, settingLine);
        lines.Insert(0, $"[{GeneralSectionName}]");
    }

    private static string BuildSettingLine(bool startWithWindows)
    {
        return $"{StartWithWindowsKey}={startWithWindows.ToString().ToLowerInvariant()}";
    }
}
