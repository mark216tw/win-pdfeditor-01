using Com.Mark.SimplePdfEditor.Helpers;
using Com.Mark.SimplePdfEditor.Models;
using Microsoft.Extensions.Logging;
using PdfSharp;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace Com.Mark.SimplePdfEditor.Services;

public sealed class PdfSharpEditService : IPdfEditService
{
    private static readonly object FontInitLock = new();
    private static bool _fontResolverInitialized;

    private readonly ILogger<PdfSharpEditService> _logger;

    public PdfSharpEditService(ILogger<PdfSharpEditService> logger)
    {
        _logger = logger;
        EnsureFontResolver();
    }

    public Task<IReadOnlyList<PdfPageModel>> LoadPagesAsync(
        string filePath,
        CancellationToken cancellationToken = default)
    {
        return Task.Run<IReadOnlyList<PdfPageModel>>(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();

            using var document = PdfReader.Open(filePath, PdfDocumentOpenMode.Import);
            var pages = new List<PdfPageModel>(document.PageCount);

            for (var i = 0; i < document.PageCount; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var pdfPage = document.Pages[i];
                var width = pdfPage.Width.Point > 0 ? pdfPage.Width.Point : 595.0;
                var height = pdfPage.Height.Point > 0 ? pdfPage.Height.Point : 842.0;

                pages.Add(new PdfPageModel
                {
                    SourceFilePath = filePath,
                    SourcePageIndex = i,
                    RotationDegrees = 0,
                    BaseWidthPoints = width,
                    BaseHeightPoints = height
                });
            }

            return pages;
        }, cancellationToken);
    }

    public Task SaveDocumentAsync(
        IReadOnlyList<PdfPageModel> pages,
        string outputPath,
        CancellationToken cancellationToken = default,
        bool flattenAnnotations = true)
    {
        ArgumentNullException.ThrowIfNull(pages);
        if (pages.Count == 0)
        {
            throw new InvalidOperationException("文件至少需要包含一個頁面。");
        }

        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();

            var directory = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var tempPath = Path.Combine(
                directory ?? Path.GetTempPath(),
                $".{Path.GetFileName(outputPath)}.{Guid.NewGuid():N}.tmp");

            var openedSources = new Dictionary<string, PdfDocument>(StringComparer.OrdinalIgnoreCase);

            try
            {
                using (var outputDocument = new PdfDocument())
                {
                    foreach (var pageModel in pages)
                    {
                        cancellationToken.ThrowIfCancellationRequested();

                        PdfPage targetPage;
                        if (pageModel.IsBlankPage)
                        {
                            targetPage = outputDocument.AddPage();
                            targetPage.Size = PageSize.A4;
                        }
                        else
                        {
                            var sourcePath = pageModel.SourceFilePath!;
                            if (!openedSources.TryGetValue(sourcePath, out var sourceDoc))
                            {
                                sourceDoc = PdfReader.Open(sourcePath, PdfDocumentOpenMode.Import);
                                openedSources[sourcePath] = sourceDoc;
                            }

                            targetPage = outputDocument.AddPage(sourceDoc.Pages[pageModel.SourcePageIndex]);
                        }

                        if (pageModel.RotationDegrees != 0)
                        {
                            targetPage.Rotate = (targetPage.Rotate + pageModel.RotationDegrees) % 360;
                        }

                        if (flattenAnnotations && pageModel.Annotations.Count > 0)
                        {
                            DrawAnnotations(targetPage, pageModel);
                        }
                    }

                    outputDocument.Save(tempPath);
                }

                foreach (var sourceDoc in openedSources.Values)
                {
                    sourceDoc.Dispose();
                }

                openedSources.Clear();

                File.Move(tempPath, outputPath, overwrite: true);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "儲存 PDF 至 {OutputPath} 失敗。", outputPath);
                TryDeleteFile(tempPath);
                throw;
            }
            finally
            {
                foreach (var sourceDoc in openedSources.Values)
                {
                    sourceDoc.Dispose();
                }
            }
        }, cancellationToken);
    }

    public Task MergeFilesAsync(
        IReadOnlyList<string> inputFilePaths,
        string outputPath,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inputFilePaths);
        if (inputFilePaths.Count == 0)
        {
            throw new ArgumentException("請至少指定一個 PDF 檔案。", nameof(inputFilePaths));
        }

        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();

            var directory = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var tempPath = Path.Combine(
                directory ?? Path.GetTempPath(),
                $".merge.{Guid.NewGuid():N}.tmp");

            try
            {
                using (var outputDocument = new PdfDocument())
                {
                    foreach (var inputPath in inputFilePaths)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        using var sourceDoc = PdfReader.Open(inputPath, PdfDocumentOpenMode.Import);
                        for (var i = 0; i < sourceDoc.PageCount; i++)
                        {
                            outputDocument.AddPage(sourceDoc.Pages[i]);
                        }
                    }

                    outputDocument.Save(tempPath);
                }

                File.Move(tempPath, outputPath, overwrite: true);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "合併 PDF 至 {OutputPath} 失敗。", outputPath);
                TryDeleteFile(tempPath);
                throw;
            }
        }, cancellationToken);
    }

    public Task ExportSinglePageAsync(
        PdfPageModel pageModel,
        string outputPath,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pageModel);
        return SaveDocumentAsync([pageModel], outputPath, cancellationToken, flattenAnnotations: true);
    }

    private static void DrawAnnotations(PdfPage page, PdfPageModel pageModel)
    {
        using var gfx = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append);
        var pageWidth = page.Width.Point;
        var pageHeight = page.Height.Point;

        foreach (var annotation in pageModel.Annotations)
        {
            var x = annotation.NormalizedX * pageWidth;
            var y = annotation.NormalizedY * pageHeight;
            var w = Math.Max(8.0, annotation.NormalizedWidth * pageWidth);
            var h = Math.Max(8.0, annotation.NormalizedHeight * pageHeight);
            var rect = new XRect(x, y, w, h);
            var (a, r, g, b) = ColorHexHelper.ParseArgb(annotation.ColorHex);
            var effectiveAlpha = (int)Math.Clamp(Math.Round(a * annotation.Opacity), 0, 255);
            var xColor = XColor.FromArgb(effectiveAlpha, r, g, b);
            var thickness = Math.Clamp(annotation.StrokeThickness, 0.5, 24.0);

            switch (annotation.Kind)
            {
                case AnnotationKind.Whiteout:
                    gfx.DrawRectangle(XBrushes.White, rect);
                    break;

                case AnnotationKind.Highlight:
                    var highlightColor = XColor.FromArgb(110, r, g, b);
                    gfx.DrawRectangle(new XSolidBrush(highlightColor), rect);
                    break;

                case AnnotationKind.Text:
                    if (!string.IsNullOrWhiteSpace(annotation.Text))
                    {
                        var font = new XFont(
                            WindowsFontResolver.DefaultFontFamily,
                            Math.Clamp(annotation.FontSize, 8.0, 72.0),
                            annotation.IsBold ? XFontStyleEx.Bold : XFontStyleEx.Regular);
                        gfx.DrawString(
                            annotation.Text,
                            font,
                            new XSolidBrush(xColor),
                            new XPoint(x, y + font.Size));
                    }

                    break;

                case AnnotationKind.Rectangle:
                    var rectPen = new XPen(xColor, thickness);
                    gfx.DrawRectangle(rectPen, rect);
                    break;

                case AnnotationKind.Ellipse:
                    var ellipsePen = new XPen(xColor, thickness);
                    gfx.DrawEllipse(ellipsePen, rect);
                    break;

                case AnnotationKind.Mosaic:
                    if (annotation.ImageBytes is { Length: > 0 })
                    {
                        var sourceRect = MosaicRegionHelper.ToSourceRect(
                            annotation.NormalizedX,
                            annotation.NormalizedY,
                            annotation.NormalizedWidth,
                            annotation.NormalizedHeight,
                            pageModel.RotationDegrees);
                        var mosaicRect = new XRect(
                            sourceRect.X * pageWidth,
                            sourceRect.Y * pageHeight,
                            Math.Max(8.0, sourceRect.Width * pageWidth),
                            Math.Max(8.0, sourceRect.Height * pageHeight));
                        using var mosaicStream = new MemoryStream(annotation.ImageBytes, writable: false);
                        using var mosaicImage = XImage.FromStream(mosaicStream);
                        var mosaicRotation = MosaicRegionHelper.NormalizeDegrees(pageModel.RotationDegrees);
                        if (mosaicRotation == 0)
                        {
                            gfx.DrawImage(mosaicImage, mosaicRect);
                        }
                        else
                        {
                            var state = gfx.Save();
                            try
                            {
                                var centerX = mosaicRect.X + (mosaicRect.Width / 2.0);
                                var centerY = mosaicRect.Y + (mosaicRect.Height / 2.0);
                                var preRotationWidth = mosaicRotation is 90 or 270 ? mosaicRect.Height : mosaicRect.Width;
                                var preRotationHeight = mosaicRotation is 90 or 270 ? mosaicRect.Width : mosaicRect.Height;
                                gfx.TranslateTransform(centerX, centerY);
                                gfx.RotateTransform(-mosaicRotation);
                                gfx.DrawImage(
                                    mosaicImage,
                                    new XRect(
                                        -preRotationWidth / 2.0,
                                        -preRotationHeight / 2.0,
                                        preRotationWidth,
                                        preRotationHeight));
                            }
                            finally
                            {
                                gfx.Restore(state);
                            }
                        }
                    }

                    break;

                case AnnotationKind.Ink:
                    if (annotation.StrokePoints.Count >= 2)
                    {
                        var inkPen = new XPen(xColor, thickness)
                        {
                            LineCap = XLineCap.Round,
                            LineJoin = XLineJoin.Round
                        };
                        var pts = annotation.StrokePoints
                            .Select(p => new XPoint(p.X * pageWidth, p.Y * pageHeight))
                            .ToArray();
                        gfx.DrawLines(inkPen, pts);
                    }

                    break;

                case AnnotationKind.Image:
                    if (annotation.ImageBytes is { Length: > 0 })
                    {
                        using var imageStream = new MemoryStream(annotation.ImageBytes, writable: false);
                        using var xImage = XImage.FromStream(imageStream);
                        gfx.DrawImage(xImage, rect);
                    }

                    break;

                case AnnotationKind.Watermark:
                    if (!string.IsNullOrWhiteSpace(annotation.Text))
                    {
                        var state = gfx.Save();
                        try
                        {
                            var wmFont = new XFont(
                                WindowsFontResolver.DefaultFontFamily,
                                Math.Clamp(annotation.FontSize, 16.0, 96.0),
                                annotation.IsBold ? XFontStyleEx.Bold : XFontStyleEx.Regular);
                            var wmBrush = new XSolidBrush(XColor.FromArgb(72, r, g, b));
                            gfx.TranslateTransform(pageWidth / 2.0, pageHeight / 2.0);
                            gfx.RotateTransform(-35.0);
                            gfx.DrawString(
                                annotation.Text,
                                wmFont,
                                wmBrush,
                                new XRect(-pageWidth / 2.0, -60, pageWidth, 120),
                                XStringFormats.Center);
                        }
                        finally
                        {
                            gfx.Restore(state);
                        }
                    }

                    break;
            }
        }
    }

    private static void EnsureFontResolver()
    {
        lock (FontInitLock)
        {
            if (_fontResolverInitialized)
            {
                return;
            }

            GlobalFontSettings.FontResolver ??= new WindowsFontResolver();
            _fontResolverInitialized = true;
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // 忽略暫存檔清理失敗
        }
    }
}
