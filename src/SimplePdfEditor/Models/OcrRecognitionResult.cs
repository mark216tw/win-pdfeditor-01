namespace Com.Mark.SimplePdfEditor.Models;

public sealed class OcrRecognitionResult
{
    public string Text { get; init; } = string.Empty;

    public IReadOnlyList<OcrTextLine> Lines { get; init; } = [];

    public string LanguageTag { get; init; } = string.Empty;

    public int PageIndex { get; init; } = -1;

    public bool IsEmpty => string.IsNullOrWhiteSpace(Text);

    public static OcrRecognitionResult Empty(int pageIndex = -1, string languageTag = "") =>
        new()
        {
            Text = string.Empty,
            Lines = [],
            LanguageTag = languageTag,
            PageIndex = pageIndex
        };
}
