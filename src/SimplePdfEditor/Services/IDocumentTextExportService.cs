using Com.Mark.SimplePdfEditor.Models;

namespace Com.Mark.SimplePdfEditor.Services;

public interface IDocumentTextExportService
{
    Task<PreparedTextExport> PrepareAsync(
        IReadOnlyList<PdfPageModel> pages,
        IReadOnlyList<int> pageIndices,
        string? documentTitle,
        TextExportFormat format,
        CancellationToken cancellationToken = default,
        IProgress<OperationProgress>? progress = null);

    Task WriteAsync(
        PreparedTextExport prepared,
        string outputPath,
        CancellationToken cancellationToken = default);
}
