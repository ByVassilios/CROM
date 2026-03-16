using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Crom.Common;

public static class ColorHelper
{
    private const int DefaultColor = 0x5865F2; // Discord blurple fallback
    private const int MinChannelValue = 64; // Keep colors away from very dark tones
    private const int ChannelSpread = 192; // 64..255 inclusive
    private const int MaxRgbColor = 0xFFFFFF;

    /// <summary>
    /// Returns a deterministic RGB color for a sender name.
    /// - Uses a configured override when available.
    /// - Falls back to a default color for empty/whitespace sender values.
    /// - Otherwise hashes the sender and maps bytes to a bright RGB color.
    /// </summary>
    public static int ColorFromSender(
        string sender,
        IReadOnlyDictionary<string, int>? overrides = null
    )
    {
        string normalizedSender = sender?.Trim() ?? string.Empty;

        if (normalizedSender.Length == 0)
        {
            return DefaultColor;
        }

        if (TryGetOverrideColor(normalizedSender, overrides, out int configuredColor))
        {
            return configuredColor;
        }

        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(normalizedSender));

        // Use first 3 hash bytes as RGB source, shifted into a bright range.
        int red = ToBrightChannel(hash[0]);
        int green = ToBrightChannel(hash[1]);
        int blue = ToBrightChannel(hash[2]);

        return (red << 16) | (green << 8) | blue;
    }

    /// <summary>
    /// Parses color values in any of these formats:
    /// - "#RRGGBB"
    /// - "0xRRGGBB"
    /// - "RRGGBB" (hex)
    /// - decimal integer in [0, 16777215]
    /// </summary>
    public static bool TryParseColor(string rawValue, out int color)
    {
        color = 0;

        if (string.IsNullOrWhiteSpace(rawValue))
        {
            return false;
        }

        string value = StripColorPrefix(rawValue.Trim());

        if (
            value.Length == 6
            && int.TryParse(
                value,
                NumberStyles.HexNumber,
                CultureInfo.InvariantCulture,
                out int hexColor
            )
        )
        {
            color = hexColor;
            return true;
        }

        if (
            int.TryParse(
                value,
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out int decimalColor
            ) && IsValidRgbRange(decimalColor)
        )
        {
            color = decimalColor;
            return true;
        }

        return false;
    }

    private static bool TryGetOverrideColor(
        string sender,
        IReadOnlyDictionary<string, int>? overrides,
        out int configuredColor
    )
    {
        configuredColor = 0;
        return overrides is not null && overrides.TryGetValue(sender, out configuredColor);
    }

    private static int ToBrightChannel(byte source)
    {
        return MinChannelValue + (source % ChannelSpread);
    }

    private static string StripColorPrefix(string value)
    {
        if (value.StartsWith("#", StringComparison.Ordinal))
        {
            return value[1..];
        }

        if (value.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            return value[2..];
        }

        return value;
    }

    private static bool IsValidRgbRange(int color)
    {
        return color is >= 0 and <= MaxRgbColor;
    }
}
