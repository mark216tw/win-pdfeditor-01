using Com.Mark.SimplePdfEditor.Models;

namespace Com.Mark.SimplePdfEditor.Helpers;

public static class AnnotationStyleResolver
{
    public static AnnotationStyleFeatures Resolve(EditorToolMode mode, AnnotationKind? selectedKind)
    {
        return selectedKind is { } kind ? GetFeatures(kind) : GetFeatures(mode);
    }

    public static AnnotationStyleFeatures GetFeatures(EditorToolMode mode)
    {
        return mode switch
        {
            EditorToolMode.Text => AnnotationStyleFeatures.Color | AnnotationStyleFeatures.Font | AnnotationStyleFeatures.Bold,
            EditorToolMode.Highlight => AnnotationStyleFeatures.Color,
            EditorToolMode.Ink => AnnotationStyleFeatures.Color | AnnotationStyleFeatures.Stroke,
            EditorToolMode.Rectangle or EditorToolMode.Ellipse => AnnotationStyleFeatures.Color | AnnotationStyleFeatures.Stroke,
            EditorToolMode.Mosaic => AnnotationStyleFeatures.MosaicIntensity,
            _ => AnnotationStyleFeatures.None
        };
    }

    public static AnnotationStyleFeatures GetFeatures(AnnotationKind kind)
    {
        return kind switch
        {
            AnnotationKind.Text => AnnotationStyleFeatures.Color | AnnotationStyleFeatures.Font | AnnotationStyleFeatures.Bold,
            AnnotationKind.Highlight or AnnotationKind.Underline or AnnotationKind.Strikethrough => AnnotationStyleFeatures.Color,
            AnnotationKind.Ink => AnnotationStyleFeatures.Color | AnnotationStyleFeatures.Stroke,
            AnnotationKind.Rectangle or AnnotationKind.Ellipse => AnnotationStyleFeatures.Color | AnnotationStyleFeatures.Stroke,
            AnnotationKind.Mosaic => AnnotationStyleFeatures.MosaicIntensity,
            AnnotationKind.Watermark => AnnotationStyleFeatures.None,
            _ => AnnotationStyleFeatures.None
        };
    }
}
