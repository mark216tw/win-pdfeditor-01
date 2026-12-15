using Com.Mark.SimplePdfEditor.Helpers;

namespace Com.Mark.SimplePdfEditor.Models;

public sealed class PdfTextCharacter
{
    public string Value { get; init; } = string.Empty;

    public NormalizedRect Bounds { get; init; }
}
