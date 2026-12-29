namespace Com.Mark.SimplePdfEditor.Helpers;

public static class RenderScaleHelper
{
    public const uint MinRasterWidth = 256;
    public const uint MaxRasterWidth = 3200;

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
        // 點陣寬度須與螢幕實際像素 1:1，任何再次縮放都會讓文字模糊
        return (uint)Math.Round(raw, MidpointRounding.AwayFromZero);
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
