namespace Com.Mark.SimplePdfEditor.Helpers;

public static class MosaicRegionHelper
{
    public static NormalizedRect ToSourceRect(double x, double y, double width, double height, int rotationDegrees)
    {
        var rotation = NormalizeDegrees(rotationDegrees);
        var rect = rotation switch
        {
            90 => new NormalizedRect(y, 1.0 - x - width, height, width),
            180 => new NormalizedRect(1.0 - x - width, 1.0 - y - height, width, height),
            270 => new NormalizedRect(1.0 - y - height, x, height, width),
            _ => new NormalizedRect(x, y, width, height)
        };

        return ClampRect(rect);
    }

    public static NormalizedRect ToVisualRect(double x, double y, double width, double height, int rotationDegrees)
    {
        var rotation = NormalizeDegrees(rotationDegrees);
        var rect = rotation switch
        {
            90 => new NormalizedRect(1.0 - y - height, x, height, width),
            180 => new NormalizedRect(1.0 - x - width, 1.0 - y - height, width, height),
            270 => new NormalizedRect(y, 1.0 - x - width, height, width),
            _ => new NormalizedRect(x, y, width, height)
        };

        return ClampRect(rect);
    }

    public static int NormalizeDegrees(int rotationDegrees)
    {
        return ((rotationDegrees % 360) + 360) % 360;
    }

    private static NormalizedRect ClampRect(NormalizedRect rect)
    {
        var x = Math.Clamp(rect.X, 0.0, 1.0);
        var y = Math.Clamp(rect.Y, 0.0, 1.0);
        var width = Math.Clamp(rect.Width, 0.0, 1.0 - x);
        var height = Math.Clamp(rect.Height, 0.0, 1.0 - y);
        return new NormalizedRect(x, y, width, height);
    }
}
