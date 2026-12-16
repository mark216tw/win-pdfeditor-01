using Com.Mark.SimplePdfEditor.Helpers;
using Com.Mark.SimplePdfEditor.Models;

namespace Com.Mark.SimplePdfEditor.Services;

public interface IPdfOcrService
{
    IReadOnlyList<OcrLanguageOption> GetAvailableLanguages();

    Task<OcrRecognitionResult> RecognizeRegionAsync(
        PdfPageModel page,
        NormalizedRect visualRegion,
        string? languageTag = null,
        CancellationToken cancellationToken = default);

    Task<OcrRecognitionResult> RecognizePageAsync(
        PdfPageModel page,
        string? languageTag = null,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<OcrRecognitionResult>> RecognizeDocumentAsync(
        IReadOnlyList<PdfPageModel> pages,
        string? languageTag = null,
        IProgress<OcrProgressInfo>? progress = null,
        CancellationToken cancellationToken = default);
}
