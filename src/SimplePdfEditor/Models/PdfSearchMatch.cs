using Com.Mark.SimplePdfEditor.Helpers;

namespace Com.Mark.SimplePdfEditor.Models;

public sealed class PdfSearchMatch
{
    public int PageIndex { get; init; }

    public string Snippet { get; init; } = string.Empty;

    public IReadOnlyList<NormalizedRect> Rects { get; init; } = [];
}
