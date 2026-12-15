namespace Com.Mark.SimplePdfEditor.Models;

public sealed class PdfTextDocument
{
    public string FilePath { get; init; } = string.Empty;

    public IReadOnlyList<PdfTextPage> Pages { get; init; } = [];
}
