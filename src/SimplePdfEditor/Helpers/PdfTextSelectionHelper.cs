using System.Text;
using Com.Mark.SimplePdfEditor.Models;

namespace Com.Mark.SimplePdfEditor.Helpers;

public static class PdfTextSelectionHelper
{
    private const double MinSegmentGap = 0.025;
    private const double MinColumnGap = 0.012;

    private enum WordCharKind
    {
        Whitespace,
        AsciiWord,
        Cjk,
        Other
    }

    private readonly record struct ProjectedChar(
        char Value,
        double X,
        double Y,
        double Width,
        double Height)
    {
        public double CenterY => Y + (Height * 0.5);

        public double Right => X + Width;

        public double Bottom => Y + Height;
    }

    private sealed class LineCluster
    {
        public List<ProjectedChar> Chars { get; } = [];
        public double SumCenterY { get; set; }
        public double SumHeight { get; set; }
        public double SumTop { get; set; }
        public double SumBottom { get; set; }

        public double AverageCenterY => SumCenterY / Chars.Count;
        public double AverageHeight => SumHeight / Chars.Count;
        public double AverageTop => SumTop / Chars.Count;
        public double AverageBottom => SumBottom / Chars.Count;
    }

    private sealed class LineSegment
    {
        public List<ProjectedChar> Chars { get; } = [];
        public double Left { get; set; }
        public double Right { get; set; }
        public double Top { get; set; }
        public double Bottom { get; set; }
        public double MedianHeight { get; set; }
        public double MedianWidth { get; set; }
    }

    public static PdfVisualTextLayout BuildVisualLayout(PdfTextPage textPage, int rotationDegrees)
    {
        ArgumentNullException.ThrowIfNull(textPage);
        var sourceChars = textPage.Characters;
        if (sourceChars.Length == 0)
        {
            return PdfVisualTextLayout.Empty;
        }

        var projected = new List<ProjectedChar>(sourceChars.Length);
        for (var i = 0; i < sourceChars.Length; i++)
        {
            var ch = sourceChars[i];
            if (char.IsControl(ch.Value) || ch.Width <= 0 || ch.Height <= 0)
            {
                continue;
            }

            var visual = MosaicRegionHelper.ToVisualRect(
                ch.X,
                ch.Y,
                ch.Width,
                ch.Height,
                rotationDegrees);

            if (visual.Width <= 0.0001 || visual.Height <= 0.0001)
            {
                continue;
            }

            // 略過異常超大空白或全頁佔位字元，避免選取反白膨脹成整塊色塊
            if (char.IsWhiteSpace(ch.Value) && (visual.Width > 0.08 || visual.Height > 0.08))
            {
                continue;
            }

            if (visual.Width > 0.25 || visual.Height > 0.25)
            {
                continue;
            }

            projected.Add(new ProjectedChar(ch.Value, visual.X, visual.Y, visual.Width, visual.Height));
        }

        if (projected.Count == 0)
        {
            return PdfVisualTextLayout.Empty;
        }

        var inkChars = projected.Where(c => !char.IsWhiteSpace(c.Value)).ToList();
        var statsSource = inkChars.Count > 0 ? inkChars : projected;
        var globalMedianHeight = Median(statsSource.Select(c => c.Height));
        var globalMedianWidth = Median(statsSource.Select(c => c.Width));
        var maxAllowedHeight = Math.Max(globalMedianHeight * 10.0, 0.12);
        var maxAllowedWidth = Math.Max(globalMedianWidth * 10.0, 0.12);
        projected.RemoveAll(c => c.Height > maxAllowedHeight || c.Width > maxAllowedWidth);

        if (projected.Count == 0)
        {
            return PdfVisualTextLayout.Empty;
        }

        // 先依垂直中心排序，再聚類成視覺行
        projected.Sort((a, b) =>
        {
            var cmpY = a.CenterY.CompareTo(b.CenterY);
            return cmpY != 0 ? cmpY : a.X.CompareTo(b.X);
        });

        var clusters = new List<LineCluster>();
        foreach (var item in projected)
        {
            var cy = item.CenterY;
            var bottom = item.Bottom;
            LineCluster? matched = null;
            var bestCenterDelta = double.MaxValue;

            // 只檢查最近幾行即可（因已依 centerY 遞增排序），並挑選中心線最接近的一行
            for (var c = clusters.Count - 1; c >= Math.Max(0, clusters.Count - 8); c--)
            {
                var cluster = clusters[c];
                var avgHeight = cluster.AverageHeight;
                var refHeight = Math.Min(avgHeight, item.Height);
                var maxHeight = Math.Max(avgHeight, item.Height);
                var centerDelta = Math.Abs(cy - cluster.AverageCenterY);
                var overlap = Math.Min(bottom, cluster.AverageBottom) - Math.Max(item.Y, cluster.AverageTop);

                var sameByCenter = centerDelta <= Math.Max(0.002, refHeight * 0.35);
                var sameBySmallContainment = item.Height < avgHeight * 0.65
                    && overlap >= refHeight * 0.65
                    && centerDelta <= avgHeight * 0.55;
                var sameByOverlap = overlap >= refHeight * 0.65
                    && maxHeight <= refHeight * 1.8
                    && centerDelta <= refHeight * 0.45;
                if ((sameByCenter || sameBySmallContainment || sameByOverlap) && centerDelta < bestCenterDelta)
                {
                    bestCenterDelta = centerDelta;
                    matched = cluster;
                }
            }

            if (matched is null)
            {
                var cluster = new LineCluster
                {
                    SumCenterY = cy,
                    SumHeight = item.Height,
                    SumTop = item.Y,
                    SumBottom = bottom
                };
                cluster.Chars.Add(item);
                clusters.Add(cluster);
            }
            else
            {
                matched.Chars.Add(item);
                matched.SumCenterY += cy;
                matched.SumHeight += item.Height;
                matched.SumTop += item.Y;
                matched.SumBottom += bottom;
            }
        }

        // 同一視覺列再依水平大間距切成多個區段（例如多欄文件、表格各欄）
        var segments = new List<LineSegment>();
        foreach (var cluster in clusters)
        {
            var rowChars = cluster.Chars;
            rowChars.Sort((a, b) =>
            {
                var cmpX = a.X.CompareTo(b.X);
                return cmpX != 0 ? cmpX : a.Y.CompareTo(b.Y);
            });

            var rowMedianHeight = Median(rowChars.Select(c => c.Height));
            var rowInkWidths = rowChars.Where(c => !char.IsWhiteSpace(c.Value)).Select(c => c.Width).ToList();
            var rowMedianWidth = rowInkWidths.Count > 0 ? Median(rowInkWidths) : Median(rowChars.Select(c => c.Width));
            var maxCharWidth = Math.Max(rowMedianWidth * 2.5, 0.015);
            var splitGap = Math.Max(MinSegmentGap, rowMedianHeight * 1.8);

            LineSegment? current = null;
            double currentRight = 0;
            foreach (var rawChar in rowChars)
            {
                var ch = rawChar.Width > maxCharWidth
                    ? rawChar with { Width = maxCharWidth }
                    : rawChar;

                if (current is null || ch.X - currentRight > splitGap)
                {
                    current = new LineSegment();
                    segments.Add(current);
                    currentRight = ch.Right;
                }
                else if (ch.Right > currentRight)
                {
                    currentRight = ch.Right;
                }

                current.Chars.Add(ch);
            }
        }

        if (segments.Count == 0)
        {
            return PdfVisualTextLayout.Empty;
        }

        foreach (var segment in segments)
        {
            var chars = segment.Chars;
            var medianHeight = Median(chars.Select(c => c.Height));
            var medianCenterY = Median(chars.Select(c => c.CenterY));
            var inkWidths = chars.Where(c => !char.IsWhiteSpace(c.Value)).Select(c => c.Width).ToList();
            var medianWidth = inkWidths.Count > 0 ? Median(inkWidths) : Median(chars.Select(c => c.Width));
            var maxNormalHeight = Math.Max(0.008, medianHeight * 1.8);
            var maxCenterDrift = Math.Max(0.004, medianHeight * 0.6);

            var cleanTop = double.MaxValue;
            var cleanBottom = double.MinValue;
            foreach (var c in chars)
            {
                if (c.Height <= maxNormalHeight && Math.Abs(c.CenterY - medianCenterY) <= maxCenterDrift)
                {
                    if (c.Y < cleanTop)
                    {
                        cleanTop = c.Y;
                    }

                    if (c.Bottom > cleanBottom)
                    {
                        cleanBottom = c.Bottom;
                    }
                }
            }

            if (cleanTop == double.MaxValue || cleanBottom <= cleanTop)
            {
                cleanTop = medianCenterY - (medianHeight * 0.5);
                cleanBottom = medianCenterY + (medianHeight * 0.5);
            }
            else
            {
                var halfLimit = Math.Max(0.004, medianHeight * 0.85);
                cleanTop = Math.Max(cleanTop, medianCenterY - halfLimit);
                cleanBottom = Math.Min(cleanBottom, medianCenterY + halfLimit);
                if (cleanBottom <= cleanTop)
                {
                    cleanTop = medianCenterY - (medianHeight * 0.5);
                    cleanBottom = medianCenterY + (medianHeight * 0.5);
                }
            }

            segment.Left = chars.Min(c => c.X);
            segment.Right = chars.Max(c => c.Right);
            segment.Top = cleanTop;
            segment.Bottom = cleanBottom;
            segment.MedianHeight = medianHeight;
            segment.MedianWidth = medianWidth;
        }

        var orderedSegments = OrderSegments(segments);
        var visualChars = new List<PdfVisualTextLayout.VisualChar>(projected.Count);
        var visualLines = new List<PdfVisualTextLayout.VisualLine>(orderedSegments.Count);

        for (var lineIndex = 0; lineIndex < orderedSegments.Count; lineIndex++)
        {
            var segment = orderedSegments[lineIndex];
            visualLines.Add(new PdfVisualTextLayout.VisualLine(
                segment.Top,
                segment.Bottom,
                segment.MedianHeight,
                segment.MedianWidth));

            foreach (var c in segment.Chars)
            {
                visualChars.Add(new PdfVisualTextLayout.VisualChar(
                    c.Value,
                    lineIndex,
                    c.X,
                    c.Y,
                    c.Width,
                    c.Height));
            }
        }

        return new PdfVisualTextLayout([.. visualChars], [.. visualLines]);
    }

    private static List<LineSegment> OrderSegments(List<LineSegment> segments)
    {
        var result = new List<LineSegment>(segments.Count);
        OrderSegmentsCore(segments, result);
        return result;
    }

    private static void OrderSegmentsCore(List<LineSegment> segments, List<LineSegment> result)
    {
        if (segments.Count == 0)
        {
            return;
        }

        if (segments.Count == 1)
        {
            result.Add(segments[0]);
            return;
        }

        if (TryFindVerticalCut(segments, out var left, out var right))
        {
            OrderSegmentsCore(left, result);
            OrderSegmentsCore(right, result);
            return;
        }

        if (TryFindHorizontalCut(segments, out var top, out var bottom))
        {
            OrderSegmentsCore(top, result);
            OrderSegmentsCore(bottom, result);
            return;
        }

        segments.Sort((a, b) =>
        {
            var cmp = a.Top.CompareTo(b.Top);
            return cmp != 0 ? cmp : a.Left.CompareTo(b.Left);
        });
        result.AddRange(segments);
    }

    private static bool TryFindVerticalCut(
        List<LineSegment> segments,
        out List<LineSegment> left,
        out List<LineSegment> right)
    {
        left = [];
        right = [];

        var sorted = segments
            .OrderBy(s => s.Left)
            .ThenBy(s => s.Top)
            .ToList();
        var maxRight = sorted[0].Right;
        var bestGap = 0.0;
        var bestSplit = -1;

        for (var i = 1; i < sorted.Count; i++)
        {
            var gap = sorted[i].Left - maxRight;
            if (gap >= MinColumnGap && gap > bestGap && HasSideBySideOverlap(sorted, i))
            {
                bestGap = gap;
                bestSplit = i;
            }

            if (sorted[i].Right > maxRight)
            {
                maxRight = sorted[i].Right;
            }
        }

        if (bestSplit <= 0)
        {
            return false;
        }

        left = sorted.GetRange(0, bestSplit);
        right = sorted.GetRange(bestSplit, sorted.Count - bestSplit);
        return true;
    }

    private static bool HasSideBySideOverlap(List<LineSegment> sortedByLeft, int splitIndex)
    {
        for (var i = 0; i < splitIndex; i++)
        {
            var a = sortedByLeft[i];
            for (var j = splitIndex; j < sortedByLeft.Count; j++)
            {
                var b = sortedByLeft[j];
                var overlap = Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top);
                var minHeight = Math.Min(a.Bottom - a.Top, b.Bottom - b.Top);
                if (overlap > Math.Min(0.002, Math.Max(0.0, minHeight) * 0.25))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool TryFindHorizontalCut(
        List<LineSegment> segments,
        out List<LineSegment> top,
        out List<LineSegment> bottom)
    {
        top = [];
        bottom = [];

        var sorted = segments
            .OrderBy(s => s.Top)
            .ThenBy(s => s.Left)
            .ToList();
        var maxBottom = sorted[0].Bottom;
        var bestGap = 0.0;
        var bestSplit = -1;

        for (var i = 1; i < sorted.Count; i++)
        {
            var gap = sorted[i].Top - maxBottom;
            if (gap > 0.0005 && gap > bestGap)
            {
                bestGap = gap;
                bestSplit = i;
            }

            if (sorted[i].Bottom > maxBottom)
            {
                maxBottom = sorted[i].Bottom;
            }
        }

        if (bestSplit <= 0)
        {
            return false;
        }

        top = sorted.GetRange(0, bestSplit);
        bottom = sorted.GetRange(bestSplit, sorted.Count - bestSplit);
        return true;
    }

    private static double Median(IEnumerable<double> values)
    {
        var sorted = values.OrderBy(v => v).ToArray();
        return sorted.Length == 0 ? 0.0 : sorted[sorted.Length / 2];
    }

    public static int FindCharIndexAtPoint(
        PdfVisualTextLayout layout,
        double visualX,
        double visualY,
        double maxDistance = 0.06)
    {
        ArgumentNullException.ThrowIfNull(layout);
        var characters = layout.Characters;
        if (characters.Length == 0)
        {
            return -1;
        }

        var vx = Math.Clamp(visualX, 0.0, 1.0);
        var vy = Math.Clamp(visualY, 0.0, 1.0);

        var hitIndex = -1;
        var hitCenterDistSq = double.MaxValue;

        var bestIndex = -1;
        var bestDistance = double.MaxValue;

        for (var i = 0; i < characters.Length; i++)
        {
            var ch = characters[i];
            var left = ch.X;
            var top = ch.Y;
            var right = left + ch.Width;
            var bottom = top + ch.Height;

            var padX = Math.Max(0.001, ch.Width * 0.15);
            var padY = Math.Max(0.002, ch.Height * 0.2);

            if (vx >= left - padX && vx <= right + padX && vy >= top - padY && vy <= bottom + padY)
            {
                var cx = left + (ch.Width * 0.5);
                var cy = top + (ch.Height * 0.5);
                var distSq = ((vx - cx) * (vx - cx)) + ((vy - cy) * (vy - cy));
                if (distSq < hitCenterDistSq)
                {
                    hitCenterDistSq = distSq;
                    hitIndex = i;
                }

                continue;
            }

            var dx = vx < left ? left - vx : (vx > right ? vx - right : 0.0);
            var dy = vy < top ? top - vy : (vy > bottom ? vy - bottom : 0.0);
            var weightedDistance = Math.Sqrt((dx * dx) + (dy * 3.0 * dy * 3.0));
            if (weightedDistance < bestDistance)
            {
                bestDistance = weightedDistance;
                bestIndex = i;
            }
        }

        if (hitIndex >= 0)
        {
            return hitIndex;
        }

        return bestIndex >= 0 && bestDistance <= maxDistance ? bestIndex : -1;
    }

    public static (int StartIndex, int EndIndex) ExpandToWordRange(PdfVisualTextLayout layout, int charIndex)
    {
        ArgumentNullException.ThrowIfNull(layout);
        var characters = layout.Characters;
        if (characters.Length == 0 || charIndex < 0 || charIndex >= characters.Length)
        {
            return (-1, -1);
        }

        var target = characters[charIndex];
        var targetKind = ClassifyChar(target.Value);
        if (targetKind is WordCharKind.Whitespace or WordCharKind.Other)
        {
            return (charIndex, charIndex);
        }

        var maxGap = Math.Max(0.015, target.Height * 0.8);

        var start = charIndex;
        while (start > 0)
        {
            var prev = characters[start - 1];
            var curr = characters[start];
            if (prev.LineIndex != target.LineIndex
                || ClassifyChar(prev.Value) != targetKind
                || curr.X - (prev.X + prev.Width) > maxGap)
            {
                break;
            }

            start--;
        }

        var end = charIndex;
        while (end + 1 < characters.Length)
        {
            var curr = characters[end];
            var next = characters[end + 1];
            if (next.LineIndex != target.LineIndex
                || ClassifyChar(next.Value) != targetKind
                || next.X - (curr.X + curr.Width) > maxGap)
            {
                break;
            }

            end++;
        }

        return (start, end);
    }

    public static (int StartIndex, int EndIndex)? GetFullPageRange(PdfVisualTextLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        return layout.CharacterCount > 0 ? (0, layout.CharacterCount - 1) : null;
    }

    public static string ExtractSelectedText(PdfVisualTextLayout layout, int anchorIndex, int focusIndex)
    {
        ArgumentNullException.ThrowIfNull(layout);
        var characters = layout.Characters;
        if (characters.Length == 0 || anchorIndex < 0 || focusIndex < 0)
        {
            return string.Empty;
        }

        var start = Math.Clamp(Math.Min(anchorIndex, focusIndex), 0, characters.Length - 1);
        var end = Math.Clamp(Math.Max(anchorIndex, focusIndex), 0, characters.Length - 1);

        var builder = new StringBuilder(end - start + 1);
        for (var i = start; i <= end; i++)
        {
            var ch = characters[i];
            if (i > start)
            {
                var prev = characters[i - 1];
                if (ch.LineIndex != prev.LineIndex)
                {
                    builder.AppendLine();
                }
                else
                {
                    var gap = ch.X - (prev.X + prev.Width);
                    var spaceThreshold = Math.Max(0.003, Math.Min(prev.Height, ch.Height) * 0.28);
                    var bothCjk = ClassifyChar(prev.Value) == WordCharKind.Cjk
                        && ClassifyChar(ch.Value) == WordCharKind.Cjk;
                    var needsSpace = !char.IsWhiteSpace(prev.Value)
                        && !char.IsWhiteSpace(ch.Value)
                        && (bothCjk ? gap > Math.Max(spaceThreshold, prev.Width * 0.65) : gap > spaceThreshold);

                    if (needsSpace)
                    {
                        builder.Append(' ');
                    }
                }
            }

            builder.Append(ch.Value);
        }

        return builder.ToString();
    }

    public static IReadOnlyList<NormalizedRect> BuildSelectionRects(
        PdfVisualTextLayout layout,
        int anchorIndex,
        int focusIndex)
    {
        ArgumentNullException.ThrowIfNull(layout);
        var characters = layout.Characters;
        if (characters.Length == 0 || anchorIndex < 0 || focusIndex < 0)
        {
            return [];
        }

        var start = Math.Clamp(Math.Min(anchorIndex, focusIndex), 0, characters.Length - 1);
        var end = Math.Clamp(Math.Max(anchorIndex, focusIndex), 0, characters.Length - 1);

        var rects = new List<NormalizedRect>();
        var currentLineIndex = -1;
        double runLeft = 0;
        double runTop = 0;
        double runRight = 0;
        double runBottom = 0;
        var hasRun = false;

        for (var i = start; i <= end; i++)
        {
            var ch = characters[i];
            var line = layout.Lines[ch.LineIndex];

            // 使用該行的乾淨上下界，避免個別異常字元拉高整個反白區塊
            var charTop = Math.Clamp(ch.Y, line.CleanTop, line.CleanBottom);
            var charBottom = Math.Clamp(ch.Y + ch.Height, charTop, line.CleanBottom);
            if (charBottom - charTop < line.MedianHeight * 0.5)
            {
                charTop = line.CleanTop;
                charBottom = line.CleanBottom;
            }

            var charLeft = ch.X;
            var charRight = ch.X + ch.Width;

            if (!hasRun)
            {
                currentLineIndex = ch.LineIndex;
                runLeft = charLeft;
                runTop = charTop;
                runRight = charRight;
                runBottom = charBottom;
                hasRun = true;
                continue;
            }

            var maxMergeGap = Math.Max(MinSegmentGap, line.MedianHeight * 1.8);
            var horizontalGap = charLeft - runRight;
            if (ch.LineIndex == currentLineIndex && horizontalGap <= maxMergeGap)
            {
                runLeft = Math.Min(runLeft, charLeft);
                runTop = Math.Min(runTop, charTop);
                runRight = Math.Max(runRight, charRight);
                runBottom = Math.Max(runBottom, charBottom);
            }
            else
            {
                rects.Add(new NormalizedRect(runLeft, runTop, runRight - runLeft, runBottom - runTop));
                currentLineIndex = ch.LineIndex;
                runLeft = charLeft;
                runTop = charTop;
                runRight = charRight;
                runBottom = charBottom;
            }
        }

        if (hasRun)
        {
            rects.Add(new NormalizedRect(runLeft, runTop, runRight - runLeft, runBottom - runTop));
        }

        return rects;
    }

    private static WordCharKind ClassifyChar(char c)
    {
        if (char.IsWhiteSpace(c))
        {
            return WordCharKind.Whitespace;
        }

        if ((c >= '0' && c <= '9')
            || (c >= 'A' && c <= 'Z')
            || (c >= 'a' && c <= 'z')
            || c == '_')
        {
            return WordCharKind.AsciiWord;
        }

        if (c >= 0x2E80 && !char.IsPunctuation(c) && !char.IsSymbol(c))
        {
            return WordCharKind.Cjk;
        }

        return WordCharKind.Other;
    }
}
