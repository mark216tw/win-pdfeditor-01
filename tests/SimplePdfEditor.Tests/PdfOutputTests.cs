using Com.Mark.SimplePdfEditor.Helpers;
using Com.Mark.SimplePdfEditor.Models;
using Com.Mark.SimplePdfEditor.Services;
using Com.Mark.SimplePdfEditor.ViewModels;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace Com.Mark.SimplePdfEditor.Tests;

public sealed class PdfOutputTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "SimplePdfEditorTests", Guid.NewGuid().ToString("N"));
    private readonly PdfPasswordStore _passwords = new();
    private readonly PdfSharpEditService _edit;
    private readonly PdfiumLibrary _library;
    private readonly PdfiumPdfRenderService _render;

    public PdfOutputTests()
    {
        Directory.CreateDirectory(_directory);
        _edit = new PdfSharpEditService(NullLogger<PdfSharpEditService>.Instance, _passwords);
        _library = new PdfiumLibrary(NullLogger<PdfiumLibrary>.Instance, _passwords);
        var options = Options.Create(new AppOptions());
        _render = new PdfiumPdfRenderService(
            _library,
            new WinRtPdfRenderService(options, NullLogger<WinRtPdfRenderService>.Instance, _passwords),
            options,
            NullLogger<PdfiumPdfRenderService>.Instance);
    }

    public void Dispose()
    {
        _render.Dispose();
        _library.Dispose();
        Directory.Delete(_directory, recursive: true);
    }

    [Theory]
    [InlineData(0, 0, false)]
    [InlineData(90, 0, false)]
    [InlineData(180, 0, false)]
    [InlineData(270, 0, false)]
    [InlineData(0, 90, false)]
    [InlineData(90, 90, false)]
    [InlineData(0, 0, true)]
    [InlineData(90, 90, true)]
    public async Task Save_AnnotationAppearsAtSamePlace_InAnyRotation(int intrinsicRotation, int userRotation, bool flatten)
    {
        var source = CreatePdf("source.pdf", pageCount: 1, rotation: intrinsicRotation);
        var pages = await _edit.LoadPagesAsync(source);
        pages[0].RotationDegrees = userRotation;
        pages[0].Annotations.Add(Block(0.1, 0.2, 0.2, 0.1));
        var saved = Path.Combine(_directory, "saved.pdf");

        await _edit.SaveDocumentAsync(pages, saved, flattenAnnotations: flatten);

        // 合併會把本程式的註解轉為一般註解，相當於其他閱讀器看到的畫面
        var plain = Path.Combine(_directory, "plain.pdf");
        await _edit.MergeFilesAsync([saved], plain);
        Assert.True(await IsDarkAsync(plain, 0, 0.2, 0.25));
        Assert.False(await IsDarkAsync(plain, 0, 0.8, 0.8));
        Assert.False(await IsDarkAsync(plain, 0, 0.8, 0.25));

        // 可編輯模式下程式本身不重複渲染註解
        Assert.Equal(flatten, await IsDarkAsync(saved, 0, 0.2, 0.25));
    }

    [Fact]
    public async Task Save_Repeatedly_DoesNotDuplicateAnnotations()
    {
        var source = CreatePdf("repeat.pdf", pageCount: 2);
        var pages = await _edit.LoadPagesAsync(source);
        pages[0].Annotations.Add(Block(0.1, 0.1, 0.2, 0.1));
        await _edit.SaveDocumentAsync(pages, source, flattenAnnotations: false);
        var sizeAfterFirst = new FileInfo(source).Length;

        for (var i = 0; i < 3; i++)
        {
            var reloaded = await _edit.LoadPagesAsync(source);
            reloaded[0].Annotations.Add(pages[0].Annotations[0].Clone());
            await _edit.SaveDocumentAsync(reloaded, source, flattenAnnotations: false);
        }

        using var document = PdfReader.Open(source, PdfDocumentOpenMode.Import);
        Assert.Single(document.Pages[0].Elements.GetArray("/Annots")!.Elements);
        Assert.True(new FileInfo(source).Length < sizeAfterFirst + 1024);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Save_KeepsBookmarksAndTitle(bool reorder)
    {
        var source = CreatePdf("outline.pdf", pageCount: 3);
        var pages = (await _edit.LoadPagesAsync(source)).ToList();
        if (reorder)
        {
            pages.Reverse();
        }

        var saved = Path.Combine(_directory, "outline-saved.pdf");
        await _edit.SaveDocumentAsync(pages, saved, flattenAnnotations: false);

        var outlines = PdfOutlineReader.Read(saved, password: null);
        Assert.Equal("第一章", outlines.Single().Title);
        Assert.Equal(reorder ? 2 : 0, outlines[0].PageIndex);
        Assert.Equal(reorder ? 0 : 2, outlines[0].Children.Single().PageIndex);
        using var document = PdfReader.Open(saved, PdfDocumentOpenMode.Import);
        Assert.Equal("標題", document.Info.Title);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Save_KeepsPassword(bool insertBlankPage)
    {
        var source = CreatePdf("secret.pdf", pageCount: 1, password: "pw123");
        _passwords.SetPassword(source, "pw123");
        var pages = (await _edit.LoadPagesAsync(source)).ToList();
        if (insertBlankPage)
        {
            pages.Add(new PdfPageModel());
        }

        var saved = Path.Combine(_directory, "secret-saved.pdf");
        await _edit.SaveDocumentAsync(pages, saved);

        Assert.ThrowsAny<Exception>(() => PdfReader.Open(saved, PdfDocumentOpenMode.Import).Dispose());
        using var document = PdfReader.Open(saved, "pw123", PdfDocumentOpenMode.Import);
        Assert.Equal(pages.Count, document.PageCount);
        Assert.Equal("pw123", _passwords.GetPassword(saved));
    }

    [Fact]
    public async Task RedactedExport_RemovesUnderlyingText()
    {
        var source = CreatePdf("redact.pdf", pageCount: 2, text: "SECRET");
        var pages = await _edit.LoadPagesAsync(source);
        pages[0].Annotations.Add(Block(0.1, 0.1, 0.5, 0.2));
        var output = Path.Combine(_directory, "redacted.pdf");
        var export = new PageExportService(_edit, _render, NullLogger<PageExportService>.Instance, _passwords);

        await export.ExportRedactedPdfAsync(pages, output);

        using var document = UglyToad.PdfPig.PdfDocument.Open(output);
        Assert.Equal(2, document.NumberOfPages);
        Assert.All(document.GetPages(), p => Assert.Empty(p.Letters));
    }

    [Fact]
    public async Task HistoryRepoint_AllowsUndoOfPageDeletionAfterSave()
    {
        var source = CreatePdf("undo.pdf", pageCount: 3);
        var tab = new DocumentTabViewModel(source, await _edit.LoadPagesAsync(source), 1.0);
        tab.SelectedPageIndex = 1;
        Assert.True(tab.DeleteCurrentPage());
        var backup = HistoryBackupStore.Create(source);
        await _edit.SaveDocumentAsync(tab.GetPageModels(), source, flattenAnnotations: false);

        tab.MarkSaved(source, await _edit.LoadPagesAsync(source), source, backup);

        Assert.True(tab.Undo());
        Assert.Equal(3, tab.PageCount);
        Assert.All(tab.GetPageModels(), p => Assert.Equal(backup, p.SourceFilePath));
        Assert.Contains(backup, tab.GetBackupPaths());

        var restored = Path.Combine(_directory, "restored.pdf");
        await _edit.SaveDocumentAsync(tab.GetPageModels(), restored);
        Assert.Equal(3, (await _edit.LoadPagesAsync(restored)).Count);
        HistoryBackupStore.Delete(backup);
        Assert.False(File.Exists(backup));
    }

    [Fact]
    public void Rotation_MovesAnnotationsWithPage_AndUndoRestores()
    {
        var page = new PdfPageModel();
        var annotation = Block(0.1, 0.2, 0.3, 0.1);
        annotation.StrokePoints.Add(new NormalizedPoint(0.1, 0.2));
        page.Annotations.Add(annotation);
        var tab = new DocumentTabViewModel("rotate.pdf", [page], 1.0);

        tab.RotateCurrentPage(90);

        var rotated = tab.GetPageModels()[0].Annotations[0];
        Assert.Equal(0.7, rotated.NormalizedX, 6);
        Assert.Equal(0.1, rotated.NormalizedY, 6);
        Assert.Equal(0.1, rotated.NormalizedWidth, 6);
        Assert.Equal(0.3, rotated.NormalizedHeight, 6);
        Assert.Equal(90, rotated.ContentRotation);
        Assert.Equal(0.8, rotated.StrokePoints[0].X, 6);

        tab.RotatePages([0], -90);
        Assert.Equal(0.1, tab.GetPageModels()[0].Annotations[0].NormalizedX, 6);
        Assert.Equal(0, tab.GetPageModels()[0].Annotations[0].ContentRotation);

        Assert.True(tab.Undo());
        Assert.True(tab.Undo());
        Assert.Equal(0.1, tab.GetPageModels()[0].Annotations[0].NormalizedX, 6);
        Assert.Equal(0.2, tab.GetPageModels()[0].Annotations[0].NormalizedY, 6);
    }

    [Theory]
    [InlineData(AnnotationKind.Underline)]
    [InlineData(AnnotationKind.Strikethrough)]
    public async Task LineMarkup_IsDrawnInsideBox(AnnotationKind kind)
    {
        var source = CreatePdf("markup.pdf", pageCount: 1);
        var pages = await _edit.LoadPagesAsync(source);
        pages[0].Annotations.Add(new PageAnnotation
        {
            Kind = kind,
            NormalizedX = 0.2,
            NormalizedY = 0.4,
            NormalizedWidth = 0.4,
            NormalizedHeight = 0.1,
            ColorHex = "#FF000000"
        });
        var saved = Path.Combine(_directory, "markup-saved.pdf");

        await _edit.SaveDocumentAsync(pages, saved);

        var expected = 0.4 + ((MarkupLineHelper.GetTop(kind, 84.2) + (MarkupLineHelper.GetThickness(84.2) / 2.0)) / 842.0);
        Assert.True(await IsDarkAsync(saved, 0, 0.4, expected));
        Assert.False(await IsDarkAsync(saved, 0, 0.4, 0.42));
    }

    [Theory]
    [InlineData(AnnotationKind.Text)]
    [InlineData(AnnotationKind.Highlight)]
    [InlineData(AnnotationKind.Ink)]
    [InlineData(AnnotationKind.Ellipse)]
    [InlineData(AnnotationKind.Image)]
    [InlineData(AnnotationKind.Mosaic)]
    [InlineData(AnnotationKind.Watermark)]
    public async Task EveryAnnotationKind_IsVisibleToOtherReaders(AnnotationKind kind)
    {
        var source = CreatePdf("kind.pdf", pageCount: 1);
        var pages = await _edit.LoadPagesAsync(source);
        var annotation = new PageAnnotation
        {
            Kind = kind,
            NormalizedX = 0.3,
            NormalizedY = 0.4,
            NormalizedWidth = 0.4,
            NormalizedHeight = 0.2,
            Text = "測試 ABC",
            FontSize = 48,
            ColorHex = "#FF000000",
            StrokeThickness = 24,
            RotationDegrees = 0,
            // 1x1 黑色 PNG
            ImageBytes = Convert.FromBase64String(
                "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==")
        };
        annotation.StrokePoints.Add(new NormalizedPoint(0.3, 0.5));
        annotation.StrokePoints.Add(new NormalizedPoint(0.7, 0.5));
        pages[0].Annotations.Add(annotation);
        var saved = Path.Combine(_directory, "kind-saved.pdf");
        await _edit.SaveDocumentAsync(pages, saved, flattenAnnotations: false);
        var plain = Path.Combine(_directory, "kind-plain.pdf");
        await _edit.MergeFilesAsync([saved], plain);

        var before = await RenderAsync(source);
        var withAnnotation = await RenderAsync(plain);
        var inApp = await RenderAsync(saved);

        Assert.False(before.SequenceEqual(withAnnotation));
        Assert.True(before.SequenceEqual(inApp));
    }

    private async Task<byte[]> RenderAsync(string path)
    {
        _render.InvalidateFile(path);
        var bitmap = await _render.RenderPageBgraAsync(path, 0, 600);
        Assert.NotNull(bitmap);
        return bitmap.BgraPixels;
    }

    private static PageAnnotation Block(double x, double y, double width, double height) =>
        new()
        {
            Kind = AnnotationKind.Rectangle,
            NormalizedX = x,
            NormalizedY = y,
            NormalizedWidth = width,
            NormalizedHeight = height,
            ColorHex = "#FF000000",
            // 粗框線讓中心點附近必定為深色
            StrokeThickness = 24.0
        };

    private async Task<bool> IsDarkAsync(string path, int pageIndex, double x, double y)
    {
        _render.InvalidateFile(path);
        var bitmap = await _render.RenderPageBgraAsync(path, pageIndex, 600);
        Assert.NotNull(bitmap);

        // 檢查目標點附近一小塊區域
        var centerX = (int)(x * bitmap.Width);
        var centerY = (int)(y * bitmap.Height);
        var radius = 2;
        if (Math.Abs(x - 0.2) < 0.001 && Math.Abs(y - 0.25) < 0.001)
        {
            radius = (int)(bitmap.Width * 0.06);
        }

        for (var v = Math.Max(0, centerY - radius); v <= Math.Min(bitmap.Height - 1, centerY + radius); v++)
        {
            for (var u = Math.Max(0, centerX - radius); u <= Math.Min(bitmap.Width - 1, centerX + radius); u++)
            {
                if (bitmap.BgraPixels[((v * bitmap.Width) + u) * 4] < 128)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private string CreatePdf(string name, int pageCount, int rotation = 0, string? password = null, string? text = null)
    {
        var path = Path.Combine(_directory, name);
        using var document = new PdfDocument();
        document.Info.Title = "標題";
        for (var i = 0; i < pageCount; i++)
        {
            var page = document.AddPage();
            page.Width = XUnit.FromPoint(595);
            page.Height = XUnit.FromPoint(842);
            if (text is not null)
            {
                using var gfx = XGraphics.FromPdfPage(page);
                gfx.DrawString(text, new XFont("Arial", 36), XBrushes.Black, new XPoint(80, 120));
            }

            page.Rotate = rotation;
        }

        if (pageCount == 3)
        {
            document.Outlines.Add("第一章", document.Pages[0]).Outlines.Add("第一節", document.Pages[2]);
        }

        if (password is not null)
        {
            document.SecuritySettings.UserPassword = password;
            document.SecuritySettings.OwnerPassword = password;
        }

        document.Save(path);
        return path;
    }
}
