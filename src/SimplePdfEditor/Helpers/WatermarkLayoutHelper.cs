using Com.Mark.SimplePdfEditor.Models;

namespace Com.Mark.SimplePdfEditor.Helpers;

public static class WatermarkLayoutHelper
{
    public const double DefaultFontSize = 44.0;
    public const double MinFontSize = 16.0;
    public const double MaxFontSize = 96.0;

    public const double DefaultOpacity = 0.30;
    public const double MinOpacity = 0.05;
    public const double MaxOpacity = 1.0;

    public const double DefaultRotationDegrees = -35.0;
    public const double MinRotationDegrees = -180.0;
    public const double MaxRotationDegrees = 180.0;

    public static double ClampFontSize(double fontSize) =>
        Math.Clamp(double.IsFinite(fontSize) ? fontSize : DefaultFontSize, MinFontSize, MaxFontSize);

    public static double ClampOpacity(double opacity) =>
        Math.Clamp(double.IsFinite(opacity) ? opacity : DefaultOpacity, MinOpacity, MaxOpacity);

    public static double ClampRotation(double degrees) =>
        Math.Clamp(double.IsFinite(degrees) ? degrees : DefaultRotationDegrees, MinRotationDegrees, MaxRotationDegrees);

    public static NormalizedRect GetNormalizedBounds(WatermarkPosition position, bool isTiled)
    {
        if (isTiled)
        {
            return new NormalizedRect(0.0, 0.0, 1.0, 1.0);
        }

        return position switch
        {
            WatermarkPosition.TopCenter => new NormalizedRect(0.15, 0.08, 0.70, 0.16),
            WatermarkPosition.BottomCenter => new NormalizedRect(0.15, 0.76, 0.70, 0.16),
            WatermarkPosition.TopLeft => new NormalizedRect(0.04, 0.08, 0.44, 0.16),
            WatermarkPosition.TopRight => new NormalizedRect(0.52, 0.08, 0.44, 0.16),
            WatermarkPosition.BottomLeft => new NormalizedRect(0.04, 0.76, 0.44, 0.16),
            WatermarkPosition.BottomRight => new NormalizedRect(0.52, 0.76, 0.44, 0.16),
            _ => new NormalizedRect(0.15, 0.42, 0.70, 0.16)
        };
    }

    public static IReadOnlyList<NormalizedPoint> CalculateTileCenters(
        double pageWidth,
        double pageHeight,
        string text,
        double fontSize,
        bool isBold)
    {
        if (pageWidth <= 0 || pageHeight <= 0 || string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        var clampedFont = ClampFontSize(fontSize);
        var charFactor = isBold ? 0.76 : 0.68;
        var estimatedWidth = Math.Max(clampedFont * 2.5, text.Trim().Length * clampedFont * charFactor);
        var stepX = Math.Clamp(estimatedWidth + (clampedFont * 1.6), 130.0, Math.Max(140.0, pageWidth * 0.65));
        var stepY = Math.Clamp(clampedFont * 3.4, 96.0, Math.Max(110.0, pageHeight * 0.40));

        var centers = new List<NormalizedPoint>();
        var row = 0;
        for (var y = stepY * 0.5; y <= pageHeight + (stepY * 0.25); y += stepY)
        {
            var stagger = (row % 2 == 1) ? stepX * 0.5 : 0.0;
            for (var x = (stepX * 0.5) - stagger; x <= pageWidth + (stepX * 0.25); x += stepX)
            {
                if (x < -stepX * 0.25)
                {
                    continue;
                }

                centers.Add(new NormalizedPoint(x / pageWidth, y / pageHeight));
            }

            row++;
        }

        return centers;
    }
}
