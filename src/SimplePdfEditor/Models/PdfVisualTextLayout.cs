namespace Com.Mark.SimplePdfEditor.Models;

public sealed class PdfVisualTextLayout
{
    internal readonly record struct VisualChar(
        char Value,
        int LineIndex,
        double X,
        double Y,
        double Width,
        double Height);

    internal readonly record struct VisualLine(
        double CleanTop,
        double CleanBottom,
        double MedianHeight,
        double MedianWidth);

    internal VisualChar[] Characters { get; }

    internal VisualLine[] Lines { get; }

    public int CharacterCount => Characters.Length;

    internal PdfVisualTextLayout(VisualChar[] characters, VisualLine[] lines)
    {
        Characters = characters;
        Lines = lines;
    }

    public static PdfVisualTextLayout Empty { get; } = new([], []);
}
