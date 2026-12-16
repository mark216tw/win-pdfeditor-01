using Com.Mark.SimplePdfEditor.Helpers;
using Com.Mark.SimplePdfEditor.Models;
using Com.Mark.SimplePdfEditor.Services;
using Com.Mark.SimplePdfEditor.ViewModels;
using Microsoft.Extensions.Logging.Abstractions;

namespace Com.Mark.SimplePdfEditor.Tests;

public sealed class EditorEnhancementTests
{
    [Fact]
    public void ColorPalette_ContainsTwentyUniqueValidColors()
    {
        Assert.Equal(20, ColorPalette.All.Count);
        Assert.Equal(20, ColorPalette.All.Select(c => c.Hex).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(ColorPalette.All, c =>
        {
            var (a, _, _, _) = ColorHexHelper.ParseArgb(c.Hex);
            Assert.Equal(255, a);
            Assert.Matches("^#[0-9A-F]{8}$", c.Hex);
        });
        Assert.Equal("#FFD32F2F", ColorPalette.Find("#ffd32f2f")?.Hex);
    }

    [Theory]
    [InlineData(EditorToolMode.Text, AnnotationStyleFeatures.Color | AnnotationStyleFeatures.Font | AnnotationStyleFeatures.Bold)]
    [InlineData(EditorToolMode.Highlight, AnnotationStyleFeatures.Color)]
    [InlineData(EditorToolMode.Ink, AnnotationStyleFeatures.Color | AnnotationStyleFeatures.Stroke)]
    [InlineData(EditorToolMode.Rectangle, AnnotationStyleFeatures.Color | AnnotationStyleFeatures.Stroke)]
    [InlineData(EditorToolMode.Ellipse, AnnotationStyleFeatures.Color | AnnotationStyleFeatures.Stroke)]
    [InlineData(EditorToolMode.Whiteout, AnnotationStyleFeatures.None)]
    [InlineData(EditorToolMode.Mosaic, AnnotationStyleFeatures.MosaicIntensity)]
    [InlineData(EditorToolMode.Browse, AnnotationStyleFeatures.None)]
    public void StyleResolver_ToolFeatures_MatchRelevantControls(EditorToolMode mode, AnnotationStyleFeatures expected)
    {
        Assert.Equal(expected, AnnotationStyleResolver.GetFeatures(mode));
        Assert.Equal(expected, AnnotationStyleResolver.Resolve(mode, null));
    }

    [Fact]
    public void StyleResolver_SelectedAnnotationOverridesActiveMode()
    {
        Assert.Equal(
            AnnotationStyleFeatures.Color,
            AnnotationStyleResolver.Resolve(EditorToolMode.Rectangle, AnnotationKind.Highlight));
        Assert.Equal(
            AnnotationStyleFeatures.None,
            AnnotationStyleResolver.Resolve(EditorToolMode.Text, AnnotationKind.Whiteout));
        Assert.Equal(
            AnnotationStyleFeatures.Color | AnnotationStyleFeatures.Stroke,
            AnnotationStyleResolver.Resolve(EditorToolMode.Browse, AnnotationKind.Rectangle));
        Assert.Equal(
            AnnotationStyleFeatures.MosaicIntensity,
            AnnotationStyleResolver.Resolve(EditorToolMode.Browse, AnnotationKind.Mosaic));
        Assert.Equal(
            AnnotationStyleFeatures.None,
            AnnotationStyleResolver.Resolve(EditorToolMode.Browse, AnnotationKind.Watermark));
        Assert.Equal(
            AnnotationStyleFeatures.None,
            AnnotationStyleResolver.Resolve(EditorToolMode.Text, AnnotationKind.Watermark));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void MosaicRegion_MapsVisualAndSourceRectsRoundTrip(int rotation)
    {
        const double x = 0.1;
        const double y = 0.2;
        const double width = 0.3;
        const double height = 0.25;

        var source = MosaicRegionHelper.ToSourceRect(x, y, width, height, rotation);
        var visual = MosaicRegionHelper.ToVisualRect(source.X, source.Y, source.Width, source.Height, rotation);

        Assert.InRange(Math.Abs(visual.X - x), 0, 1e-9);
        Assert.InRange(Math.Abs(visual.Y - y), 0, 1e-9);
        Assert.InRange(Math.Abs(visual.Width - width), 0, 1e-9);
        Assert.InRange(Math.Abs(visual.Height - height), 0, 1e-9);
    }

    [Fact]
    public void MosaicRegion_NinetyDegreesSwapsAxes()
    {
        var source = MosaicRegionHelper.ToSourceRect(0.1, 0.2, 0.3, 0.4, 90);

        Assert.Equal(0.2, source.X, 9);
        Assert.Equal(0.6, source.Y, 9);
        Assert.Equal(0.4, source.Width, 9);
        Assert.Equal(0.3, source.Height, 9);
    }

    [Fact]
    public void Mosaic_UniformImageStaysUniform()
    {
        const int width = 7;
        const int height = 5;
        var pixels = new byte[width * height * 4];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = 40;
            pixels[i + 1] = 120;
            pixels[i + 2] = 200;
            pixels[i + 3] = 255;
        }

        var mosaic = MosaicHelper.PixelateBgra(pixels, width, height, 3);

        for (var i = 0; i < mosaic.Length; i += 4)
        {
            Assert.Equal(40, mosaic[i]);
            Assert.Equal(120, mosaic[i + 1]);
            Assert.Equal(200, mosaic[i + 2]);
            Assert.Equal(255, mosaic[i + 3]);
        }
    }

    [Fact]
    public void Mosaic_RotateClockwiseBgra_RotatesAndSwapsDimensions()
    {
        var pixels = new byte[4 * 2 * 4];
        for (var y = 0; y < 2; y++)
        {
            for (var x = 0; x < 4; x++)
            {
                var offset = ((y * 4) + x) * 4;
                pixels[offset] = (byte)(x + (y * 10));
                pixels[offset + 3] = 255;
            }
        }

        var (rotated, width, height) = MosaicHelper.RotateClockwiseBgra(pixels, 4, 2, 90);

        Assert.Equal(2, width);
        Assert.Equal(4, height);
        Assert.Equal(10, rotated[0]);
        var topRight = ((0 * width) + 1) * 4;
        Assert.Equal(0, rotated[topRight]);
        var bottomLeft = ((3 * width) + 0) * 4;
        Assert.Equal(13, rotated[bottomLeft]);
    }

    [Fact]
    public void Mosaic_PixelatesBlocksWithAverageColor()
    {
        const int size = 6;
        const int blockSize = 2;
        var pixels = new byte[size * size * 4];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            pixels[i + 3] = 255;
        }

        pixels[0] = 0;
        pixels[4] = 200;
        pixels[size * 4] = 0;
        pixels[(size + 1) * 4] = 200;

        var mosaic = MosaicHelper.PixelateBgra(pixels, size, size, blockSize);

        Assert.Equal(100, mosaic[0]);
        Assert.Equal(100, mosaic[4]);
        Assert.Equal(100, mosaic[size * 4]);
        Assert.Equal(100, mosaic[(size + 1) * 4]);
        Assert.Equal(0, mosaic[(2 * size + 2) * 4]);
        Assert.Equal(255, mosaic[3]);
    }

    [Fact]
    public void ZoomFit_CalculatesFitWidthZoomWithinLimits()
    {
        Assert.Equal(1.0, ZoomFitHelper.CalculateFitWidthZoom(1024, 1000, 0.25, 4.0));
        Assert.Equal(0.5, ZoomFitHelper.CalculateFitWidthZoom(524, 1000, 0.25, 4.0));
        Assert.Equal(0.25, ZoomFitHelper.CalculateFitWidthZoom(100, 1000, 0.25, 4.0));
        Assert.Equal(4.0, ZoomFitHelper.CalculateFitWidthZoom(10000, 1000, 0.25, 4.0));
        Assert.Equal(1.0, ZoomFitHelper.CalculateFitWidthZoom(0, 1000, 0.25, 4.0));
    }

    [Fact]
    public void DocumentTab_MosaicAnnotation_CloneAndUndoRedoPreserveImageBytes()
    {
        var vm = new DocumentTabViewModel("sample.pdf", [new PdfPageModel()], 1.0);
        var patch = new byte[] { 1, 2, 3, 4, 5 };
        var annotation = new PageAnnotation
        {
            Kind = AnnotationKind.Mosaic,
            NormalizedX = 0.1,
            NormalizedY = 0.2,
            NormalizedWidth = 0.3,
            NormalizedHeight = 0.2,
            ImageBytes = patch
        };

        vm.AddAnnotationToPage(0, annotation);
        Assert.True(vm.IsDirty);
        Assert.Single(vm.SelectedPage!.Model.Annotations);
        Assert.Equal(patch, vm.SelectedPage!.Model.Annotations[0].ImageBytes);

        Assert.True(vm.Undo());
        Assert.Empty(vm.SelectedPage!.Model.Annotations);

        Assert.True(vm.Redo());
        var restored = Assert.Single(vm.SelectedPage!.Model.Annotations);
        Assert.Equal(AnnotationKind.Mosaic, restored.Kind);
        Assert.Equal(patch, restored.ImageBytes);
    }

    [Fact]
    public async Task PdfSharpEditService_SaveWithMosaicAnnotation_ProducesValidPdf()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "SimplePdfEditorTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            var service = new PdfSharpEditService(NullLogger<PdfSharpEditService>.Instance);
            var outputPath = Path.Combine(tempDir, "blur.pdf");
            var pngBytes = Convert.FromBase64String(
                "iVBORw0KGgoAAAANSUhEUgAAAAQAAAAECAYAAACp8Z5+AAAAAXNSR0IArs4c6QAAAARnQU1BAACxjwv8YQUAAAAJcEhZcwAADsMAAA7DAcdvqGQAAAASSURBVBhXYzhx4sR/ZMxAugAAFGU1cTWXb+kAAAAASUVORK5CYII=");
            var page = new PdfPageModel();
            page.Annotations.Add(new PageAnnotation
            {
                Kind = AnnotationKind.Mosaic,
                NormalizedX = 0.2,
                NormalizedY = 0.3,
                NormalizedWidth = 0.25,
                NormalizedHeight = 0.15,
                ImageBytes = pngBytes
            });
            var rotatedPage = new PdfPageModel { RotationDegrees = 90 };
            rotatedPage.Annotations.Add(new PageAnnotation
            {
                Kind = AnnotationKind.Mosaic,
                NormalizedX = 0.2,
                NormalizedY = 0.3,
                NormalizedWidth = 0.25,
                NormalizedHeight = 0.15,
                ImageBytes = pngBytes
            });

            await service.SaveDocumentAsync([page, rotatedPage], outputPath);
            var loaded = await service.LoadPagesAsync(outputPath);

            Assert.True(File.Exists(outputPath));
            Assert.Equal(2, loaded.Count);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }
}
