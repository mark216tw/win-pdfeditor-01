using Com.Mark.SimplePdfEditor.Models;

namespace Com.Mark.SimplePdfEditor.Helpers;

/// <summary>底線與刪除線在標註框內的位置。</summary>
public static class MarkupLineHelper
{
    public static double GetThickness(double boxHeight) => Math.Max(0.8, boxHeight * 0.07);

    public static double GetTop(AnnotationKind kind, double boxHeight) =>
        kind == AnnotationKind.Strikethrough
            ? (boxHeight - GetThickness(boxHeight)) / 2.0
            : boxHeight - GetThickness(boxHeight);
}
