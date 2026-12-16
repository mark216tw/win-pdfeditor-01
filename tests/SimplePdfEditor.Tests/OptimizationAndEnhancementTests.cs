using Com.Mark.SimplePdfEditor.Helpers;
using Com.Mark.SimplePdfEditor.Models;
using Com.Mark.SimplePdfEditor.Services;
using Microsoft.Extensions.Logging.Abstractions;
using PdfSharp.Pdf;
using Xunit;

namespace Com.Mark.SimplePdfEditor.Tests;

public sealed class OptimizationAndEnhancementTests
{
    [Fact]
    public void PageAnnotation_Clone_SharesImmutableImageBytesReference()
    {
        var imageBytes = new byte[] { 1, 2, 3, 4, 5 };
        var original = new PageAnnotation
        {
            Kind = AnnotationKind.Image,
            ImageBytes = imageBytes
        };

        var cloned = original.Clone();

        Assert.Same(imageBytes, cloned.ImageBytes);
    }

    [Fact]
    public void RenderScaleHelper_CalculateTargetRasterWidth_ScalesByDpiAndBuckets()
    {
        var width100 = RenderScaleHelper.CalculateTargetRasterWidth(600, 1.0);
        var width100SlightlyChanged = RenderScaleHelper.CalculateTargetRasterWidth(602, 1.0);
        var width200 = RenderScaleHelper.CalculateTargetRasterWidth(600, 2.0);

        Assert.Equal(0u, width100 % RenderScaleHelper.RasterWidthBucket);
        Assert.Equal(width100, width100SlightlyChanged);
        Assert.True(width200 > width100);
        Assert.Equal(1216u, width200);
    }

    [Fact]
    public void RenderScaleHelper_BuildOutwardPageOrder_StartsFromSelectedPage()
    {
        var order = RenderScaleHelper.BuildOutwardPageOrder(6, 2);

        Assert.Equal([2, 3, 1, 4, 0, 5], order);
    }

    [Fact]
    public async Task PdfSharpEditService_SaveDocumentAsync_DrawsMultiLineTextAndRotatedPageAnnotations()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"SimplePdfOpt_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var outputPath = Path.Combine(tempDir, "rotated-multiline.pdf");
            var editService = new PdfSharpEditService(NullLogger<PdfSharpEditService>.Instance);
            var textService = new PdfTextService(NullLogger<PdfTextService>.Instance);

            var page = new PdfPageModel
            {
                RotationDegrees = 90,
                Annotations =
                [
                    new PageAnnotation
                    {
                        Kind = AnnotationKind.Text,
                        NormalizedX = 0.1,
                        NormalizedY = 0.1,
                        NormalizedWidth = 0.4,
                        NormalizedHeight = 0.25,
                        Text = "LineOne\nLineTwo",
                        FontSize = 14,
                        ColorHex = "#FF000000"
                    },
                    new PageAnnotation
                    {
                        Kind = AnnotationKind.Rectangle,
                        NormalizedX = 0.5,
                        NormalizedY = 0.5,
                        NormalizedWidth = 0.2,
                        NormalizedHeight = 0.2,
                        ColorHex = "#FFD32F2F"
                    }
                ]
            };

            await editService.SaveDocumentAsync([page], outputPath, flattenAnnotations: true);

            var loaded = await editService.LoadPagesAsync(outputPath);
            Assert.Single(loaded);
            var extracted = await textService.GetPageTextAsync(loaded[0]);
            Assert.Contains("LineOne", extracted, StringComparison.Ordinal);
            Assert.Contains("LineTwo", extracted, StringComparison.Ordinal);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public async Task PdfSharpEditService_PasswordProtectedPdf_ThrowsAndUnlocksWithPasswordStore()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"SimplePdfPwd_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var pdfPath = Path.Combine(tempDir, "protected.pdf");
            using (var doc = new PdfDocument())
            {
                doc.AddPage();
                doc.SecuritySettings.UserPassword = "secret-123";
                doc.SecuritySettings.OwnerPassword = "owner-456";
                doc.Save(pdfPath);
            }

            var passwordStore = new PdfPasswordStore();
            var editService = new PdfSharpEditService(NullLogger<PdfSharpEditService>.Instance, passwordStore);

            var missingEx = await Assert.ThrowsAsync<PdfPasswordRequiredException>(() =>
                editService.LoadPagesAsync(pdfPath));
            Assert.False(missingEx.IsIncorrectPassword);

            passwordStore.SetPassword(pdfPath, "wrong-pwd");
            var wrongEx = await Assert.ThrowsAsync<PdfPasswordRequiredException>(() =>
                editService.LoadPagesAsync(pdfPath));
            Assert.True(wrongEx.IsIncorrectPassword);

            passwordStore.SetPassword(pdfPath, "secret-123");
            var pages = await editService.LoadPagesAsync(pdfPath);
            Assert.Single(pages);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public async Task PdfTextService_GetTextInRegionAsync_ExtractsOnlySelectedRegionText()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"SimplePdfRegion_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var pdfPath = Path.Combine(tempDir, "region.pdf");
            var editService = new PdfSharpEditService(NullLogger<PdfSharpEditService>.Instance);
            var textService = new PdfTextService(NullLogger<PdfTextService>.Instance);

            var page = new PdfPageModel
            {
                Annotations =
                [
                    new PageAnnotation
                    {
                        Kind = AnnotationKind.Text,
                        NormalizedX = 0.1,
                        NormalizedY = 0.1,
                        NormalizedWidth = 0.5,
                        NormalizedHeight = 0.08,
                        Text = "TopRegionWord",
                        FontSize = 14,
                        ColorHex = "#FF000000"
                    },
                    new PageAnnotation
                    {
                        Kind = AnnotationKind.Text,
                        NormalizedX = 0.1,
                        NormalizedY = 0.75,
                        NormalizedWidth = 0.5,
                        NormalizedHeight = 0.08,
                        Text = "BottomRegionWord",
                        FontSize = 14,
                        ColorHex = "#FF000000"
                    }
                ]
            };

            await editService.SaveDocumentAsync([page], pdfPath, flattenAnnotations: true);
            var loaded = await editService.LoadPagesAsync(pdfPath);

            var topText = await textService.GetTextInRegionAsync(
                loaded[0],
                new NormalizedRect(0.0, 0.0, 1.0, 0.35));

            Assert.Contains("TopRegionWord", topText, StringComparison.Ordinal);
            Assert.DoesNotContain("BottomRegionWord", topText, StringComparison.Ordinal);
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
