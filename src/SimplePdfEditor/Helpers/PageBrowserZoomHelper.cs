namespace Com.Mark.SimplePdfEditor.Helpers;

public static class PageBrowserZoomHelper
{
    public const double MinZoom = 0.5;
    public const double MaxZoom = 2.5;
    public const double DefaultZoom = 1.0;
    public const double ZoomStep = 0.15;

    private const double BasePaperWidth = 156.0;
    private const double BasePaperHeight = 196.0;
    private const double HorizontalChrome = 48.0;
    private const double VerticalChrome = 72.0;

    public const uint MinThumbnailRasterWidth = 220;
    public const uint MaxThumbnailRasterWidth = 1024;
    private const uint RasterWidthBucket = 64;

    public static double ClampZoom(double zoom)
    {
        if (double.IsNaN(zoom) || double.IsInfinity(zoom))
        {
            return DefaultZoom;
        }

        return Math.Clamp(Math.Round(zoom, 2), MinZoom, MaxZoom);
    }

    public static double ZoomIn(double currentZoom) => ClampZoom(currentZoom + ZoomStep);

    public static double ZoomOut(double currentZoom) => ClampZoom(currentZoom - ZoomStep);

    public static (double ItemWidth, double ItemHeight) CalculateItemSize(double zoom)
    {
        var clamped = ClampZoom(zoom);
        var itemWidth = Math.Round((BasePaperWidth * clamped) + HorizontalChrome);
        var itemHeight = Math.Round((BasePaperHeight * clamped) + VerticalChrome);
        return (itemWidth, itemHeight);
    }

    public static uint CalculateThumbnailRasterWidth(double zoom, double rasterizationScale)
    {
        var clamped = ClampZoom(zoom);
        var safeScale = double.IsNaN(rasterizationScale) || double.IsInfinity(rasterizationScale)
            ? 1.0
            : Math.Clamp(rasterizationScale, 1.0, 4.0);
        var raw = BasePaperWidth * clamped * safeScale;
        if (raw <= MinThumbnailRasterWidth)
        {
            return MinThumbnailRasterWidth;
        }

        var quantized = Math.Ceiling(raw / RasterWidthBucket) * RasterWidthBucket;
        return (uint)Math.Clamp(quantized, MinThumbnailRasterWidth, MaxThumbnailRasterWidth);
    }
}
