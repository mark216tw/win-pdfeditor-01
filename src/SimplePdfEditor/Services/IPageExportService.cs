using Com.Mark.SimplePdfEditor.Models;

namespace Com.Mark.SimplePdfEditor.Services;

public interface IPageExportService
{
    Task ExportPageImageAsync(
        Models.PdfPageModel page,
        string outputPath,
        bool asJpeg,
        uint widthPixels = 1800,
        CancellationToken cancellationToken = default);

    Task<string> CreatePrintPdfAsync(
        IReadOnlyList<Models.PdfPageModel> pages,
        CancellationToken cancellationToken = default);

    Task PrintAsync(
        IReadOnlyList<Models.PdfPageModel> pages,
        CancellationToken cancellationToken = default,
        IProgress<OperationProgress>? progress = null);

    Task<IReadOnlyList<byte[]>> RenderPrintPagesAsync(
        IReadOnlyList<Models.PdfPageModel> pages,
        uint widthPixels = 1600,
        CancellationToken cancellationToken = default,
        IProgress<OperationProgress>? progress = null);

    void CleanupStaleTempDirectories();

    /// <summary>
    /// 安全塗黑匯出：每一頁連同標註轉成影像後組成新 PDF，遮罩與馬賽克下方的原始內容不會保留。
    /// </summary>
    Task ExportRedactedPdfAsync(
        IReadOnlyList<PdfPageModel> pages,
        string outputPath,
        CancellationToken cancellationToken = default,
        IProgress<OperationProgress>? progress = null);
}
