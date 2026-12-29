using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Com.Mark.SimplePdfEditor.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace Com.Mark.SimplePdfEditor.Services;

/// <summary>
/// 以原生 PDFium 實作高效能 PDF 渲染，支援零 PNG 編解碼的直接 BGRA 像素輸出；
/// 若環境無法載入 PDFium，自動無縫降級至 <see cref="WinRtPdfRenderService"/>。
/// </summary>
public sealed class PdfiumPdfRenderService : IPdfRenderService, IDisposable
{
    private readonly PdfiumLibrary _pdfium;
    private readonly WinRtPdfRenderService _fallback;
    private readonly LinkedList<string> _bgraLruOrder = new();
    private readonly Dictionary<string, (LinkedListNode<string> Node, RenderedPageBitmap Bitmap)> _bgraCache = new(StringComparer.Ordinal);
    private readonly object _cacheLock = new();
    private readonly int _cacheCapacity;
    private readonly ILogger<PdfiumPdfRenderService> _logger;
    private bool _disposed;

    public PdfiumPdfRenderService(
        PdfiumLibrary pdfium,
        WinRtPdfRenderService fallback,
        IOptions<AppOptions> options,
        ILogger<PdfiumPdfRenderService> logger)
    {
        _pdfium = pdfium;
        _fallback = fallback;
        _cacheCapacity = Math.Max(8, options.Value.RenderCacheCapacity);
        _logger = logger;
    }

    public async Task<RenderedPageBitmap?> RenderPageBgraAsync(
        string filePath,
        int pageIndex,
        uint targetWidthPixels,
        CancellationToken cancellationToken = default)
    {
        if (!_pdfium.IsAvailable || string.IsNullOrWhiteSpace(filePath) || pageIndex < 0)
        {
            return null;
        }

        var clampedWidth = Math.Clamp(targetWidthPixels, 80u, 3600u);
        var useCache = clampedWidth > 300u;
        var cacheKey = $"{filePath}|{pageIndex}|{clampedWidth}";

        if (useCache && TryGetCachedBgra(cacheKey, out var cached))
        {
            return cached;
        }

        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            var rendered = await Task.Run(
                () => RenderPageBgraInternal(filePath, pageIndex, (int)clampedWidth, cancellationToken),
                cancellationToken).ConfigureAwait(false);

            if (rendered is not null && useCache)
            {
                AddToBgraCache(cacheKey, rendered);
            }

            return rendered;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "PDFium 渲染失敗，將退回 WinRT 渲染：{FilePath} 第 {PageIndex} 頁。", filePath, pageIndex + 1);
            return null;
        }
    }

    public async Task<byte[]?> RenderPageAsync(
        string filePath,
        int pageIndex,
        uint targetWidthPixels,
        CancellationToken cancellationToken = default)
    {
        if (_pdfium.IsAvailable)
        {
            var bgra = await RenderPageBgraAsync(filePath, pageIndex, targetWidthPixels, cancellationToken)
                .ConfigureAwait(false);
            if (bgra is not null)
            {
                try
                {
                    return await EncodeBgraToPngAsync(bgra, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "PDFium BGRA 轉 PNG 失敗，退回 WinRT 渲染。");
                }
            }
        }

        return await _fallback.RenderPageAsync(filePath, pageIndex, targetWidthPixels, cancellationToken)
            .ConfigureAwait(false);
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
            var prefix = $"{filePath}|";
            var keysToRemove = _bgraCache.Keys
                .Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                .ToList();

            foreach (var key in keysToRemove)
            {
                if (_bgraCache.Remove(key, out var entry))
                {
                    _bgraLruOrder.Remove(entry.Node);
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
            _bgraCache.Clear();
            _bgraLruOrder.Clear();
        }
    }

    private RenderedPageBitmap? RenderPageBgraInternal(
        string filePath,
        int pageIndex,
        int targetWidth,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        lock (_pdfium.SyncLock)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var docHandle = _pdfium.GetOrOpenDocumentLocked(filePath);
            if (docHandle == 0)
            {
                return null;
            }

            var pageCount = PdfiumNative.FPDF_GetPageCount(docHandle);
            if (pageIndex < 0 || pageIndex >= pageCount)
            {
                return null;
            }

            var pageHandle = PdfiumNative.FPDF_LoadPage(docHandle, pageIndex);
            if (pageHandle == 0)
            {
                return null;
            }

            try
            {
                RemoveAppAnnotations(pageHandle);
                var pageWidth = PdfiumNative.FPDF_GetPageWidthF(pageHandle);
                var pageHeight = PdfiumNative.FPDF_GetPageHeightF(pageHandle);
                var aspectRatio = pageWidth > 0 ? pageHeight / pageWidth : 1.414f;
                var width = Math.Max(1, targetWidth);
                var height = Math.Max(1, (int)Math.Round(width * aspectRatio));
                var stride = width * 4;
                var pixels = new byte[stride * height];

                var pinned = GCHandle.Alloc(pixels, GCHandleType.Pinned);
                nint bitmap = 0;
                try
                {
                    bitmap = PdfiumNative.FPDFBitmap_CreateEx(
                        width,
                        height,
                        PdfiumNative.FPDFBitmap_BGRA,
                        pinned.AddrOfPinnedObject(),
                        stride);
                    if (bitmap == 0)
                    {
                        return null;
                    }

                    // 填滿不透明白底（0xFFFFFFFF）
                    PdfiumNative.FPDFBitmap_FillRect(bitmap, 0, 0, width, height, 0xFFFFFFFF);
                    PdfiumNative.FPDF_RenderPageBitmap(
                        bitmap,
                        pageHandle,
                        0,
                        0,
                        width,
                        height,
                        0,
                        PdfiumNative.FPDF_ANNOT);

                    return new RenderedPageBitmap(pixels, width, height);
                }
                finally
                {
                    if (bitmap != 0)
                    {
                        PdfiumNative.FPDFBitmap_Destroy(bitmap);
                    }

                    if (pinned.IsAllocated)
                    {
                        pinned.Free();
                    }
                }
            }
            finally
            {
                PdfiumNative.FPDF_ClosePage(pageHandle);
            }
        }
    }

    /// <summary>
    /// 本程式寫入的標準註解由畫面上的標註層顯示，渲染前自記憶體中的頁面移除以免重複（不會寫回檔案）。
    /// </summary>
    private static void RemoveAppAnnotations(nint page)
    {
        for (var i = PdfiumNative.FPDFPage_GetAnnotCount(page) - 1; i >= 0; i--)
        {
            var annot = PdfiumNative.FPDFPage_GetAnnot(page, i);
            if (annot == 0)
            {
                continue;
            }

            var isAppAnnotation = PdfiumNative.FPDFAnnot_HasKey(annot, AppAnnotationMarker.KeyName);
            PdfiumNative.FPDFPage_CloseAnnot(annot);
            if (isAppAnnotation)
            {
                PdfiumNative.FPDFPage_RemoveAnnot(page, i);
            }
        }
    }

    private static async Task<byte[]> EncodeBgraToPngAsync(
        RenderedPageBitmap bitmap,
        CancellationToken cancellationToken)
    {
        using var stream = new InMemoryRandomAccessStream();
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream)
            .AsTask(cancellationToken)
            .ConfigureAwait(false);
        encoder.SetPixelData(
            BitmapPixelFormat.Bgra8,
            BitmapAlphaMode.Premultiplied,
            (uint)bitmap.Width,
            (uint)bitmap.Height,
            96.0,
            96.0,
            bitmap.BgraPixels);
        await encoder.FlushAsync().AsTask(cancellationToken).ConfigureAwait(false);

        stream.Seek(0);
        var pngBytes = new byte[stream.Size];
        await stream.ReadAsync(pngBytes.AsBuffer(), (uint)pngBytes.Length, InputStreamOptions.None)
            .AsTask(cancellationToken)
            .ConfigureAwait(false);
        return pngBytes;
    }

    private bool TryGetCachedBgra(string key, out RenderedPageBitmap bitmap)
    {
        lock (_cacheLock)
        {
            if (_bgraCache.TryGetValue(key, out var entry))
            {
                _bgraLruOrder.Remove(entry.Node);
                _bgraLruOrder.AddFirst(entry.Node);
                bitmap = entry.Bitmap;
                return true;
            }
        }

        bitmap = null!;
        return false;
    }

    private void AddToBgraCache(string key, RenderedPageBitmap bitmap)
    {
        lock (_cacheLock)
        {
            if (_bgraCache.TryGetValue(key, out var existing))
            {
                _bgraLruOrder.Remove(existing.Node);
                _bgraLruOrder.AddFirst(existing.Node);
                _bgraCache[key] = (existing.Node, bitmap);
                return;
            }

            var node = _bgraLruOrder.AddFirst(key);
            _bgraCache[key] = (node, bitmap);

            while (_bgraCache.Count > _cacheCapacity && _bgraLruOrder.Last is not null)
            {
                var oldestKey = _bgraLruOrder.Last.Value;
                _bgraLruOrder.RemoveLast();
                _bgraCache.Remove(oldestKey);
            }
        }
    }
}
