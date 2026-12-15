using Com.Mark.SimplePdfEditor.Helpers;

namespace Com.Mark.SimplePdfEditor.Tests;

public sealed class AnnotationLayoutHelperTests
{
    [Theory]
    [InlineData(14, 100, 50, 200, 100, 28)]
    [InlineData(14, 100, 50, 200, 50, 14)]
    [InlineData(14, 100, 50, 50, 50, 8)]
    [InlineData(14, 100, 50, 1000, 1000, 72)]
    public void ScaleFontSizeForBounds_UsesSmallerDimensionRatioAndClamps(
        double baseFontSize,
        double baseWidth,
        double baseHeight,
        double newWidth,
        double newHeight,
        double expected)
    {
        var result = AnnotationLayoutHelper.ScaleFontSizeForBounds(
            baseFontSize,
            baseWidth,
            baseHeight,
            newWidth,
            newHeight);

        Assert.Equal(expected, result, 3);
    }

    [Fact]
    public void CalculateCenteredImageBounds_PreservesAspectRatioAndCenters()
    {
        var landscape = AnnotationLayoutHelper.CalculateCenteredImageBounds(400, 200, 600, 800);

        Assert.Equal(0.30, landscape.Width, 4);
        Assert.Equal(0.1125, landscape.Height, 4);
        Assert.Equal(0.35, landscape.X, 4);
        Assert.Equal(0.44375, landscape.Y, 4);
        Assert.Equal(400.0 / 200.0, landscape.Width * 600 / (landscape.Height * 800), 4);

        var portrait = AnnotationLayoutHelper.CalculateCenteredImageBounds(200, 800, 600, 800);

        Assert.Equal(0.55, portrait.Height, 4);
        Assert.InRange(portrait.Width, 0.05, 0.80);
        Assert.Equal(0.225, portrait.Y, 4);
        Assert.Equal(1.0 - portrait.Width - portrait.X, portrait.X, 4);
        Assert.Equal(200.0 / 800.0, portrait.Width * 600 / (portrait.Height * 800), 4);

        var panorama = AnnotationLayoutHelper.CalculateCenteredImageBounds(2000, 100, 600, 800);

        Assert.Equal(0.30, panorama.Width, 4);
        Assert.Equal(2000.0 / 100.0, panorama.Width * 600 / (panorama.Height * 800), 4);
    }

    [Fact]
    public void CalculateFontSizeToFitBounds_FillsBothDimensionsWithoutOverflow()
    {
        var fontSize = AnnotationLayoutHelper.CalculateFontSizeToFitBounds(
            "測試文字",
            200,
            40,
            AnnotationLayoutHelper.MinFontSize,
            AnnotationLayoutHelper.MaxFontSize);

        Assert.True(fontSize > 20);
        var requiredHeight = AnnotationLayoutHelper.CalculateRequiredHeight("測試文字", 200, fontSize);
        Assert.True(requiredHeight <= 40.01);
    }

    [Fact]
    public void CalculateFontSizeToFitBounds_WrapsLongerTextAndShrinksToFit()
    {
        var narrow = AnnotationLayoutHelper.CalculateFontSizeToFitBounds(
            "測試文字測試文字",
            60,
            80,
            8,
            72);
        var wide = AnnotationLayoutHelper.CalculateFontSizeToFitBounds(
            "測試文字測試文字",
            400,
            80,
            8,
            72);

        Assert.True(narrow <= wide);
        Assert.True(narrow >= 8);
        Assert.True(wide <= 72);
    }

    [Fact]
    public void CalculateRequiredHeight_CountsWrappedLinesAndBoldWidth()
    {
        var singleLine = AnnotationLayoutHelper.CalculateRequiredHeight("測試", 200, 20);
        var wrapped = AnnotationLayoutHelper.CalculateRequiredHeight("測試測試測試", 50, 20);
        var bold = AnnotationLayoutHelper.CalculateRequiredHeight("ABCDEFGHIJ", 100, 20, isBold: true);

        Assert.Equal((20 * AnnotationLayoutHelper.TextLineHeightFactor) + AnnotationLayoutHelper.TextContentInset, singleLine, 3);
        Assert.True(wrapped > singleLine);
        Assert.True(bold > singleLine);
    }

    [Fact]
    public void CalculateCenteredImageBounds_InvalidImageFallsBackToCenteredDefault()
    {
        var bounds = AnnotationLayoutHelper.CalculateCenteredImageBounds(0, 0, 595, 842);

        Assert.Equal(0.26, bounds.Width, 4);
        Assert.Equal(0.16, bounds.Height, 4);
        Assert.Equal(0.37, bounds.X, 4);
        Assert.Equal(0.42, bounds.Y, 4);
    }
}
