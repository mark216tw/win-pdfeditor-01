using Com.Mark.SimplePdfEditor.Helpers;
using Com.Mark.SimplePdfEditor.Models;
using Microsoft.Extensions.Logging;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace Com.Mark.SimplePdfEditor.Services;

public sealed class PdfOcrService : IPdfOcrService
{
    private static readonly NormalizedRect FullPageRect = new(0.0, 0.0, 1.0, 1.0);

    private readonly IPdfRenderService _renderService;
    private readonly IOcrEngine _ocrEngine;
    private readonly ILogger<PdfOcrService> _logger;

    public PdfOcrService(
        IPdfRenderService renderService,
        IOcrEngine ocrEngine,
        ILogger<PdfOcrService> logger)
    {
        _renderService = renderService;
        _ocrEngine = ocrEngine;
        _logger = logger;
    }

    public IReadOnlyList<OcrLanguageOption> GetAvailableLanguages() =>
        _ocrEngine.GetAvailableLanguages();

    public async Task<OcrRecognitionResult> RecognizeRegionAsync(
        PdfPageModel page,
        NormalizedRect visualRegion,
        string? languageTag = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (page.IsBlankPage || string.IsNullOrWhiteSpace(page.SourceFilePath))
        {
            return OcrRecognitionResult.Empty(languageTag: languageTag ?? string.Empty);
        }

        var sourceRect = MosaicRegionHelper.ToSourceRect(
            visualRegion.X,
            visualRegion.Y,
            visualRegion.Width,
            visualRegion.Height,
            page.RotationDegrees);
        if (sourceRect.Width <= 0.0005 || sourceRect.Height <= 0.0005)
        {
            return OcrRecognitionResult.Empty(languageTag: languageTag ?? string.Empty);
        }

        var renderWidth = OcrImageHelper.CalculateRenderWidth(
            sourceRect,
            page.BaseWidthPoints,
            page.BaseHeightPoints,
            _ocrEngine.MaxImageDimension);

        var bitmap = await RenderPageAsBgraAsync(
            page.SourceFilePath,
            page.SourcePageIndex,
            renderWidth,
            cancellationToken).ConfigureAwait(false);
        if (bitmap is null)
        {
            throw new InvalidOperationException("無法渲染 PDF 頁面以執行 OCR。");
        }

        cancellationToken.ThrowIfCancellationRequested();

        var (pixels, width, height) = await Task.Run(
            () => OcrImageHelper.CropAndOrientBgra(
                bitmap.BgraPixels,
                bitmap.Width,
                bitmap.Height,
                sourceRect,
                page.RotationDegrees),
            cancellationToken).ConfigureAwait(false);

        var result = await _ocrEngine.RecognizeBgraAsync(
            pixels,
            width,
            height,
            languageTag,
            cancellationToken).ConfigureAwait(false);

        _logger.LogDebug(
            "完成 OCR 辨識：影像 {Width}x{Height}，語言 {Language}，字元數 {Length}。",
            width,
            height,
            result.LanguageTag,
            result.Text.Length);

        return result;
    }

    public Task<OcrRecognitionResult> RecognizePageAsync(
        PdfPageModel page,
        string? languageTag = null,
        CancellationToken cancellationToken = default)
    {
        return RecognizeRegionAsync(page, FullPageRect, languageTag, cancellationToken);
    }

    public async Task<IReadOnlyList<OcrRecognitionResult>> RecognizeDocumentAsync(
        IReadOnlyList<PdfPageModel> pages,
        string? languageTag = null,
        IProgress<OcrProgressInfo>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pages);

        var results = new List<OcrRecognitionResult>(pages.Count);
        for (var i = 0; i < pages.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report(new OcrProgressInfo(i, pages.Count, i + 1));

            var pageResult = await RecognizePageAsync(pages[i], languageTag, cancellationToken)
                .ConfigureAwait(false);
            results.Add(new OcrRecognitionResult
            {
                Text = pageResult.Text,
                Lines = pageResult.Lines,
                LanguageTag = pageResult.LanguageTag,
                PageIndex = i
            });

            progress?.Report(new OcrProgressInfo(i + 1, pages.Count, i + 1));
        }

        return results;
    }

    private async Task<RenderedPageBitmap?> RenderPageAsBgraAsync(
        string filePath,
        int pageIndex,
        uint renderWidth,
        CancellationToken cancellationToken)
    {
        var bgra = await _renderService.RenderPageBgraAsync(
            filePath,
            pageIndex,
            renderWidth,
            cancellationToken).ConfigureAwait(false);
        if (bgra is not null)
        {
            return bgra;
        }

        var encodedBytes = await _renderService.RenderPageAsync(
            filePath,
            pageIndex,
            renderWidth,
            cancellationToken).ConfigureAwait(false);
        if (encodedBytes is null || encodedBytes.Length == 0)
        {
            return null;
        }

        return await DecodeToBgraAsync(encodedBytes, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<RenderedPageBitmap> DecodeToBgraAsync(
        byte[] encodedBytes,
        CancellationToken cancellationToken)
    {
        using var stream = new InMemoryRandomAccessStream();
        using (var writer = new DataWriter(stream.GetOutputStreamAt(0)))
        {
            writer.WriteBytes(encodedBytes);
            await writer.StoreAsync().AsTask(cancellationToken).ConfigureAwait(false);
            writer.DetachStream();
        }

        stream.Seek(0);
        var decoder = await BitmapDecoder.CreateAsync(stream).AsTask(cancellationToken).ConfigureAwait(false);
        var provider = await decoder.GetPixelDataAsync(
            BitmapPixelFormat.Bgra8,
            BitmapAlphaMode.Premultiplied,
            new BitmapTransform(),
            ExifOrientationMode.IgnoreExifOrientation,
            ColorManagementMode.DoNotColorManage).AsTask(cancellationToken).ConfigureAwait(false);

        return new RenderedPageBitmap(
            provider.DetachPixelData(),
            (int)decoder.PixelWidth,
            (int)decoder.PixelHeight);
    }
}
