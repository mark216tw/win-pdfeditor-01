using Com.Mark.SimplePdfEditor.Models;

namespace Com.Mark.SimplePdfEditor.Services;

public interface IAnnotationStore
{
    string GetSidecarPath(string pdfPath);

    Task SaveAsync(string pdfPath, IReadOnlyList<PdfPageModel> pages, CancellationToken cancellationToken = default);

    Task<bool> ApplyToPagesAsync(string pdfPath, IReadOnlyList<PdfPageModel> pages, CancellationToken cancellationToken = default);

    void DeleteSidecar(string pdfPath);
}
