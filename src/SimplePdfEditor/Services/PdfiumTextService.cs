using System.Text;
using Com.Mark.SimplePdfEditor.Helpers;
using Com.Mark.SimplePdfEditor.Models;
using Microsoft.Extensions.Logging;

namespace Com.Mark.SimplePdfEditor.Services;

/// <summary>
/// 以原生 PDFium 按頁懶載入擷取 PDF 文字層與精準字元邊界（與 PDFium 渲染像素一致）；
/// 若 PDFium 不可用或開檔失敗，自動無縫降級至 <see cref="PdfTextService"/>（PdfPig）。
/// </summary>
public sealed class PdfiumTextService : IPdfTextService, IDisposable
{
    private const int MaxCachedPages = 256;

    private readonly PdfiumLibrary _pdfium;
    private readonly PdfTextService _fallback;
    private readonly ILogger<PdfiumTextService> _logger;
    private readonly object _cacheLock = new();
    private readonly Dictionary<PageCacheKey, CachedPageEntry> _pageCache = new();
    private readonly LinkedList<PageCacheKey> _lruOrder = new();
    private bool _disposed;

    public PdfiumTextService(
        PdfiumLibrary pdfium,
        PdfTextService fallback,
        ILogger<PdfiumTextService> logger)
    {
        _pdfium = pdfium;
        _fallback = fallback;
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

        if (!_pdfium.IsAvailable)
        {
            return await _fallback.SearchAsync(pages, query!, cancellationToken).ConfigureAwait(false);
        }

        var matches = new List<PdfSearchMatch>();
        for (var pageIndex = 0; pageIndex < pages.Count; pageIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var pageModel = pages[pageIndex];
            if (pageModel.IsBlankPage || string.IsNullOrWhiteSpace(pageModel.SourceFilePath))
            {
                continue;
            }

            var textPage = await GetOrExtractPageAsync(
                pageModel.SourceFilePath,
                pageModel.SourcePageIndex,
                cancellationToken).ConfigureAwait(false);

            if (textPage is null)
            {
                continue;
            }

            PdfTextSearchHelper.CollectMatches(
                textPage,
                pageIndex,
                pageModel.RotationDegrees,
                trimmedQuery,
                matches,
                cancellationToken);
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

        if (!_pdfium.IsAvailable)
        {
            return await _fallback.GetPageTextAsync(page, cancellationToken).ConfigureAwait(false);
        }

        var textPage = await GetOrExtractPageAsync(page.SourceFilePath, page.SourcePageIndex, cancellationToken)
            .ConfigureAwait(false);
        if (textPage is not null)
        {
            return textPage.Text;
        }

        return await _fallback.GetPageTextAsync(page, cancellationToken).ConfigureAwait(false);
    }

    public async Task<PdfTextPage?> GetTextPageAsync(PdfPageModel page, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (page.IsBlankPage || string.IsNullOrWhiteSpace(page.SourceFilePath))
        {
            return null;
        }

        if (!_pdfium.IsAvailable)
        {
            return await _fallback.GetTextPageAsync(page, cancellationToken).ConfigureAwait(false);
        }

        var textPage = await GetOrExtractPageAsync(page.SourceFilePath, page.SourcePageIndex, cancellationToken)
            .ConfigureAwait(false);
        if (textPage is not null)
        {
            return textPage;
        }

        return await _fallback.GetTextPageAsync(page, cancellationToken).ConfigureAwait(false);
    }

    public async Task<string> GetTextInRegionAsync(
        PdfPageModel page,
        NormalizedRect visualRegion,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (page.IsBlankPage
            || string.IsNullOrWhiteSpace(page.SourceFilePath)
            || visualRegion.Width <= 0.0005
            || visualRegion.Height <= 0.0005)
        {
            return string.Empty;
        }

        if (!_pdfium.IsAvailable)
        {
            return await _fallback.GetTextInRegionAsync(page, visualRegion, cancellationToken).ConfigureAwait(false);
        }

        var textPage = await GetOrExtractPageAsync(page.SourceFilePath, page.SourcePageIndex, cancellationToken)
            .ConfigureAwait(false);
        if (textPage is not null)
        {
            return PdfTextSearchHelper.ExtractTextInRegion(textPage, visualRegion, page.RotationDegrees);
        }

        return await _fallback.GetTextInRegionAsync(page, visualRegion, cancellationToken).ConfigureAwait(false);
    }

    public void InvalidateFile(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return;
        }

        _pdfium.InvalidateFile(filePath);
        _fallback.InvalidateFile(filePath);

        lock (_cacheLock)
        {
            var keysToRemove = _pageCache.Keys
                .Where(k => string.Equals(k.FilePath, filePath, StringComparison.OrdinalIgnoreCase))
                .ToList();

            foreach (var key in keysToRemove)
            {
                if (_pageCache.Remove(key, out var entry))
                {
                    _lruOrder.Remove(entry.Node);
                }
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        lock (_cacheLock)
        {
            _pageCache.Clear();
            _lruOrder.Clear();
        }
    }

    private async Task<PdfTextPage?> GetOrExtractPageAsync(
        string filePath,
        int sourcePageIndex,
        CancellationToken cancellationToken)
    {
        if (sourcePageIndex < 0 || !TryGetFileStamp(filePath, out var stamp))
        {
            return null;
        }

        var key = new PageCacheKey(filePath, sourcePageIndex);
        lock (_cacheLock)
        {
            if (_pageCache.TryGetValue(key, out var cached)
                && cached.Length == stamp.Length
                && cached.LastWriteTicks == stamp.LastWriteTicks)
            {
                _lruOrder.Remove(cached.Node);
                _lruOrder.AddFirst(cached.Node);
                return cached.Page;
            }
        }

        var extracted = await Task.Run(
            () => ExtractPageInternal(filePath, sourcePageIndex, cancellationToken),
            cancellationToken).ConfigureAwait(false);

        if (extracted is null)
        {
            return null;
        }

        if (!TryGetFileStamp(filePath, out var latestStamp))
        {
            latestStamp = stamp;
        }

        lock (_cacheLock)
        {
            AddOrUpdateCacheLocked(key, latestStamp.Length, latestStamp.LastWriteTicks, extracted);
        }

        return extracted;
    }

    private PdfTextPage? ExtractPageInternal(
        string filePath,
        int sourcePageIndex,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            lock (_pdfium.SyncLock)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var docHandle = _pdfium.GetOrOpenDocumentLocked(filePath);
                if (docHandle == 0)
                {
                    return null;
                }

                var pageCount = PdfiumNative.FPDF_GetPageCount(docHandle);
                if (sourcePageIndex < 0 || sourcePageIndex >= pageCount)
                {
                    return null;
                }

                var pageHandle = PdfiumNative.FPDF_LoadPage(docHandle, sourcePageIndex);
                if (pageHandle == 0)
                {
                    return null;
                }

                try
                {
                    var width = PdfiumNative.FPDF_GetPageWidthF(pageHandle);
                    var height = PdfiumNative.FPDF_GetPageHeightF(pageHandle);
                    if (width <= 0)
                    {
                        width = 595.0f;
                    }

                    if (height <= 0)
                    {
                        height = 842.0f;
                    }

                    var textPageHandle = PdfiumNative.FPDFText_LoadPage(pageHandle);
                    if (textPageHandle == 0)
                    {
                        return new PdfTextPage { PageIndex = sourcePageIndex };
                    }

                    try
                    {
                        var charCount = PdfiumNative.FPDFText_CountChars(textPageHandle);
                        if (charCount <= 0)
                        {
                            return new PdfTextPage { PageIndex = sourcePageIndex };
                        }

                        var textBuilder = new StringBuilder(charCount);
                        var characters = new List<PdfTextCharacter>(charCount);

                        for (var i = 0; i < charCount; i++)
                        {
                            if ((i & 0x3FF) == 0)
                            {
                                cancellationToken.ThrowIfCancellationRequested();
                            }

                            var unicode = PdfiumNative.FPDFText_GetUnicode(textPageHandle, i);
                            if (unicode == 0 || unicode > char.MaxValue)
                            {
                                continue;
                            }

                            var ch = (char)unicode;
                            float rx = 0;
                            float ry = 0;
                            float rw = 0;
                            float rh = 0;

                            if (!char.IsControl(ch)
                                && PdfiumNative.FPDFText_GetCharBox(
                                    textPageHandle,
                                    i,
                                    out var left,
                                    out var right,
                                    out var bottom,
                                    out var top))
                            {
                                SanitizeCharBox(
                                    textPageHandle,
                                    i,
                                    ref left,
                                    ref right,
                                    ref bottom,
                                    ref top);

                                const int deviceScale = 10000;
                                double normLeft;
                                double normRight;
                                double normTop;
                                double normBottom;

                                if (PdfiumNative.FPDF_PageToDevice(
                                        pageHandle,
                                        0,
                                        0,
                                        deviceScale,
                                        deviceScale,
                                        0,
                                        left,
                                        top,
                                        out var dx1,
                                        out var dy1)
                                    && PdfiumNative.FPDF_PageToDevice(
                                        pageHandle,
                                        0,
                                        0,
                                        deviceScale,
                                        deviceScale,
                                        0,
                                        right,
                                        bottom,
                                        out var dx2,
                                        out var dy2))
                                {
                                    normLeft = Math.Clamp(dx1 / (double)deviceScale, 0.0, 1.0);
                                    normRight = Math.Clamp(dx2 / (double)deviceScale, 0.0, 1.0);
                                    normTop = Math.Clamp(dy1 / (double)deviceScale, 0.0, 1.0);
                                    normBottom = Math.Clamp(dy2 / (double)deviceScale, 0.0, 1.0);
                                }
                                else
                                {
                                    normLeft = Math.Clamp(left / width, 0.0, 1.0);
                                    normRight = Math.Clamp(right / width, 0.0, 1.0);
                                    normTop = Math.Clamp(1.0 - (top / height), 0.0, 1.0);
                                    normBottom = Math.Clamp(1.0 - (bottom / height), 0.0, 1.0);
                                }

                                rx = (float)Math.Min(normLeft, normRight);
                                ry = (float)Math.Min(normTop, normBottom);
                                rw = (float)Math.Abs(normRight - normLeft);
                                rh = (float)Math.Abs(normBottom - normTop);
                            }

                            textBuilder.Append(ch);
                            characters.Add(new PdfTextCharacter(ch, rx, ry, rw, rh));
                        }

                        return new PdfTextPage
                        {
                            PageIndex = sourcePageIndex,
                            Text = textBuilder.ToString(),
                            Characters = [.. characters]
                        };
                    }
                    finally
                    {
                        PdfiumNative.FPDFText_ClosePage(textPageHandle);
                    }
                }
                finally
                {
                    PdfiumNative.FPDF_ClosePage(pageHandle);
                }
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "PDFium 擷取第 {PageIndex} 頁文字失敗：{FilePath}", sourcePageIndex + 1, filePath);
            return null;
        }
    }

    /// <summary>
    /// 修正部分 CJK CIDFont 因 FontBBox 過大導致 <c>FPDFText_GetCharBox</c> 回傳異常超大邊界的問題，
    /// 透過字體大小、變換矩陣與字元基線原點將異常寬／高限制在合理字身（em）範圍內。
    /// </summary>
    private static void SanitizeCharBox(
        nint textPageHandle,
        int charIndex,
        ref double left,
        ref double right,
        ref double bottom,
        ref double top)
    {
        var fontSize = PdfiumNative.FPDFText_GetFontSize(textPageHandle, charIndex);
        if (fontSize <= 0.5 || double.IsNaN(fontSize) || double.IsInfinity(fontSize))
        {
            return;
        }

        if (!PdfiumNative.FPDFText_GetCharOrigin(textPageHandle, charIndex, out var originX, out var originY))
        {
            return;
        }

        var scaleX = 1.0;
        var scaleY = 1.0;
        if (PdfiumNative.FPDFText_GetMatrix(textPageHandle, charIndex, out var matrix))
        {
            var sx = Math.Sqrt(((double)matrix.A * matrix.A) + ((double)matrix.B * matrix.B));
            var sy = Math.Sqrt(((double)matrix.C * matrix.C) + ((double)matrix.D * matrix.D));
            if (sx > 0.01 && !double.IsNaN(sx) && !double.IsInfinity(sx))
            {
                scaleX = sx;
            }

            if (sy > 0.01 && !double.IsNaN(sy) && !double.IsInfinity(sy))
            {
                scaleY = sy;
            }
        }

        var effectiveEmWidth = fontSize * scaleX;
        var effectiveEmHeight = fontSize * scaleY;
        if (effectiveEmWidth <= 0.5 || effectiveEmHeight <= 0.5)
        {
            return;
        }

        var boxLeft = Math.Min(left, right);
        var boxRight = Math.Max(left, right);
        var boxBottom = Math.Min(bottom, top);
        var boxTop = Math.Max(bottom, top);

        var angle = PdfiumNative.FPDFText_GetCharAngle(textPageHandle, charIndex);
        var rad = angle >= 0f ? (double)angle : 0.0;
        var absSin = Math.Abs(Math.Sin(rad));
        var absCos = Math.Abs(Math.Cos(rad));

        if (absSin < 0.1)
        {
            var upright = Math.Cos(rad) >= 0.0;
            if (boxTop - boxBottom > effectiveEmHeight * 1.45)
            {
                var limitBottom = upright ? originY - (effectiveEmHeight * 0.25) : originY - (effectiveEmHeight * 0.95);
                var limitTop = upright ? originY + (effectiveEmHeight * 0.95) : originY + (effectiveEmHeight * 0.25);
                var clampedBottom = Math.Max(boxBottom, limitBottom);
                var clampedTop = Math.Min(boxTop, limitTop);
                if (clampedTop - clampedBottom >= effectiveEmHeight * 0.25)
                {
                    boxBottom = clampedBottom;
                    boxTop = clampedTop;
                }
                else
                {
                    boxBottom = upright ? originY - (effectiveEmHeight * 0.20) : originY - (effectiveEmHeight * 0.85);
                    boxTop = upright ? originY + (effectiveEmHeight * 0.85) : originY + (effectiveEmHeight * 0.20);
                }
            }

            if (boxRight - boxLeft > effectiveEmWidth * 1.55)
            {
                var limitLeft = upright ? originX - (effectiveEmWidth * 0.10) : originX - (effectiveEmWidth * 1.10);
                var limitRight = upright ? originX + (effectiveEmWidth * 1.10) : originX + (effectiveEmWidth * 0.10);
                var clampedLeft = Math.Max(boxLeft, limitLeft);
                var clampedRight = Math.Min(boxRight, limitRight);
                if (clampedRight - clampedLeft >= effectiveEmWidth * 0.15)
                {
                    boxLeft = clampedLeft;
                    boxRight = clampedRight;
                }
                else
                {
                    boxLeft = upright ? originX : originX - effectiveEmWidth;
                    boxRight = upright ? originX + effectiveEmWidth : originX;
                }
            }
        }
        else if (absCos < 0.1)
        {
            var rotatedUp = Math.Sin(rad) >= 0.0;
            if (boxRight - boxLeft > effectiveEmHeight * 1.45)
            {
                var limitLeft = rotatedUp ? originX - (effectiveEmHeight * 0.95) : originX - (effectiveEmHeight * 0.25);
                var limitRight = rotatedUp ? originX + (effectiveEmHeight * 0.25) : originX + (effectiveEmHeight * 0.95);
                var clampedLeft = Math.Max(boxLeft, limitLeft);
                var clampedRight = Math.Min(boxRight, limitRight);
                if (clampedRight - clampedLeft >= effectiveEmHeight * 0.25)
                {
                    boxLeft = clampedLeft;
                    boxRight = clampedRight;
                }
                else
                {
                    boxLeft = rotatedUp ? originX - (effectiveEmHeight * 0.85) : originX - (effectiveEmHeight * 0.20);
                    boxRight = rotatedUp ? originX + (effectiveEmHeight * 0.20) : originX + (effectiveEmHeight * 0.85);
                }
            }

            if (boxTop - boxBottom > effectiveEmWidth * 1.55)
            {
                var limitBottom = rotatedUp ? originY - (effectiveEmWidth * 0.10) : originY - (effectiveEmWidth * 1.10);
                var limitTop = rotatedUp ? originY + (effectiveEmWidth * 1.10) : originY + (effectiveEmWidth * 0.10);
                var clampedBottom = Math.Max(boxBottom, limitBottom);
                var clampedTop = Math.Min(boxTop, limitTop);
                if (clampedTop - clampedBottom >= effectiveEmWidth * 0.15)
                {
                    boxBottom = clampedBottom;
                    boxTop = clampedTop;
                }
                else
                {
                    boxBottom = rotatedUp ? originY : originY - effectiveEmWidth;
                    boxTop = rotatedUp ? originY + effectiveEmWidth : originY;
                }
            }
        }

        left = boxLeft;
        right = boxRight;
        bottom = boxBottom;
        top = boxTop;
    }

    private void AddOrUpdateCacheLocked(
        PageCacheKey key,
        long length,
        long lastWriteTicks,
        PdfTextPage page)
    {
        if (_pageCache.TryGetValue(key, out var existing))
        {
            _lruOrder.Remove(existing.Node);
            _lruOrder.AddFirst(existing.Node);
            _pageCache[key] = new CachedPageEntry(existing.Node, length, lastWriteTicks, page);
            return;
        }

        var node = _lruOrder.AddFirst(key);
        _pageCache[key] = new CachedPageEntry(node, length, lastWriteTicks, page);

        while (_pageCache.Count > MaxCachedPages && _lruOrder.Last is not null)
        {
            var oldestKey = _lruOrder.Last.Value;
            _lruOrder.RemoveLast();
            _pageCache.Remove(oldestKey);
        }
    }

    private static bool TryGetFileStamp(string filePath, out (long Length, long LastWriteTicks) stamp)
    {
        if (!File.Exists(filePath))
        {
            stamp = default;
            return false;
        }

        var info = new FileInfo(filePath);
        stamp = (info.Length, info.LastWriteTimeUtc.Ticks);
        return true;
    }

    private readonly struct PageCacheKey(string filePath, int pageIndex) : IEquatable<PageCacheKey>
    {
        public string FilePath { get; } = filePath;

        public int PageIndex { get; } = pageIndex;

        public bool Equals(PageCacheKey other) =>
            PageIndex == other.PageIndex
            && string.Equals(FilePath, other.FilePath, StringComparison.OrdinalIgnoreCase);

        public override bool Equals(object? obj) => obj is PageCacheKey other && Equals(other);

        public override int GetHashCode() =>
            HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(FilePath), PageIndex);
    }

    private sealed record CachedPageEntry(
        LinkedListNode<PageCacheKey> Node,
        long Length,
        long LastWriteTicks,
        PdfTextPage Page);
}
