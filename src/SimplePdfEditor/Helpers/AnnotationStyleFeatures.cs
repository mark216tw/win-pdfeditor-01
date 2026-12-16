namespace Com.Mark.SimplePdfEditor.Helpers;

[Flags]
public enum AnnotationStyleFeatures
{
    None = 0,
    Color = 1,
    Font = 2,
    Bold = 4,
    Stroke = 8,
    MosaicIntensity = 16
}
