namespace Com.Mark.SimplePdfEditor.Helpers;

public readonly record struct ZoomAnchor(
    int PageIndex,
    double NormalizedX,
    double NormalizedY,
    double ViewportX,
    double ViewportY);

public static class ViewportZoomAnchorCalculator
{
    public static int FindFocusPageIndex(
        IReadOnlyList<double> pageHeights,
        double pageSpacing,
        double verticalOffset,
        double viewportHeight)
    {
        if (pageHeights.Count == 0)
        {
            return -1;
        }

        var effectiveViewportHeight = viewportHeight > 0 ? viewportHeight : 600.0;
        var focusY = verticalOffset + (effectiveViewportHeight * 0.35);

        double currentY = 0;
        var bestIndex = 0;

        for (var i = 0; i < pageHeights.Count; i++)
        {
            var pageBottom = currentY + pageHeights[i];
            if (focusY <= pageBottom + (pageSpacing * 0.5))
            {
                bestIndex = i;
                break;
            }

            currentY = pageBottom + pageSpacing;
            bestIndex = i;
        }

        return bestIndex;
    }

    public static double CalculatePageTop(IReadOnlyList<double> pageHeights, double pageSpacing, int pageIndex)
    {
        double top = 0;
        var limit = Math.Clamp(pageIndex, 0, pageHeights.Count);
        for (var i = 0; i < limit; i++)
        {
            top += pageHeights[i] + pageSpacing;
        }

        return top;
    }

    public static ZoomAnchor? CaptureAnchor(
        IReadOnlyList<(double Width, double Height)> pageSizes,
        double pageSpacing,
        int fallbackPageIndex,
        double horizontalOffset,
        double verticalOffset,
        double viewportWidth,
        double viewportX,
        double viewportY)
    {
        if (pageSizes.Count == 0)
        {
            return null;
        }

        var contentY = verticalOffset + viewportY;
        double currentY = 0;
        var pageIndex = -1;
        var normalizedY = 0.5;

        for (var i = 0; i < pageSizes.Count; i++)
        {
            var pageTop = currentY;
            var pageBottom = pageTop + pageSizes[i].Height;
            if (contentY >= pageTop && contentY <= pageBottom)
            {
                pageIndex = i;
                normalizedY = pageSizes[i].Height > 0
                    ? Math.Clamp((contentY - pageTop) / pageSizes[i].Height, 0.0, 1.0)
                    : 0.5;
                break;
            }

            currentY = pageBottom + pageSpacing;
        }

        if (pageIndex < 0)
        {
            pageIndex = Math.Clamp(fallbackPageIndex, 0, pageSizes.Count - 1);
            double pageTop = 0;
            for (var i = 0; i < pageIndex; i++)
            {
                pageTop += pageSizes[i].Height + pageSpacing;
            }

            var height = pageSizes[pageIndex].Height;
            normalizedY = height > 0
                ? Math.Clamp((contentY - pageTop) / height, 0.0, 1.0)
                : 0.5;
        }

        var anchorWidth = pageSizes[pageIndex].Width;
        var maxPageWidth = pageSizes.Max(p => p.Width);
        var contentWidth = Math.Max(viewportWidth, maxPageWidth);
        var pageLeft = Math.Max(0.0, (contentWidth - anchorWidth) / 2.0);
        var contentX = horizontalOffset + viewportX;
        var normalizedX = anchorWidth > 0
            ? Math.Clamp((contentX - pageLeft) / anchorWidth, 0.0, 1.0)
            : 0.5;

        return new ZoomAnchor(pageIndex, normalizedX, normalizedY, viewportX, viewportY);
    }

    public static (double TargetHorizontalOffset, double TargetVerticalOffset) CalculateTargetOffsets(
        ZoomAnchor anchor,
        IReadOnlyList<(double Width, double Height)> pageSizes,
        double pageSpacing,
        double viewportWidth,
        double viewportHeight)
    {
        if (pageSizes.Count == 0 || anchor.PageIndex < 0 || anchor.PageIndex >= pageSizes.Count)
        {
            return (0.0, 0.0);
        }

        double pageTop = 0;
        double totalContentHeight = 0;
        double maxPageWidth = 0;
        for (var i = 0; i < pageSizes.Count; i++)
        {
            if (i < anchor.PageIndex)
            {
                pageTop += pageSizes[i].Height + pageSpacing;
            }

            totalContentHeight += pageSizes[i].Height;
            if (pageSizes[i].Width > maxPageWidth)
            {
                maxPageWidth = pageSizes[i].Width;
            }
        }

        totalContentHeight += pageSpacing * Math.Max(0, pageSizes.Count - 1);
        var anchorSize = pageSizes[anchor.PageIndex];
        var contentWidth = Math.Max(viewportWidth, maxPageWidth);
        var pageLeft = Math.Max(0.0, (contentWidth - anchorSize.Width) / 2.0);
        var targetContentX = pageLeft + (anchor.NormalizedX * anchorSize.Width);
        var targetContentY = pageTop + (anchor.NormalizedY * anchorSize.Height);
        var targetH = Math.Clamp(targetContentX - anchor.ViewportX, 0.0, Math.Max(0.0, contentWidth - viewportWidth));
        var targetV = Math.Clamp(targetContentY - anchor.ViewportY, 0.0, Math.Max(0.0, totalContentHeight - viewportHeight));
        return (targetH, targetV);
    }

    public static ReadingPosition? CaptureReadingPosition(
        IReadOnlyList<(double Width, double Height)> pageSizes,
        double pageSpacing,
        double horizontalOffset,
        double verticalOffset,
        double viewportWidth)
    {
        if (pageSizes.Count == 0)
        {
            return null;
        }

        var contentY = Math.Max(0.0, verticalOffset);
        double currentY = 0;
        var pageIndex = -1;
        var normalizedY = 0.0;

        for (var i = 0; i < pageSizes.Count; i++)
        {
            var pageTop = currentY;
            var pageBottom = pageTop + pageSizes[i].Height;
            if (contentY <= pageBottom)
            {
                pageIndex = i;
                normalizedY = pageSizes[i].Height > 0
                    ? Math.Clamp((contentY - pageTop) / pageSizes[i].Height, 0.0, 1.0)
                    : 0.0;
                break;
            }

            currentY = pageBottom + pageSpacing;
        }

        if (pageIndex < 0)
        {
            pageIndex = pageSizes.Count - 1;
            normalizedY = 1.0;
        }

        var maxPageWidth = pageSizes.Max(p => p.Width);
        var contentWidth = Math.Max(viewportWidth, maxPageWidth);
        var pageLeft = Math.Max(0.0, (contentWidth - pageSizes[pageIndex].Width) / 2.0);
        var normalizedX = pageSizes[pageIndex].Width > 0
            ? Math.Clamp((horizontalOffset - pageLeft) / pageSizes[pageIndex].Width, 0.0, 1.0)
            : 0.0;

        return new ReadingPosition(pageIndex, normalizedX, normalizedY);
    }

    public static (double HorizontalOffset, double VerticalOffset) CalculateReadingPositionOffsets(
        ReadingPosition position,
        IReadOnlyList<(double Width, double Height)> pageSizes,
        double pageSpacing,
        double viewportWidth,
        double viewportHeight)
    {
        if (pageSizes.Count == 0 || position.PageIndex < 0 || position.PageIndex >= pageSizes.Count)
        {
            return (0.0, 0.0);
        }

        double pageTop = 0;
        double totalContentHeight = 0;
        double maxPageWidth = 0;
        for (var i = 0; i < pageSizes.Count; i++)
        {
            if (i < position.PageIndex)
            {
                pageTop += pageSizes[i].Height + pageSpacing;
            }

            totalContentHeight += pageSizes[i].Height;
            if (pageSizes[i].Width > maxPageWidth)
            {
                maxPageWidth = pageSizes[i].Width;
            }
        }

        totalContentHeight += pageSpacing * Math.Max(0, pageSizes.Count - 1);
        var anchorSize = pageSizes[position.PageIndex];
        var contentWidth = Math.Max(viewportWidth, maxPageWidth);
        var pageLeft = Math.Max(0.0, (contentWidth - anchorSize.Width) / 2.0);
        var targetContentX = pageLeft + (Math.Clamp(position.NormalizedX, 0.0, 1.0) * anchorSize.Width);
        var targetContentY = pageTop + (Math.Clamp(position.NormalizedY, 0.0, 1.0) * anchorSize.Height);
        var targetH = Math.Clamp(targetContentX, 0.0, Math.Max(0.0, contentWidth - viewportWidth));
        var targetV = Math.Clamp(targetContentY, 0.0, Math.Max(0.0, totalContentHeight - viewportHeight));
        return (targetH, targetV);
    }

    public static bool ShouldKeepMaterialized(
        double pageTop,
        double pageBottom,
        double currentViewTop,
        double? pendingViewTop,
        double viewportHeight,
        double bufferMultiplier = 2.5)
    {
        var effectiveViewportHeight = viewportHeight > 0 ? viewportHeight : 900.0;
        var margin = effectiveViewportHeight * Math.Max(0.0, bufferMultiplier);

        if (IsInKeepRange(pageTop, pageBottom, currentViewTop, effectiveViewportHeight, margin))
        {
            return true;
        }

        if (pendingViewTop.HasValue
            && IsInKeepRange(pageTop, pageBottom, pendingViewTop.Value, effectiveViewportHeight, margin))
        {
            return true;
        }

        return false;
    }

    private static bool IsInKeepRange(
        double pageTop,
        double pageBottom,
        double viewTop,
        double viewportHeight,
        double margin)
    {
        var keepTop = viewTop - margin;
        var keepBottom = viewTop + viewportHeight + margin;
        return pageBottom >= keepTop && pageTop <= keepBottom;
    }
}
