namespace Com.Mark.SimplePdfEditor.Helpers;

public static class AnnotationLayoutHelper
{
    public const double MinFontSize = 8.0;
    public const double MaxFontSize = 72.0;
    public const double DefaultImageWidthFraction = 0.30;
    public const double DefaultImageMaxHeightFraction = 0.55;
    public const double TextLineHeightFactor = 1.2;
    public const double TextContentInset = 2.0;

    public static double ScaleFontSizeForBounds(
        double baseFontSize,
        double baseWidth,
        double baseHeight,
        double newWidth,
        double newHeight)
    {
        var clampedBase = Math.Clamp(baseFontSize, MinFontSize, MaxFontSize);
        if (baseWidth <= 0 || baseHeight <= 0 || newWidth <= 0 || newHeight <= 0)
        {
            return clampedBase;
        }

        var scale = Math.Min(newWidth / baseWidth, newHeight / baseHeight);
        return Math.Clamp(baseFontSize * scale, MinFontSize, MaxFontSize);
    }

    public static double CalculateFontSizeToFitBounds(
        string? text,
        double boxWidth,
        double boxHeight,
        double minFontSize,
        double maxFontSize,
        bool isBold = false)
    {
        if (maxFontSize < minFontSize)
        {
            maxFontSize = minFontSize;
        }

        var availableWidth = boxWidth - TextContentInset;
        var availableHeight = boxHeight - TextContentInset;
        if (availableWidth <= 0 || availableHeight <= 0)
        {
            return minFontSize;
        }

        var maxByHeight = availableHeight / TextLineHeightFactor;
        if (string.IsNullOrWhiteSpace(text))
        {
            return Math.Clamp(maxByHeight, minFontSize, maxFontSize);
        }

        var upper = Math.Min(maxFontSize, maxByHeight);
        if (upper < minFontSize)
        {
            return minFontSize;
        }

        bool Fits(double fontSize)
        {
            var (lineCount, maxLineWidth) = MeasureWrappedText(text, availableWidth, fontSize, isBold);
            return maxLineWidth <= availableWidth + 0.01
                && lineCount * fontSize * TextLineHeightFactor <= availableHeight + 0.01;
        }

        if (!Fits(minFontSize))
        {
            return minFontSize;
        }

        var low = minFontSize;
        var high = upper;
        for (var i = 0; i < 36; i++)
        {
            var mid = (low + high) / 2.0;
            if (Fits(mid))
            {
                low = mid;
            }
            else
            {
                high = mid;
            }
        }

        return low;
    }

    public static double CalculateRequiredHeight(
        string? text,
        double boxWidth,
        double fontSize,
        bool isBold = false)
    {
        var availableWidth = Math.Max(1.0, boxWidth - TextContentInset);
        var (lineCount, _) = MeasureWrappedText(text, availableWidth, Math.Max(1.0, fontSize), isBold);
        return lineCount * Math.Max(1.0, fontSize) * TextLineHeightFactor + TextContentInset;
    }

    public static (double X, double Y, double Width, double Height) CalculateCenteredImageBounds(
        double imagePixelWidth,
        double imagePixelHeight,
        double pageWidthPoints,
        double pageHeightPoints,
        double widthFraction = DefaultImageWidthFraction,
        double maxHeightFraction = DefaultImageMaxHeightFraction)
    {
        var targetWidth = Math.Clamp(widthFraction, 0.05, 0.80);
        var maxHeight = Math.Clamp(maxHeightFraction, 0.05, 0.90);

        if (imagePixelWidth <= 0
            || imagePixelHeight <= 0
            || pageWidthPoints <= 0
            || pageHeightPoints <= 0)
        {
            return CenterBounds(0.26, 0.16);
        }

        var aspectRatio = imagePixelHeight / imagePixelWidth;
        var height = targetWidth * (pageWidthPoints / pageHeightPoints) * aspectRatio;
        var width = targetWidth;

        if (height > maxHeight)
        {
            height = maxHeight;
            width = height * (pageHeightPoints / pageWidthPoints) / aspectRatio;
        }

        return CenterBounds(width, height);
    }

    private static (int LineCount, double MaxLineWidth) MeasureWrappedText(
        string? text,
        double maxWidth,
        double fontSize,
        bool isBold)
    {
        if (string.IsNullOrEmpty(text))
        {
            return (1, 0);
        }

        var boldScale = isBold ? 1.05 : 1.0;
        var lineCount = 1;
        var lineWidth = 0.0;
        var maxLineWidth = 0.0;

        foreach (var ch in text)
        {
            if (ch == '\r')
            {
                continue;
            }

            if (ch == '\n')
            {
                maxLineWidth = Math.Max(maxLineWidth, lineWidth);
                lineCount++;
                lineWidth = 0;
                continue;
            }

            var charWidth = GetCharWidthEm(ch) * fontSize * boldScale;
            if (lineWidth > 0 && lineWidth + charWidth > maxWidth)
            {
                maxLineWidth = Math.Max(maxLineWidth, lineWidth);
                lineCount++;
                lineWidth = charWidth;
            }
            else
            {
                lineWidth += charWidth;
            }
        }

        maxLineWidth = Math.Max(maxLineWidth, lineWidth);
        return (lineCount, maxLineWidth);
    }

    private static double GetCharWidthEm(char c)
    {
        if (c <= 0x007F)
        {
            if (char.IsWhiteSpace(c))
            {
                return c == '\t' ? 2.0 : 0.35;
            }

            if (char.IsUpper(c))
            {
                return 0.65;
            }

            if (char.IsDigit(c))
            {
                return 0.58;
            }

            if (char.IsPunctuation(c) || char.IsSymbol(c))
            {
                return 0.50;
            }

            return 0.56;
        }

        if ((c >= '\u2E80' && c <= '\uA4CF')
            || (c >= '\uAC00' && c <= '\uD7A3')
            || (c >= '\uF900' && c <= '\uFAFF')
            || (c >= '\uFE30' && c <= '\uFE4F')
            || (c >= '\uFF00' && c <= '\uFF60')
            || (c >= '\uFFE0' && c <= '\uFFE6'))
        {
            return 1.0;
        }

        return 0.65;
    }

    private static (double X, double Y, double Width, double Height) CenterBounds(double width, double height)
    {
        return ((1.0 - width) / 2.0, (1.0 - height) / 2.0, width, height);
    }
}
