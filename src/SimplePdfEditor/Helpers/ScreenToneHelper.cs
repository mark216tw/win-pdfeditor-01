using Com.Mark.SimplePdfEditor.Models;

namespace Com.Mark.SimplePdfEditor.Helpers;

public static class ScreenToneHelper
{
    /// <summary>中度加深：讓小字細筆畫的淺灰反鋸齒更清楚；僅供螢幕顯示使用。</summary>
    private const double Gamma = 1.4;

    private static readonly byte[] ToneTable = Enumerable.Range(0, 256)
        .Select(value => (byte)Math.Round(255 * Math.Pow(value / 255.0, Gamma)))
        .ToArray();

    /// <summary>回傳加深後的新點陣圖；不修改來源，因為來源可能仍在渲染快取中。</summary>
    public static RenderedPageBitmap Darken(RenderedPageBitmap bitmap)
    {
        var source = bitmap.BgraPixels;
        var target = new byte[bitmap.Width * bitmap.Height * 4];
        for (var i = 0; i < target.Length; i += 4)
        {
            target[i] = ToneTable[source[i]];
            target[i + 1] = ToneTable[source[i + 1]];
            target[i + 2] = ToneTable[source[i + 2]];
            target[i + 3] = source[i + 3];
        }

        return new RenderedPageBitmap(target, bitmap.Width, bitmap.Height);
    }
}
