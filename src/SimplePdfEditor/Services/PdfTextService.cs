using System.Text;
using Com.Mark.SimplePdfEditor.Helpers;
using Com.Mark.SimplePdfEditor.Models;
using Microsoft.Extensions.Logging;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace Com.Mark.SimplePdfEditor.Services;

public sealed class PdfTextService : IPdfTextService
{
    private const int MaxCachedDocuments = 4;
    private const int SnippetRadius = 28;

    private readonly ILogger<PdfTextService> _logger;
    private readonly SemaphoreSlim _extractLock = new(1, 1);
    private readonly object _cacheLock = new();
    private readonly Dictionary<string, (long Length, long LastWriteTicks, PdfTextDocument Document)> _cache =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly LinkedList<string> _lruOrder = new();

    public PdfTextService(ILogger<PdfTextService> logger)
    {
        _logger = logger;
    }

    public async Task<IReadOnlyList<PdfSearchMatch>> SearchAsync(
        IReadOnlyList<PdfPageModel> pages,
        string query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pages);
        var trimmedQuery = query?.Trim() ?? string.Empty;
        if (trimmedQuery.Length == 0)
        {
            return [];
        }

        var matches = new List<PdfSearchMatch>();
        var documentCache = new Dictionary<string, PdfTextDocument>(StringComparer.OrdinalIgnoreCase);

        for (var pageIndex = 0; pageIndex < pages.Count; pageIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var pageModel = pages[pageIndex];
            if (pageModel.IsBlankPage || string.IsNullOrWhiteSpace(pageModel.SourceFilePath))
            {
                continue;
            }

            var sourcePath = pageModel.SourceFilePath;
            if (!documentCache.TryGetValue(sourcePath, out var textDocument))
            {
                textDocument = await GetOrExtractAsync(sourcePath, cancellationToken).ConfigureAwait(false);
                documentCache[sourcePath] = textDocument;
            }

            if (pageModel.SourcePageIndex < 0 || pageModel.SourcePageIndex >= textDocument.Pages.Count)
            {
                continue;
            }

            var textPage = textDocument.Pages[pageModel.SourcePageIndex];
            if (string.IsNullOrEmpty(textPage.Text) || textPage.Characters.Count == 0)
            {
                continue;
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

                var rects = BuildMatchRects(textPage, foundIndex, trimmedQuery.Length, pageModel.RotationDegrees);
                if (rects.Count > 0)
                {
                    matches.Add(new PdfSearchMatch
                    {
                        PageIndex = pageIndex,
                        Snippet = BuildSnippet(textPage.Text, foundIndex, trimmedQuery.Length),
                        Rects = rects
                    });
                }

                searchIndex = foundIndex + Math.Max(1, trimmedQuery.Length);
            }
        }

        return matches;
    }

    public async Task<string> GetPageTextAsync(PdfPageModel page, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (page.IsBlankPage || string.IsNullOrWhiteSpace(page.SourceFilePath))
        {
            return string.Empty;
        }

        var document = await GetOrExtractAsync(page.SourceFilePath, cancellationToken).ConfigureAwait(false);
        return page.SourcePageIndex >= 0 && page.SourcePageIndex < document.Pages.Count
            ? document.Pages[page.SourcePageIndex].Text
            : string.Empty;
    }

    public void InvalidateFile(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return;
        }

        lock (_cacheLock)
        {
            if (_cache.Remove(filePath, out var entry))
            {
                var node = _lruOrder.Find(filePath);
                if (node is not null)
                {
                    _lruOrder.Remove(node);
                }
            }
        }
    }

    private async Task<PdfTextDocument> GetOrExtractAsync(string filePath, CancellationToken cancellationToken)
    {
        if (!File.Exists(filePath))
        {
            return new PdfTextDocument { FilePath = filePath };
        }

        var info = new FileInfo(filePath);
        var length = info.Length;
        var lastWriteTicks = info.LastWriteTimeUtc.Ticks;

        lock (_cacheLock)
        {
            if (_cache.TryGetValue(filePath, out var cached)
                && cached.Length == length
                && cached.LastWriteTicks == lastWriteTicks)
            {
                var node = _lruOrder.Find(filePath);
                if (node is not null)
                {
                    _lruOrder.Remove(node);
                    _lruOrder.AddFirst(node);
                }

                return cached.Document;
            }
        }

        await _extractLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            lock (_cacheLock)
            {
                if (_cache.TryGetValue(filePath, out var cached)
                    && cached.Length == length
                    && cached.LastWriteTicks == lastWriteTicks)
                {
                    return cached.Document;
                }
            }

            var document = await Task.Run(
                () => ExtractDocument(filePath, cancellationToken),
                cancellationToken).ConfigureAwait(false);

            info.Refresh();
            lock (_cacheLock)
            {
                _cache[filePath] = (info.Length, info.LastWriteTimeUtc.Ticks, document);
                var existingNode = _lruOrder.Find(filePath);
                if (existingNode is not null)
                {
                    _lruOrder.Remove(existingNode);
                }

                _lruOrder.AddFirst(filePath);
                while (_cache.Count > MaxCachedDocuments && _lruOrder.Last is not null)
                {
                    var oldestKey = _lruOrder.Last.Value;
                    _lruOrder.RemoveLast();
                    _cache.Remove(oldestKey);
                }
            }

            return document;
        }
        finally
        {
            _extractLock.Release();
        }
    }

    private PdfTextDocument ExtractDocument(string filePath, CancellationToken cancellationToken)
    {
        try
        {
            using var pdf = PdfDocument.Open(filePath);
            var pages = new List<PdfTextPage>(pdf.NumberOfPages);
            for (var pageNumber = 1; pageNumber <= pdf.NumberOfPages; pageNumber++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var page = pdf.GetPage(pageNumber);
                pages.Add(ExtractPage(page, pageNumber - 1));
            }

            return new PdfTextDocument { FilePath = filePath, Pages = pages };
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "擷取 PDF 文字層失敗：{FilePath}", filePath);
            return new PdfTextDocument { FilePath = filePath };
        }
    }

    private static PdfTextPage ExtractPage(Page page, int pageIndex)
    {
        var width = page.Width > 0 ? page.Width : 595.0;
        var height = page.Height > 0 ? page.Height : 842.0;
        var textBuilder = new StringBuilder();
        var characters = new List<PdfTextCharacter>();

        foreach (var letter in page.Letters)
        {
            var value = letter.Value;
            if (string.IsNullOrEmpty(value))
            {
                continue;
            }

            var box = letter.BoundingBox;
            var left = Math.Clamp(box.Left / width, 0.0, 1.0);
            var right = Math.Clamp(box.Right / width, 0.0, 1.0);
            var top = Math.Clamp(1.0 - (box.Top / height), 0.0, 1.0);
            var bottom = Math.Clamp(1.0 - (box.Bottom / height), 0.0, 1.0);
            var rect = new NormalizedRect(
                Math.Min(left, right),
                Math.Min(top, bottom),
                Math.Abs(right - left),
                Math.Abs(bottom - top));

            foreach (var character in value)
            {
                textBuilder.Append(character);
                characters.Add(new PdfTextCharacter
                {
                    Value = character.ToString(),
                    Bounds = rect
                });
            }
        }

        return new PdfTextPage
        {
            PageIndex = pageIndex,
            Text = textBuilder.ToString(),
            Characters = characters
        };
    }

    private static IReadOnlyList<NormalizedRect> BuildMatchRects(
        PdfTextPage textPage,
        int startIndex,
        int length,
        int rotationDegrees)
    {
        var rects = new List<NormalizedRect>();
        var endIndex = Math.Min(textPage.Text.Length, startIndex + length);
        var count = Math.Min(endIndex, textPage.Characters.Count);

        for (var i = Math.Max(0, startIndex); i < count; i++)
        {
            var bounds = textPage.Characters[i].Bounds;
            if (bounds.Width <= 0 || bounds.Height <= 0)
            {
                continue;
            }

            var visual = MosaicRegionHelper.ToVisualRect(
                bounds.X,
                bounds.Y,
                bounds.Width,
                bounds.Height,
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
