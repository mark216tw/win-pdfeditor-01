using System.Text;
using Com.Mark.SimplePdfEditor.Helpers;
using Com.Mark.SimplePdfEditor.Models;
using Microsoft.Extensions.Logging;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace Com.Mark.SimplePdfEditor.Services;

public sealed class PdfTextService : IPdfTextService, IDisposable
{
    private const int MaxCachedPages = 256;

    private readonly ILogger<PdfTextService> _logger;
    private readonly IPdfPasswordStore? _passwordStore;
    private readonly SemaphoreSlim _extractLock = new(1, 1);
    private readonly object _cacheLock = new();
    private readonly Dictionary<PageCacheKey, CachedPageEntry> _pageCache = new();
    private readonly LinkedList<PageCacheKey> _lruOrder = new();
    private bool _disposed;

    public PdfTextService(
        ILogger<PdfTextService> logger,
        IPdfPasswordStore? passwordStore = null)
    {
        _logger = logger;
        _passwordStore = passwordStore;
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

        // 依來源檔分組找出尚未快取的頁碼，同一來源檔只開啟一次 PdfDocument
        var missingByFile = new Dictionary<string, HashSet<int>>(StringComparer.OrdinalIgnoreCase);
        var fileStamps = new Dictionary<string, (long Length, long LastWriteTicks)>(StringComparer.OrdinalIgnoreCase);

        for (var i = 0; i < pages.Count; i++)
        {
            var pageModel = pages[i];
            if (pageModel.IsBlankPage || string.IsNullOrWhiteSpace(pageModel.SourceFilePath))
            {
                continue;
            }

            var sourcePath = pageModel.SourceFilePath;
            if (!fileStamps.TryGetValue(sourcePath, out var stamp))
            {
                if (!TryGetFileStamp(sourcePath, out stamp))
                {
                    continue;
                }

                fileStamps[sourcePath] = stamp;
            }

            if (!TryGetCachedPage(sourcePath, pageModel.SourcePageIndex, stamp.Length, stamp.LastWriteTicks, out _))
            {
                if (!missingByFile.TryGetValue(sourcePath, out var set))
                {
                    set = [];
                    missingByFile[sourcePath] = set;
                }

                set.Add(pageModel.SourcePageIndex);
            }
        }

        foreach (var (sourcePath, missingPageIndices) in missingByFile)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await ExtractPagesBatchAsync(sourcePath, missingPageIndices, cancellationToken).ConfigureAwait(false);
        }

        for (var pageIndex = 0; pageIndex < pages.Count; pageIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var pageModel = pages[pageIndex];
            if (pageModel.IsBlankPage || string.IsNullOrWhiteSpace(pageModel.SourceFilePath))
            {
                continue;
            }

            if (!fileStamps.TryGetValue(pageModel.SourceFilePath, out var stamp))
            {
                continue;
            }

            if (!TryGetCachedPage(
                    pageModel.SourceFilePath,
                    pageModel.SourcePageIndex,
                    stamp.Length,
                    stamp.LastWriteTicks,
                    out var textPage))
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

        var textPage = await GetOrExtractPageAsync(page.SourceFilePath, page.SourcePageIndex, cancellationToken)
            .ConfigureAwait(false);
        return textPage?.Text ?? string.Empty;
    }

    public async Task<PdfTextPage?> GetTextPageAsync(PdfPageModel page, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (page.IsBlankPage || string.IsNullOrWhiteSpace(page.SourceFilePath))
        {
            return null;
        }

        return await GetOrExtractPageAsync(page.SourceFilePath, page.SourcePageIndex, cancellationToken)
            .ConfigureAwait(false);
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

        var textPage = await GetOrExtractPageAsync(page.SourceFilePath, page.SourcePageIndex, cancellationToken)
            .ConfigureAwait(false);
        if (textPage is null)
        {
            return string.Empty;
        }

        return PdfTextSearchHelper.ExtractTextInRegion(textPage, visualRegion, page.RotationDegrees);
    }

    public void InvalidateFile(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return;
        }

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

        _extractLock.Dispose();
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

        if (TryGetCachedPage(filePath, sourcePageIndex, stamp.Length, stamp.LastWriteTicks, out var cached))
        {
            return cached;
        }

        await ExtractPagesBatchAsync(filePath, [sourcePageIndex], cancellationToken).ConfigureAwait(false);
        return TryGetCachedPage(filePath, sourcePageIndex, stamp.Length, stamp.LastWriteTicks, out var extracted)
            ? extracted
            : null;
    }

    private async Task ExtractPagesBatchAsync(
        string filePath,
        IEnumerable<int> pageIndices,
        CancellationToken cancellationToken)
    {
        if (!TryGetFileStamp(filePath, out var stamp))
        {
            return;
        }

        await _extractLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var toExtract = new List<int>();
            foreach (var pageIndex in pageIndices)
            {
                if (pageIndex >= 0
                    && !TryGetCachedPage(filePath, pageIndex, stamp.Length, stamp.LastWriteTicks, out _))
                {
                    toExtract.Add(pageIndex);
                }
            }

            if (toExtract.Count == 0)
            {
                return;
            }

            var extractedPages = await Task.Run(
                () => ExtractSpecificPages(filePath, toExtract, cancellationToken),
                cancellationToken).ConfigureAwait(false);

            if (!TryGetFileStamp(filePath, out var latestStamp))
            {
                latestStamp = stamp;
            }

            lock (_cacheLock)
            {
                foreach (var textPage in extractedPages)
                {
                    AddOrUpdateCacheLocked(
                        new PageCacheKey(filePath, textPage.PageIndex),
                        latestStamp.Length,
                        latestStamp.LastWriteTicks,
                        textPage);
                }
            }
        }
        finally
        {
            _extractLock.Release();
        }
    }

    private List<PdfTextPage> ExtractSpecificPages(
        string filePath,
        List<int> pageIndices,
        CancellationToken cancellationToken)
    {
        var results = new List<PdfTextPage>(pageIndices.Count);
        try
        {
            var password = _passwordStore?.GetPassword(filePath);
            using var pdf = string.IsNullOrEmpty(password)
                ? PdfDocument.Open(filePath)
                : PdfDocument.Open(filePath, new ParsingOptions { Password = password });

            foreach (var pageIndex in pageIndices)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var pageNumber = pageIndex + 1;
                if (pageNumber < 1 || pageNumber > pdf.NumberOfPages)
                {
                    continue;
                }

                var page = pdf.GetPage(pageNumber);
                results.Add(ExtractPage(page, pageIndex));
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "擷取 PDF 文字層失敗：{FilePath}", filePath);
        }

        return results;
    }

    private static PdfTextPage ExtractPage(Page page, int pageIndex)
    {
        var width = page.Width > 0 ? page.Width : 595.0;
        var height = page.Height > 0 ? page.Height : 842.0;
        var letters = page.Letters;
        var textBuilder = new StringBuilder(letters.Count);
        var characters = new List<PdfTextCharacter>(letters.Count);

        foreach (var letter in letters)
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
            var rx = (float)Math.Min(left, right);
            var ry = (float)Math.Min(top, bottom);
            var rw = (float)Math.Abs(right - left);
            var rh = (float)Math.Abs(bottom - top);

            foreach (var character in value)
            {
                textBuilder.Append(character);
                characters.Add(new PdfTextCharacter(character, rx, ry, rw, rh));
            }
        }

        return new PdfTextPage
        {
            PageIndex = pageIndex,
            Text = textBuilder.ToString(),
            Characters = [.. characters]
        };
    }

    private bool TryGetCachedPage(
        string filePath,
        int pageIndex,
        long length,
        long lastWriteTicks,
        out PdfTextPage page)
    {
        var key = new PageCacheKey(filePath, pageIndex);
        lock (_cacheLock)
        {
            if (_pageCache.TryGetValue(key, out var entry)
                && entry.Length == length
                && entry.LastWriteTicks == lastWriteTicks)
            {
                _lruOrder.Remove(entry.Node);
                _lruOrder.AddFirst(entry.Node);
                page = entry.Page;
                return true;
            }
        }

        page = null!;
        return false;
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
