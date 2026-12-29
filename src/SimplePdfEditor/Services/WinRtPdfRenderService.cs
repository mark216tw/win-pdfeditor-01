using System.Collections.Concurrent;
using System.Runtime.InteropServices.WindowsRuntime;
using Com.Mark.SimplePdfEditor.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Windows.Data.Pdf;
using Windows.Storage;
using Windows.Storage.Streams;

namespace Com.Mark.SimplePdfEditor.Services;

public sealed class WinRtPdfRenderService : IPdfRenderService, IDisposable
{
    private const int MaxCachedDocuments = 8;

    private readonly ConcurrentDictionary<string, PdfDocument> _documentCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly LinkedList<string> _documentLruOrder = new();
    private readonly LinkedList<string> _lruOrder = new();
    private readonly Dictionary<string, (LinkedListNode<string> Node, byte[] Bytes)> _imageCache = new(StringComparer.Ordinal);
    private readonly object _cacheLock = new();
    private readonly SemaphoreSlim _loadSemaphore = new(1, 1);
    private readonly int _cacheCapacity;
    private readonly ILogger<WinRtPdfRenderService> _logger;
    private readonly IPdfPasswordStore? _passwordStore;
    private bool _disposed;

    public WinRtPdfRenderService(
        IOptions<AppOptions> options,
        ILogger<WinRtPdfRenderService> logger,
        IPdfPasswordStore? passwordStore = null)
    {
        _cacheCapacity = Math.Max(8, options.Value.RenderCacheCapacity);
        _logger = logger;
        _passwordStore = passwordStore;
    }

    public async Task<byte[]?> RenderPageAsync(
        string filePath,
        int pageIndex,
        uint targetWidthPixels,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(filePath) || pageIndex < 0)
        {
            return null;
        }

        var clampedWidth = Math.Clamp(targetWidthPixels, 80u, 3600u);
        var useImageCache = clampedWidth > 300u;
        var cacheKey = $"{filePath}|{pageIndex}|{clampedWidth}";

        if (useImageCache && TryGetCached(cacheKey, out var cachedBytes))
        {
            return cachedBytes;
        }

        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            var document = await GetOrLoadDocumentAsync(filePath, cancellationToken).ConfigureAwait(false);
            if (pageIndex >= document.PageCount)
            {
                return null;
            }

            cancellationToken.ThrowIfCancellationRequested();

            using var page = document.GetPage((uint)pageIndex);
            var aspectRatio = page.Size.Width > 0 ? page.Size.Height / page.Size.Width : 1.414;
            var targetHeight = (uint)Math.Max(1, Math.Round(clampedWidth * aspectRatio));

            using var stream = new InMemoryRandomAccessStream();
            var renderOptions = new PdfPageRenderOptions
            {
                DestinationWidth = clampedWidth,
                DestinationHeight = targetHeight
            };

            await page.RenderToStreamAsync(stream, renderOptions).AsTask(cancellationToken).ConfigureAwait(false);

            stream.Seek(0);
            var buffer = new byte[stream.Size];
            await stream.ReadAsync(buffer.AsBuffer(), (uint)buffer.Length, InputStreamOptions.None)
                .AsTask(cancellationToken)
                .ConfigureAwait(false);

            if (useImageCache)
            {
                AddToCache(cacheKey, buffer);
            }

            return buffer;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "渲染 PDF 頁面失敗：{FilePath} 第 {PageIndex} 頁。", filePath, pageIndex + 1);
            return null;
        }
    }

    public void InvalidateFile(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return;
        }

        _documentCache.TryRemove(filePath, out _);

        lock (_cacheLock)
        {
            var docNode = _documentLruOrder.Find(filePath);
            if (docNode is not null)
            {
                _documentLruOrder.Remove(docNode);
            }

            var prefix = $"{filePath}|";
            var keysToRemove = _imageCache.Keys
                .Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                .ToList();

            foreach (var key in keysToRemove)
            {
                if (_imageCache.Remove(key, out var entry))
                {
                    _lruOrder.Remove(entry.Node);
                }
            }
        }
    }

    private async Task<PdfDocument> GetOrLoadDocumentAsync(string filePath, CancellationToken cancellationToken)
    {
        if (_documentCache.TryGetValue(filePath, out var existing))
        {
            return existing;
        }

        await _loadSemaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_documentCache.TryGetValue(filePath, out existing))
            {
                return existing;
            }

            var storageFile = await StorageFile.GetFileFromPathAsync(filePath)
                .AsTask(cancellationToken)
                .ConfigureAwait(false);
            var password = _passwordStore?.GetPassword(filePath);
            var stripped = await Task.Run(
                () => AppAnnotationMarker.TryCreateStrippedCopy(filePath, password),
                cancellationToken).ConfigureAwait(false);
            PdfDocument loaded;
            if (stripped is not null)
            {
                var memory = new InMemoryRandomAccessStream();
                await memory.WriteAsync(stripped.AsBuffer()).AsTask(cancellationToken).ConfigureAwait(false);
                memory.Seek(0);
                loaded = await PdfDocument.LoadFromStreamAsync(memory)
                    .AsTask(cancellationToken)
                    .ConfigureAwait(false);
            }
            else
            {
                loaded = string.IsNullOrEmpty(password)
                    ? await PdfDocument.LoadFromFileAsync(storageFile)
                        .AsTask(cancellationToken)
                        .ConfigureAwait(false)
                    : await PdfDocument.LoadFromFileAsync(storageFile, password)
                        .AsTask(cancellationToken)
                        .ConfigureAwait(false);
            }

            _documentCache[filePath] = loaded;
            TouchDocumentLru(filePath);
            return loaded;
        }
        finally
        {
            _loadSemaphore.Release();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _documentCache.Clear();
        lock (_cacheLock)
        {
            _documentLruOrder.Clear();
            _imageCache.Clear();
            _lruOrder.Clear();
        }

        _loadSemaphore.Dispose();
    }

    private void TouchDocumentLru(string filePath)
    {
        lock (_cacheLock)
        {
            var existingNode = _documentLruOrder.Find(filePath);
            if (existingNode is not null)
            {
                _documentLruOrder.Remove(existingNode);
            }

            _documentLruOrder.AddFirst(filePath);
            while (_documentLruOrder.Count > MaxCachedDocuments && _documentLruOrder.Last is not null)
            {
                var oldestPath = _documentLruOrder.Last.Value;
                _documentLruOrder.RemoveLast();
                _documentCache.TryRemove(oldestPath, out _);
            }
        }
    }

    private bool TryGetCached(string key, out byte[] bytes)
    {
        lock (_cacheLock)
        {
            if (_imageCache.TryGetValue(key, out var entry))
            {
                _lruOrder.Remove(entry.Node);
                _lruOrder.AddFirst(entry.Node);
                bytes = entry.Bytes;
                return true;
            }
        }

        bytes = [];
        return false;
    }

    private void AddToCache(string key, byte[] bytes)
    {
        lock (_cacheLock)
        {
            if (_imageCache.TryGetValue(key, out var existing))
            {
                _lruOrder.Remove(existing.Node);
                _lruOrder.AddFirst(existing.Node);
                _imageCache[key] = (existing.Node, bytes);
                return;
            }

            var node = _lruOrder.AddFirst(key);
            _imageCache[key] = (node, bytes);

            while (_imageCache.Count > _cacheCapacity && _lruOrder.Last is not null)
            {
                var oldestKey = _lruOrder.Last.Value;
                _lruOrder.RemoveLast();
                _imageCache.Remove(oldestKey);
            }
        }
    }
}
