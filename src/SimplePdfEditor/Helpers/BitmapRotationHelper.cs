using System.Runtime.InteropServices;
using Com.Mark.SimplePdfEditor.Models;

namespace Com.Mark.SimplePdfEditor.Helpers;

public static class BitmapRotationHelper
{
    /// <summary>將 BGRA 像素依順時針 90／180／270 度旋轉；逐像素搬移，不做任何重新取樣。</summary>
    public static RenderedPageBitmap Rotate(RenderedPageBitmap bitmap, int degrees)
    {
        var rotation = ((degrees % 360) + 360) % 360;
        if (rotation is not (90 or 180 or 270))
        {
            return bitmap;
        }

        var width = bitmap.Width;
        var height = bitmap.Height;
        var targetWidth = rotation == 180 ? width : height;
        var targetHeight = rotation == 180 ? height : width;
        var targetBytes = new byte[width * height * 4];
        var source = MemoryMarshal.Cast<byte, uint>(bitmap.BgraPixels.AsSpan(0, targetBytes.Length));
        var target = MemoryMarshal.Cast<byte, uint>(targetBytes.AsSpan());

        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var (targetX, targetY) = rotation switch
                {
                    90 => (height - 1 - y, x),
                    180 => (width - 1 - x, height - 1 - y),
                    _ => (y, width - 1 - x),
                };
                target[(targetY * targetWidth) + targetX] = source[(y * width) + x];
            }
        }

        return new RenderedPageBitmap(targetBytes, targetWidth, targetHeight);
    }
}
