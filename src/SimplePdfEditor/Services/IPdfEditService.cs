using Com.Mark.SimplePdfEditor.Models;

namespace Com.Mark.SimplePdfEditor.Services;

public interface IPdfEditService
{
    Task<IReadOnlyList<PdfPageModel>> LoadPagesAsync(string filePath, CancellationToken cancellationToken = default);

    Task SaveDocumentAsync(
        IReadOnlyList<PdfPageModel> pages,
        string outputPath,
        CancellationToken cancellationToken = default,
        bool flattenAnnotations = true);

    Task MergeFilesAsync(
        IReadOnlyList<string> inputFilePaths,
        string outputPath,
        CancellationToken cancellationToken = default);

    Task ExportSinglePageAsync(
        PdfPageModel pageModel,
        string outputPath,
        CancellationToken cancellationToken = default);
}
