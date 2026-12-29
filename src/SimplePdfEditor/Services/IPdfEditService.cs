using Com.Mark.SimplePdfEditor.Models;

namespace Com.Mark.SimplePdfEditor.Services;

public interface IPdfEditService
{
    Task<IReadOnlyList<PdfPageModel>> LoadPagesAsync(string filePath, CancellationToken cancellationToken = default);

    Task<PdfSaveResult> SaveDocumentAsync(
        IReadOnlyList<PdfPageModel> pages,
        string outputPath,
        CancellationToken cancellationToken = default,
        bool flattenAnnotations = true,
        IProgress<OperationProgress>? progress = null);

    /// <summary>建立每頁都只有一張影像的 PDF，原文件的任何內容都不會帶入。</summary>
    Task SaveImagePagesAsync(
        IReadOnlyList<ImagePdfPage> pages,
        string outputPath,
        string? password = null,
        CancellationToken cancellationToken = default);

    Task MergeFilesAsync(
        IReadOnlyList<string> inputFilePaths,
        string outputPath,
        CancellationToken cancellationToken = default,
        IProgress<OperationProgress>? progress = null);

    Task ExportSinglePageAsync(
        PdfPageModel pageModel,
        string outputPath,
        CancellationToken cancellationToken = default);
}
