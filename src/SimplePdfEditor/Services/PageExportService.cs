using System.Diagnostics;
using System.Runtime.InteropServices.WindowsRuntime;
using Com.Mark.SimplePdfEditor.Models;
using Microsoft.Extensions.Logging;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace Com.Mark.SimplePdfEditor.Services;

public sealed class PageExportService : IPageExportService
{
    private readonly IPdfEditService _pdfEditService;
    private readonly IPdfRenderService _pdfRenderService;
    private readonly ILogger<PageExportService> _logger;
    private readonly IPdfPasswordStore? _passwordStore;

    public PageExportService(
        IPdfEditService pdfEditService,
        IPdfRenderService pdfRenderService,
        ILogger<PageExportService> logger,
        IPdfPasswordStore? passwordStore = null)
    {
        _passwordStore = passwordStore;
        _pdfEditService = pdfEditService;
        _pdfRenderService = pdfRenderService;
        _logger = logger;
    }

    public async Task ExportPageImageAsync(
        PdfPageModel page,
        string outputPath,
        bool asJpeg,
        uint widthPixels = 1800,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (string.IsNullOrWhiteSpace(outputPath))
        {
            throw new ArgumentException("必須指定輸出檔案路徑。", nameof(outputPath));
        }

        var tempDir = CreateTempDirectory();
        var tempPdf = Path.Combine(tempDir, "page.pdf");
        try
        {
            await _pdfEditService.SaveDocumentAsync(
                [page],
                tempPdf,
                cancellationToken,
                flattenAnnotations: true).ConfigureAwait(false);

            var pngBytes = await _pdfRenderService.RenderPageAsync(
                tempPdf,
                0,
                widthPixels,
                cancellationToken).ConfigureAwait(false);
            if (pngBytes is null || pngBytes.Length == 0)
            {
                throw new InvalidOperationException("無法渲染頁面影像。");
            }

            var outputBytes = asJpeg
                ? await ConvertPngToJpegAsync(pngBytes, cancellationToken).ConfigureAwait(false)
                : pngBytes;

            var directory = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            // 開始寫入後不接受取消，避免留下不完整的檔案
            cancellationToken.ThrowIfCancellationRequested();
            await File.WriteAllBytesAsync(outputPath, outputBytes, CancellationToken.None).ConfigureAwait(false);
        }
        finally
        {
            _pdfRenderService.InvalidateFile(tempPdf);
            TryDeleteDirectory(tempDir);
        }
    }

    public async Task ExportRedactedPdfAsync(
        IReadOnlyList<PdfPageModel> pages,
        string outputPath,
        CancellationToken cancellationToken = default,
        IProgress<OperationProgress>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(pages);
        if (pages.Count == 0 || string.IsNullOrWhiteSpace(outputPath))
        {
            throw new InvalidOperationException("沒有可匯出的頁面。");
        }

        const double dotsPerInch = 200.0;
        var tempDir = CreateTempDirectory();
        var tempPdf = Path.Combine(tempDir, "redact.pdf");
        try
        {
            await _pdfEditService.SaveDocumentAsync(
                pages,
                tempPdf,
                cancellationToken,
                flattenAnnotations: true).ConfigureAwait(false);
            var sizes = await _pdfEditService.LoadPagesAsync(tempPdf, cancellationToken).ConfigureAwait(false);

            var images = new List<ImagePdfPage>(sizes.Count);
            for (var i = 0; i < sizes.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                progress?.Report(new OperationProgress(i, sizes.Count));
                var width = sizes[i].BaseWidthPoints;
                var pixels = (uint)Math.Clamp(Math.Round(width * dotsPerInch / 72.0), 800.0, 3600.0);
                var png = await _pdfRenderService.RenderPageAsync(tempPdf, i, pixels, cancellationToken)
                    .ConfigureAwait(false);
                if (png is null || png.Length == 0)
                {
                    // 缺任何一頁都不可輸出
                    throw new InvalidOperationException($"無法渲染第 {i + 1} 頁。");
                }

                var jpeg = await ConvertPngToJpegAsync(png, cancellationToken).ConfigureAwait(false);
                images.Add(new ImagePdfPage(jpeg, width, sizes[i].BaseHeightPoints));
            }

            var password = pages
                .Where(p => !p.IsBlankPage)
                .Select(p => _passwordStore?.GetPassword(p.SourceFilePath!))
                .FirstOrDefault(p => !string.IsNullOrEmpty(p));
            progress?.Report(new OperationProgress(sizes.Count, sizes.Count));
            await _pdfEditService.SaveImagePagesAsync(images, outputPath, password, cancellationToken)
                .ConfigureAwait(false);
        }
        finally
        {
            _pdfRenderService.InvalidateFile(tempPdf);
            _passwordStore?.RemovePassword(tempPdf);
            TryDeleteDirectory(tempDir);
        }
    }

    public async Task<string> CreatePrintPdfAsync(
        IReadOnlyList<PdfPageModel> pages,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pages);
        if (pages.Count == 0)
        {
            throw new InvalidOperationException("沒有可列印的頁面。");
        }

        var tempDir = CreateTempDirectory();
        var tempPdf = Path.Combine(tempDir, "print.pdf");
        await _pdfEditService.SaveDocumentAsync(
            pages,
            tempPdf,
            cancellationToken,
            flattenAnnotations: true).ConfigureAwait(false);
        return tempPdf;
    }

    public async Task PrintAsync(
        IReadOnlyList<PdfPageModel> pages,
        CancellationToken cancellationToken = default,
        IProgress<OperationProgress>? progress = null)
    {
        var tempPdf = await CreatePrintPdfAsync(pages, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            var startInfo = new ProcessStartInfo(tempPdf)
            {
                UseShellExecute = true,
                Verb = "print"
            };
            Process.Start(startInfo);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "啟動系統列印失敗：{PrintPdf}", tempPdf);
            throw new InvalidOperationException("無法啟動系統列印，請確認 Windows 已設定預設 PDF 檢視器。", ex);
        }
    }

    public async Task<IReadOnlyList<byte[]>> RenderPrintPagesAsync(
        IReadOnlyList<PdfPageModel> pages,
        uint widthPixels = 1600,
        CancellationToken cancellationToken = default,
        IProgress<OperationProgress>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(pages);
        if (pages.Count == 0)
        {
            throw new InvalidOperationException("沒有可列印的頁面。");
        }

        var tempDir = CreateTempDirectory();
        var tempPdf = Path.Combine(tempDir, "print.pdf");
        try
        {
            await _pdfEditService.SaveDocumentAsync(
                pages,
                tempPdf,
                cancellationToken,
                flattenAnnotations: true).ConfigureAwait(false);

            var rendered = new List<byte[]>(pages.Count);
            for (var i = 0; i < pages.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                progress?.Report(new OperationProgress(i, pages.Count));
                var pngBytes = await _pdfRenderService.RenderPageAsync(
                    tempPdf,
                    i,
                    widthPixels,
                    cancellationToken).ConfigureAwait(false);
                if (pngBytes is { Length: > 0 })
                {
                    rendered.Add(pngBytes);
                }
            }

            if (rendered.Count == 0)
            {
                throw new InvalidOperationException("無法產生列印頁面影像。");
            }

            return rendered;
        }
        finally
        {
            _pdfRenderService.InvalidateFile(tempPdf);
            TryDeleteDirectory(tempDir);
        }
    }

    public void CleanupStaleTempDirectories()
    {
        var root = Path.Combine(Path.GetTempPath(), "SimplePdfEditor");
        if (!Directory.Exists(root))
        {
            return;
        }

        foreach (var dir in Directory.EnumerateDirectories(root))
        {
            TryDeleteDirectory(dir);
        }
    }

    private static async Task<byte[]> ConvertPngToJpegAsync(byte[] pngBytes, CancellationToken cancellationToken)
    {
        using var inputStream = new InMemoryRandomAccessStream();
        using (var writer = new DataWriter(inputStream.GetOutputStreamAt(0)))
        {
            writer.WriteBytes(pngBytes);
            await writer.StoreAsync().AsTask(cancellationToken).ConfigureAwait(false);
            writer.DetachStream();
        }

        inputStream.Seek(0);
        var decoder = await BitmapDecoder.CreateAsync(inputStream).AsTask(cancellationToken).ConfigureAwait(false);
        using var softwareBitmap = await decoder.GetSoftwareBitmapAsync().AsTask(cancellationToken).ConfigureAwait(false);

        using var outputStream = new InMemoryRandomAccessStream();
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.JpegEncoderId, outputStream)
            .AsTask(cancellationToken)
            .ConfigureAwait(false);
        encoder.SetSoftwareBitmap(softwareBitmap);
        await encoder.FlushAsync().AsTask(cancellationToken).ConfigureAwait(false);

        outputStream.Seek(0);
        var buffer = new byte[outputStream.Size];
        await outputStream.ReadAsync(buffer.AsBuffer(), (uint)buffer.Length, InputStreamOptions.None)
            .AsTask(cancellationToken)
            .ConfigureAwait(false);
        return buffer;
    }

    private static string CreateTempDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), "SimplePdfEditor", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }

    private static void TryDeleteDirectory(string directory)
    {
        try
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
        catch
        {
            // 忽略暫存檔清理失敗（WinRT PDF 文件可能仍持有控制代碼）
        }
    }
}
