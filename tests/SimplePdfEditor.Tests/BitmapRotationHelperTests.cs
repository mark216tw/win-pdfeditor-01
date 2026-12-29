using Com.Mark.SimplePdfEditor.Helpers;
using Com.Mark.SimplePdfEditor.Models;
using Xunit;

namespace Com.Mark.SimplePdfEditor.Tests;

public sealed class BitmapRotationHelperTests
{
    // 3×2 影像，像素依序編號 1..6
    [Theory]
    [InlineData(90, 2, 3, new byte[] { 4, 1, 5, 2, 6, 3 })]
    [InlineData(180, 3, 2, new byte[] { 6, 5, 4, 3, 2, 1 })]
    [InlineData(270, 2, 3, new byte[] { 3, 6, 2, 5, 1, 4 })]
    [InlineData(-90, 2, 3, new byte[] { 3, 6, 2, 5, 1, 4 })]
    public void Rotate_MovesPixelsClockwise(int degrees, int width, int height, byte[] expected)
    {
        var pixels = new byte[6 * 4];
        for (var i = 0; i < 6; i++)
        {
            pixels[i * 4] = (byte)(i + 1);
        }

        var rotated = BitmapRotationHelper.Rotate(new RenderedPageBitmap(pixels, 3, 2), degrees);

        Assert.Equal(width, rotated.Width);
        Assert.Equal(height, rotated.Height);
        Assert.Equal(expected, Enumerable.Range(0, 6).Select(i => rotated.BgraPixels[i * 4]));
    }
}
