using Com.Mark.SimplePdfEditor.Helpers;
using Com.Mark.SimplePdfEditor.Models;
using Xunit;

namespace Com.Mark.SimplePdfEditor.Tests;

public sealed class ScreenToneHelperTests
{
    [Fact]
    public void Darken_DeepensMidTonesAndKeepsSourceUntouched()
    {
        byte[] pixels = [0, 128, 255, 200];

        var result = ScreenToneHelper.Darken(new RenderedPageBitmap(pixels, 1, 1));

        Assert.Equal(new byte[] { 0, 97, 255, 200 }, result.BgraPixels);
        Assert.Equal(new byte[] { 0, 128, 255, 200 }, pixels);
    }
}
