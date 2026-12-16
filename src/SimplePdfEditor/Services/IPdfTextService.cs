using Com.Mark.SimplePdfEditor.Helpers;
using Com.Mark.SimplePdfEditor.Models;

namespace Com.Mark.SimplePdfEditor.Services;

public interface IPdfTextService
{
    Task<IReadOnlyList<PdfSearchMatch>> SearchAsync(
        IReadOnlyList<PdfPageModel> pages,
        string query,
        CancellationToken cancellationToken = default);

    Task<string> GetPageTextAsync(PdfPageModel page, CancellationToken cancellationToken = default);

    Task<PdfTextPage?> GetTextPageAsync(PdfPageModel page, CancellationToken cancellationToken = default);

    Task<string> GetTextInRegionAsync(
        PdfPageModel page,
        NormalizedRect visualRegion,
        CancellationToken cancellationToken = default);

    void InvalidateFile(string filePath);
}
