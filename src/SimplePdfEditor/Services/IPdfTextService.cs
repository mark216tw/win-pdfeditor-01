using Com.Mark.SimplePdfEditor.Models;

namespace Com.Mark.SimplePdfEditor.Services;

public interface IPdfTextService
{
    Task<IReadOnlyList<PdfSearchMatch>> SearchAsync(
        IReadOnlyList<PdfPageModel> pages,
        string query,
        CancellationToken cancellationToken = default);

    Task<string> GetPageTextAsync(PdfPageModel page, CancellationToken cancellationToken = default);

    void InvalidateFile(string filePath);
}
