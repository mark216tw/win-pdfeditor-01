using System.Text;
using Com.Mark.SimplePdfEditor.Models;

namespace Com.Mark.SimplePdfEditor.Helpers;

public static class PdfTextSearchHelper
{
    private const int SnippetRadius = 28;

    public static void CollectMatches(
        PdfTextPage textPage,
        int documentPageIndex,
        int rotationDegrees,
        string trimmedQuery,
        List<PdfSearchMatch> matches,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(textPage.Text) || textPage.Characters.Length == 0)
        {
            return;
        }

        var searchIndex = 0;
        while (searchIndex < textPage.Text.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var foundIndex = textPage.Text.IndexOf(trimmedQuery, searchIndex, StringComparison.OrdinalIgnoreCase);
            if (foundIndex < 0)
            {
                break;
            }

            var rects = BuildMatchRects(textPage, foundIndex, trimmedQuery.Length, rotationDegrees);
            if (rects.Count > 0)
            {
                matches.Add(new PdfSearchMatch
                {
                    PageIndex = documentPageIndex,
                    Snippet = BuildSnippet(textPage.Text, foundIndex, trimmedQuery.Length),
                    Rects = rects
                });
            }

            searchIndex = foundIndex + Math.Max(1, trimmedQuery.Length);
        }
    }

    public static string ExtractTextInRegion(
        PdfTextPage textPage,
        NormalizedRect visualRegion,
        int rotationDegrees)
    {
        if (textPage.Characters.Length == 0
            || visualRegion.Width <= 0.0005
            || visualRegion.Height <= 0.0005)
        {
            return string.Empty;
        }

        var sourceRegion = MosaicRegionHelper.ToSourceRect(
            visualRegion.X,
            visualRegion.Y,
            visualRegion.Width,
            visualRegion.Height,
            rotationDegrees);

        var regionRight = sourceRegion.X + sourceRegion.Width;
        var regionBottom = sourceRegion.Y + sourceRegion.Height;
        var builder = new StringBuilder();
        double? lastCenterY = null;

        foreach (var ch in textPage.Characters)
        {
            var centerX = ch.X + (ch.Width / 2.0);
            var centerY = ch.Y + (ch.Height / 2.0);
            if (centerX < sourceRegion.X
                || centerX > regionRight
                || centerY < sourceRegion.Y
                || centerY > regionBottom)
            {
                continue;
            }

            if (lastCenterY.HasValue && Math.Abs(centerY - lastCenterY.Value) > Math.Max(0.012, ch.Height * 0.7))
            {
                builder.AppendLine();
            }

            builder.Append(ch.Value);
            lastCenterY = centerY;
        }

        return builder.ToString().Trim();
    }

    public static IReadOnlyList<NormalizedRect> BuildMatchRects(
        PdfTextPage textPage,
        int startIndex,
        int length,
        int rotationDegrees)
    {
        var rects = new List<NormalizedRect>();
        var endIndex = Math.Min(textPage.Text.Length, startIndex + length);
        var count = Math.Min(endIndex, textPage.Characters.Length);

        for (var i = Math.Max(0, startIndex); i < count; i++)
        {
            var ch = textPage.Characters[i];
            if (ch.Width <= 0 || ch.Height <= 0)
            {
                continue;
            }

            var visual = MosaicRegionHelper.ToVisualRect(
                ch.X,
                ch.Y,
                ch.Width,
                ch.Height,
                rotationDegrees);

            if (visual.Width > 0 && visual.Height > 0)
            {
                rects.Add(visual);
            }
        }

        return MergeRects(rects);
    }

    private static IReadOnlyList<NormalizedRect> MergeRects(List<NormalizedRect> rects)
    {
        if (rects.Count <= 1)
        {
            return rects;
        }

        var ordered = rects
            .OrderBy(r => Math.Round(r.Y, 2))
            .ThenBy(r => r.X)
            .ToList();
        var merged = new List<NormalizedRect>();

        foreach (var rect in ordered)
        {
            if (merged.Count == 0)
            {
                merged.Add(rect);
                continue;
            }

            var last = merged[^1];
            var sameLine = Math.Abs(rect.Y - last.Y) <= Math.Max(rect.Height, last.Height) * 0.6;
            var horizontalGap = rect.X - (last.X + last.Width);
            if (sameLine && horizontalGap <= 0.03 && horizontalGap >= -0.05)
            {
                var left = Math.Min(last.X, rect.X);
                var top = Math.Min(last.Y, rect.Y);
                var right = Math.Max(last.X + last.Width, rect.X + rect.Width);
                var bottom = Math.Max(last.Y + last.Height, rect.Y + rect.Height);
                merged[^1] = new NormalizedRect(left, top, right - left, bottom - top);
            }
            else
            {
                merged.Add(rect);
            }
        }

        return merged;
    }

    private static string BuildSnippet(string text, int matchIndex, int matchLength)
    {
        var snippetStart = Math.Max(0, matchIndex - SnippetRadius);
        var snippetEnd = Math.Min(text.Length, matchIndex + matchLength + SnippetRadius);
        var snippet = text[snippetStart..snippetEnd]
            .Replace('\r', ' ')
            .Replace('\n', ' ')
            .Replace('\t', ' ');
        if (snippetStart > 0)
        {
            snippet = "…" + snippet;
        }

        if (snippetEnd < text.Length)
        {
            snippet += "…";
        }

        return snippet;
    }
}
