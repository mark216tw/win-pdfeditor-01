using Com.Mark.SimplePdfEditor.Models;

namespace Com.Mark.SimplePdfEditor.Services;

public interface IOcrEngine
{
    int MaxImageDimension { get; }

    IReadOnlyList<OcrLanguageOption> GetAvailableLanguages();

    Task<OcrRecognitionResult> RecognizeBgraAsync(
        byte[] bgraPixels,
        int width,
        int height,
        string? languageTag = null,
        CancellationToken cancellationToken = default);
}
