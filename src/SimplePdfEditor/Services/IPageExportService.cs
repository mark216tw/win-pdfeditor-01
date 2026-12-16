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
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<byte[]>> RenderPrintPagesAsync(
        IReadOnlyList<Models.PdfPageModel> pages,
        uint widthPixels = 1600,
        CancellationToken cancellationToken = default);

    void CleanupStaleTempDirectories();
}
