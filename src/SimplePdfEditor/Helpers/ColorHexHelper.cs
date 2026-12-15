using System.Globalization;
using Windows.UI;

namespace Com.Mark.SimplePdfEditor.Helpers;

public static class ColorHexHelper
{
    public static (byte A, byte R, byte G, byte B) ParseArgb(string? hex, byte fallbackR = 26, byte fallbackG = 29, byte fallbackB = 36)
    {
        if (string.IsNullOrWhiteSpace(hex))
        {
            return (255, fallbackR, fallbackG, fallbackB);
        }

        var span = hex.AsSpan().Trim();
        if (span.StartsWith("#"))
        {
            span = span[1..];
        }

        if (span.Length == 8
            && byte.TryParse(span[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var a)
            && byte.TryParse(span[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var r)
            && byte.TryParse(span[4..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var g)
            && byte.TryParse(span[6..8], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var b))
        {
            return (a, r, g, b);
        }

        if (span.Length == 6
            && byte.TryParse(span[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var r6)
            && byte.TryParse(span[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var g6)
            && byte.TryParse(span[4..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var b6))
        {
            return (255, r6, g6, b6);
        }

        return (255, fallbackR, fallbackG, fallbackB);
    }

    public static Color ToUiColor(string? hex, double opacity = 1.0)
    {
        var (a, r, g, b) = ParseArgb(hex);
        var scaledAlpha = (byte)Math.Clamp(Math.Round(a * opacity), 0, 255);
        return Color.FromArgb(scaledAlpha, r, g, b);
    }
}
