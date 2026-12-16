namespace Com.Mark.SimplePdfEditor.Helpers;

public static class RenderScaleHelper
{
    public const uint MinRasterWidth = 256;
    public const uint MaxRasterWidth = 3200;
    public const uint RasterWidthBucket = 64;

    public static uint CalculateTargetRasterWidth(double displayWidth, double rasterizationScale)
    {
        if (displayWidth <= 0 || double.IsNaN(displayWidth) || double.IsInfinity(displayWidth))
        {
            return MinRasterWidth;
        }

        var safeScale = double.IsNaN(rasterizationScale) || double.IsInfinity(rasterizationScale)
            ? 1.0
            : Math.Clamp(rasterizationScale, 1.0, 4.0);
        var raw = Math.Clamp(displayWidth * safeScale, MinRasterWidth, MaxRasterWidth);
        var quantized = Math.Ceiling(raw / RasterWidthBucket) * RasterWidthBucket;
        return (uint)Math.Clamp(quantized, MinRasterWidth, MaxRasterWidth);
    }

    public static IReadOnlyList<int> BuildOutwardPageOrder(int pageCount, int centerIndex)
    {
        if (pageCount <= 0)
        {
            return [];
        }

        var start = Math.Clamp(centerIndex, 0, pageCount - 1);
        var order = new List<int>(pageCount) { start };

        for (var offset = 1; order.Count < pageCount; offset++)
        {
            var forward = start + offset;
            if (forward < pageCount)
            {
                order.Add(forward);
            }

            var backward = start - offset;
            if (backward >= 0)
            {
                order.Add(backward);
            }
        }

        return order;
    }
}
