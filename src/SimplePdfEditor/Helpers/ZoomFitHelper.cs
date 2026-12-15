namespace Com.Mark.SimplePdfEditor.Helpers;

public static class ZoomFitHelper
{
    public const double FitWidthHorizontalPadding = 24.0;

    public static double CalculateFitWidthZoom(
        double viewportWidth,
        double pageDisplayWidth,
        double minZoom,
        double maxZoom,
        double horizontalPadding = FitWidthHorizontalPadding)
    {
        if (viewportWidth <= 0 || pageDisplayWidth <= 0 || maxZoom <= 0)
        {
            return 1.0;
        }

        var availableWidth = Math.Max(1.0, viewportWidth - Math.Max(0.0, horizontalPadding));
        var fitZoom = availableWidth / pageDisplayWidth;
        return Math.Round(Math.Clamp(fitZoom, minZoom, maxZoom), 4);
    }
}
