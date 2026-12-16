using Com.Mark.SimplePdfEditor.Helpers;
using Com.Mark.SimplePdfEditor.Models;
using Com.Mark.SimplePdfEditor.Services;
using Com.Mark.SimplePdfEditor.ViewModels;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using Xunit;

namespace Com.Mark.SimplePdfEditor.Tests;

public sealed class ArchitectureOptimizationTests : IDisposable
{
    private readonly string _tempDir;

    public ArchitectureOptimizationTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"SimplePdfEditor_ArchTests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, recursive: true);
            }
        }
        catch
        {
            // 忽略暫存目錄清理失敗
        }
    }

    [Fact]
    public async Task EmbeddedEditableAnnotations_RoundTripsInsideSinglePdfWithoutSidecar()
    {
        var sourcePdf = CreateSamplePdf("embedded_src.pdf", 2);
        var savedPdf = Path.Combine(_tempDir, "embedded_saved.pdf");

        var editService = new PdfSharpEditService(NullLogger<PdfSharpEditService>.Instance);
        var store = new AnnotationStore(NullLogger<AnnotationStore>.Instance);

        var pages = await editService.LoadPagesAsync(sourcePdf);
        pages[0].Annotations.Add(new PageAnnotation
        {
            Kind = AnnotationKind.Text,
            NormalizedX = 0.12,
            NormalizedY = 0.24,
            NormalizedWidth = 0.35,
            NormalizedHeight = 0.08,
            Text = "內嵌可編輯標註測試",
            FontSize = 18,
            IsBold = true,
            ColorHex = "#FFD32F2F"
        });

        await editService.SaveDocumentAsync(pages, savedPdf, flattenAnnotations: false);

        Assert.False(File.Exists(store.GetSidecarPath(savedPdf)));

        var reloaded = await editService.LoadPagesAsync(savedPdf);
        var restored = await store.ApplyToPagesAsync(savedPdf, reloaded);

        Assert.True(restored);
        Assert.Single(reloaded[0].Annotations);
        Assert.Empty(reloaded[1].Annotations);
        Assert.Equal("內嵌可編輯標註測試", reloaded[0].Annotations[0].Text);
        Assert.True(reloaded[0].Annotations[0].IsBold);
    }

    [Fact]
    public async Task PdfiumRenderAndTextService_RendersBgraAndExtractsPageText()
    {
        var pdfPath = CreateSamplePdf("pdfium_test.pdf", 2);
        using var library = new PdfiumLibrary(NullLogger<PdfiumLibrary>.Instance);
        Assert.True(library.IsAvailable);

        using var fallbackRender = new WinRtPdfRenderService(
            Options.Create(new AppOptions()),
            NullLogger<WinRtPdfRenderService>.Instance);
        using var renderService = new PdfiumPdfRenderService(
            library,
            fallbackRender,
            Options.Create(new AppOptions()),
            NullLogger<PdfiumPdfRenderService>.Instance);

        var bgra = await renderService.RenderPageBgraAsync(pdfPath, 0, 400);
        Assert.NotNull(bgra);
        Assert.Equal(400, bgra.Width);
        Assert.True(bgra.Height > 400);
        Assert.Equal(bgra.Width * bgra.Height * 4, bgra.BgraPixels.Length);

        using var fallbackText = new PdfTextService(NullLogger<PdfTextService>.Instance);
        using var textService = new PdfiumTextService(
            library,
            fallbackText,
            NullLogger<PdfiumTextService>.Instance);

        var editService = new PdfSharpEditService(NullLogger<PdfSharpEditService>.Instance);
        var pages = await editService.LoadPagesAsync(pdfPath);

        var page0Text = await textService.GetPageTextAsync(pages[0]);
        Assert.Contains("Page 1 Sample", page0Text, StringComparison.OrdinalIgnoreCase);

        var matches = await textService.SearchAsync(pages, "Page 2");
        Assert.Single(matches);
        Assert.Equal(1, matches[0].PageIndex);
        Assert.NotEmpty(matches[0].Rects);
    }

    [Fact]
    public void DocumentTabViewModel_StructuralSharingUndoRedo_PreservesUnmodifiedPages()
    {
        var pages = new List<PdfPageModel>
        {
            new() { SourceFilePath = "a.pdf", SourcePageIndex = 0 },
            new() { SourceFilePath = "a.pdf", SourcePageIndex = 1 },
            new() { SourceFilePath = "a.pdf", SourcePageIndex = 2 }
        };
        pages[2].Annotations.Add(new PageAnnotation { Kind = AnnotationKind.Text, Text = "Keep" });

        var tab = new DocumentTabViewModel("a.pdf", pages, 1.0);
        tab.AddAnnotationToPage(0, new PageAnnotation { Kind = AnnotationKind.Text, Text = "Added" });

        var undoChange = tab.UndoWithChange();
        Assert.NotNull(undoChange);
        Assert.False(undoChange.StructureChanged);
        Assert.Equal([0], undoChange.OverlayChangedPages);
        Assert.Empty(tab.Pages[0].Model.Annotations);
        Assert.Single(tab.Pages[2].Model.Annotations);

        var redoChange = tab.RedoWithChange();
        Assert.NotNull(redoChange);
        Assert.Equal([0], redoChange.OverlayChangedPages);
        Assert.Single(tab.Pages[0].Model.Annotations);
        Assert.Equal("Added", tab.Pages[0].Model.Annotations[0].Text);
    }

    [Fact]
    public void InteractionStateMachine_EnforcesMutualExclusionAndReset()
    {
        var machine = new InteractionStateMachine();
        Assert.True(machine.IsIdle);
        Assert.True(machine.TryEnter(InteractionMode.Panning));
        Assert.True(machine.IsPanning);
        Assert.False(machine.TryEnter(InteractionMode.Drawing));

        machine.Exit(InteractionMode.Drawing);
        Assert.True(machine.IsPanning);

        machine.Exit(InteractionMode.Panning);
        Assert.True(machine.IsIdle);

        Assert.True(machine.TryEnter(InteractionMode.Drawing));
        machine.Reset();
        Assert.True(machine.IsIdle);
    }

    [Fact]
    public void ViewportZoomAnchorCalculator_ComputesFocusPageAndZoomOffsets()
    {
        double[] heights = [800, 800, 800];
        var focus = ViewportZoomAnchorCalculator.FindFocusPageIndex(heights, 4, verticalOffset: 900, viewportHeight: 600);
        Assert.Equal(1, focus);

        (double Width, double Height)[] beforeSizes = [(600, 800), (600, 800)];
        var anchor = ViewportZoomAnchorCalculator.CaptureAnchor(
            beforeSizes,
            pageSpacing: 4,
            fallbackPageIndex: 0,
            horizontalOffset: 0,
            verticalOffset: 200,
            viewportWidth: 800,
            viewportX: 400,
            viewportY: 200);
        Assert.NotNull(anchor);
        Assert.Equal(0, anchor.Value.PageIndex);
        Assert.InRange(anchor.Value.NormalizedY, 0.49, 0.51);

        (double Width, double Height)[] afterSizes = [(1200, 1600), (1200, 1600)];
        var (targetH, targetV) = ViewportZoomAnchorCalculator.CalculateTargetOffsets(
            anchor.Value,
            afterSizes,
            pageSpacing: 4,
            viewportWidth: 800,
            viewportHeight: 600);
        Assert.InRange(targetH, 199, 201);
        Assert.InRange(targetV, 599, 601);
    }

    [Fact]
    public void ShouldKeepMaterialized_ProtectsBothCurrentAndPendingZoomViewport()
    {
        const double viewportHeight = 800;
        const double currentViewTop = 4000;
        const double pendingZoomTargetTop = 12000;

        // 位於目前舊捲動位置附近的頁面應保留
        Assert.True(ViewportZoomAnchorCalculator.ShouldKeepMaterialized(
            pageTop: 4100,
            pageBottom: 5100,
            currentViewTop: currentViewTop,
            pendingViewTop: pendingZoomTargetTop,
            viewportHeight: viewportHeight));

        // 位於即將跳轉之縮放目標位置的頁面也必須保留，不可被誤裁切為空白
        Assert.True(ViewportZoomAnchorCalculator.ShouldKeepMaterialized(
            pageTop: 12100,
            pageBottom: 13500,
            currentViewTop: currentViewTop,
            pendingViewTop: pendingZoomTargetTop,
            viewportHeight: viewportHeight));

        // 遠離目前視口與目標視口的頁面應可安全回收
        Assert.False(ViewportZoomAnchorCalculator.ShouldKeepMaterialized(
            pageTop: 20000,
            pageBottom: 21000,
            currentViewTop: currentViewTop,
            pendingViewTop: pendingZoomTargetTop,
            viewportHeight: viewportHeight));
    }

    private string CreateSamplePdf(string fileName, int pageCount)
    {
        var path = Path.Combine(_tempDir, fileName);
        _ = new PdfSharpEditService(NullLogger<PdfSharpEditService>.Instance);

        using var doc = new PdfDocument();
        var font = new XFont(WindowsFontResolver.DefaultFontFamily, 18, XFontStyleEx.Regular);
        for (var i = 0; i < pageCount; i++)
        {
            var page = doc.AddPage();
            using var gfx = XGraphics.FromPdfPage(page);
            gfx.DrawString($"Page {i + 1} Sample Content", font, XBrushes.Black, new XPoint(60, 100));
        }

        doc.Save(path);
        return path;
    }
}
