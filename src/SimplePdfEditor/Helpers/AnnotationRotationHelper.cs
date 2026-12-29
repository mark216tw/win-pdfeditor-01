using Com.Mark.SimplePdfEditor.Models;

namespace Com.Mark.SimplePdfEditor.Helpers;

/// <summary>頁面旋轉時同步換算標註座標，讓標註維持貼在原本的頁面內容上。</summary>
public static class AnnotationRotationHelper
{
    public static int Normalize(int degrees) => ((degrees % 360) + 360) % 360;

    /// <summary>依順時針角度旋轉標準化矩形。</summary>
    public static NormalizedRect RotateRect(NormalizedRect rect, int deltaDegrees) =>
        Normalize(deltaDegrees) switch
        {
            90 => new NormalizedRect(1.0 - rect.Y - rect.Height, rect.X, rect.Height, rect.Width),
            180 => new NormalizedRect(1.0 - rect.X - rect.Width, 1.0 - rect.Y - rect.Height, rect.Width, rect.Height),
            270 => new NormalizedRect(rect.Y, 1.0 - rect.X - rect.Width, rect.Height, rect.Width),
            _ => rect
        };

    public static NormalizedPoint RotatePoint(NormalizedPoint point, int deltaDegrees) =>
        Normalize(deltaDegrees) switch
        {
            90 => new NormalizedPoint(1.0 - point.Y, point.X),
            180 => new NormalizedPoint(1.0 - point.X, 1.0 - point.Y),
            270 => new NormalizedPoint(point.Y, 1.0 - point.X),
            _ => point
        };

    public static void Rotate(PageAnnotation annotation, int deltaDegrees)
    {
        ArgumentNullException.ThrowIfNull(annotation);
        var delta = Normalize(deltaDegrees);

        // 浮水印是相對於畫面的版面配置，旋轉頁面後仍維持在原本的畫面位置。
        if (delta == 0 || annotation.Kind == AnnotationKind.Watermark)
        {
            return;
        }

        var rotated = RotateRect(
            new NormalizedRect(
                annotation.NormalizedX,
                annotation.NormalizedY,
                annotation.NormalizedWidth,
                annotation.NormalizedHeight),
            delta);
        annotation.NormalizedX = rotated.X;
        annotation.NormalizedY = rotated.Y;
        annotation.NormalizedWidth = rotated.Width;
        annotation.NormalizedHeight = rotated.Height;
        annotation.ContentRotation = Normalize(annotation.ContentRotation + delta);

        for (var i = 0; i < annotation.StrokePoints.Count; i++)
        {
            annotation.StrokePoints[i] = RotatePoint(annotation.StrokePoints[i], delta);
        }
    }
}
