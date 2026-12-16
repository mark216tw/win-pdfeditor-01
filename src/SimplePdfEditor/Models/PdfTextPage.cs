namespace Com.Mark.SimplePdfEditor.Models;

public sealed class PdfTextPage
{
    public int PageIndex { get; init; }

    public string Text { get; init; } = string.Empty;

    public PdfTextCharacter[] Characters { get; init; } = [];
}
