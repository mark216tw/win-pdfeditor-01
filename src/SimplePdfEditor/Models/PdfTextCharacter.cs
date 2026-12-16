using Com.Mark.SimplePdfEditor.Helpers;

namespace Com.Mark.SimplePdfEditor.Models;

public readonly record struct PdfTextCharacter(
    char Value,
    float X,
    float Y,
    float Width,
    float Height)
{
    public NormalizedRect Bounds => new(X, Y, Width, Height);
}
