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
    private readonly IPdfPasswordStore? _passwordStore;

    public PdfSharpEditService(
        ILogger<PdfSharpEditService> logger,
        IPdfPasswordStore? passwordStore = null)
    {
        _logger = logger;
        _passwordStore = passwordStore;
        EnsureFontResolver();
    }

    public Task<IReadOnlyList<PdfPageModel>> LoadPagesAsync(
        string filePath,
        CancellationToken cancellationToken = default)
    {
        return Task.Run<IReadOnlyList<PdfPageModel>>(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();

            using var document = OpenForImport(filePath);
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
                                sourceDoc = OpenForImport(sourcePath);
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

                    if (!flattenAnnotations && pages.Any(p => p.Annotations.Count > 0))
                    {
                        EmbedEditableAnnotations(outputDocument, pages);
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
                        using var sourceDoc = OpenForImport(inputPath);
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
        var rawWidth = page.Width.Point;
        var rawHeight = page.Height.Point;
        var rotation = MosaicRegionHelper.NormalizeDegrees(pageModel.RotationDegrees);
        var pageWidth = rotation is 90 or 270 ? rawHeight : rawWidth;
        var pageHeight = rotation is 90 or 270 ? rawWidth : rawHeight;

        var rootState = gfx.Save();
        try
        {
            ApplyVisualSpaceTransform(gfx, rawWidth, rawHeight, rotation);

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
                            DrawWrappedText(gfx, annotation.Text, font, new XSolidBrush(xColor), rect);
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
                            using var mosaicStream = new MemoryStream(annotation.ImageBytes, writable: false);
                            using var mosaicImage = XImage.FromStream(mosaicStream);
                            gfx.DrawImage(mosaicImage, rect);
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
                            var wmFontSize = WatermarkLayoutHelper.ClampFontSize(annotation.FontSize);
                            var wmFont = new XFont(
                                WindowsFontResolver.DefaultFontFamily,
                                wmFontSize,
                                annotation.IsBold ? XFontStyleEx.Bold : XFontStyleEx.Regular);
                            var wmOpacity = WatermarkLayoutHelper.ClampOpacity(annotation.Opacity);
                            var wmAlpha = (int)Math.Clamp(Math.Round(a * wmOpacity), 1, 255);
                            var wmBrush = new XSolidBrush(XColor.FromArgb(wmAlpha, r, g, b));
                            var wmAngle = WatermarkLayoutHelper.ClampRotation(annotation.RotationDegrees);

                            if (annotation.IsTiled)
                            {
                                var tileCenters = WatermarkLayoutHelper.CalculateTileCenters(
                                    pageWidth,
                                    pageHeight,
                                    annotation.Text,
                                    wmFontSize,
                                    annotation.IsBold);
                                var clipState = gfx.Save();
                                try
                                {
                                    gfx.IntersectClip(new XRect(0, 0, pageWidth, pageHeight));
                                    var tileDrawHeight = Math.Max(60.0, wmFontSize * 2.0);
                                    foreach (var center in tileCenters)
                                    {
                                        var tileState = gfx.Save();
                                        try
                                        {
                                            gfx.TranslateTransform(center.X * pageWidth, center.Y * pageHeight);
                                            gfx.RotateTransform(wmAngle);
                                            gfx.DrawString(
                                                annotation.Text,
                                                wmFont,
                                                wmBrush,
                                                new XRect(-pageWidth / 2.0, -tileDrawHeight / 2.0, pageWidth, tileDrawHeight),
                                                XStringFormats.Center);
                                        }
                                        finally
                                        {
                                            gfx.Restore(tileState);
                                        }
                                    }
                                }
                                finally
                                {
                                    gfx.Restore(clipState);
                                }
                            }
                            else
                            {
                                var state = gfx.Save();
                                try
                                {
                                    var centerX = rect.X + (rect.Width / 2.0);
                                    var centerY = rect.Y + (rect.Height / 2.0);
                                    var drawWidth = Math.Max(rect.Width, pageWidth);
                                    var drawHeight = Math.Max(rect.Height, wmFontSize * 2.0);
                                    gfx.TranslateTransform(centerX, centerY);
                                    gfx.RotateTransform(wmAngle);
                                    gfx.DrawString(
                                        annotation.Text,
                                        wmFont,
                                        wmBrush,
                                        new XRect(-drawWidth / 2.0, -drawHeight / 2.0, drawWidth, drawHeight),
                                        XStringFormats.Center);
                                }
                                finally
                                {
                                    gfx.Restore(state);
                                }
                            }
                        }

                        break;
                }
            }
        }
        finally
        {
            gfx.Restore(rootState);
        }
    }

    private static void ApplyVisualSpaceTransform(XGraphics gfx, double rawWidth, double rawHeight, int rotation)
    {
        switch (rotation)
        {
            case 90:
                gfx.TranslateTransform(0, rawHeight);
                gfx.RotateTransform(-90);
                break;

            case 180:
                gfx.TranslateTransform(rawWidth, rawHeight);
                gfx.RotateTransform(-180);
                break;

            case 270:
                gfx.TranslateTransform(rawWidth, 0);
                gfx.RotateTransform(90);
                break;
        }
    }

    private static void DrawWrappedText(XGraphics gfx, string text, XFont font, XBrush brush, XRect rect)
    {
        var maxWidth = Math.Max(1.0, rect.Width - AnnotationLayoutHelper.TextContentInset);
        var lines = WrapTextLines(gfx, text, font, maxWidth);
        if (lines.Count == 0)
        {
            return;
        }

        var lineHeight = font.Size * AnnotationLayoutHelper.TextLineHeightFactor;
        var totalHeight = lines.Count * lineHeight;
        var startY = rect.Y + Math.Max(0.0, (rect.Height - totalHeight) / 2.0);

        for (var i = 0; i < lines.Count; i++)
        {
            var lineRect = new XRect(rect.X, startY + (i * lineHeight), rect.Width, lineHeight);
            gfx.DrawString(lines[i], font, brush, lineRect, XStringFormats.TopLeft);
        }
    }

    private static void EmbedEditableAnnotations(PdfDocument outputDocument, IReadOnlyList<PdfPageModel> pages)
    {
        var payload = AnnotationStore.SerializeEmbeddedPayload(pages);
        var streamDict = new PdfDictionary(outputDocument);
        streamDict.CreateStream(payload);
        outputDocument.Internals.AddObject(streamDict);
        outputDocument.Internals.Catalog.Elements[AnnotationStore.EmbeddedCatalogKey] = streamDict.Reference;
    }

    private static List<string> WrapTextLines(XGraphics gfx, string text, XFont font, double maxWidth)
    {
        var lines = new List<string>();
        var normalized = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        var paragraphs = normalized.Split('\n');

        foreach (var paragraph in paragraphs)
        {
            if (paragraph.Length == 0)
            {
                lines.Add(string.Empty);
                continue;
            }

            var start = 0;
            while (start < paragraph.Length)
            {
                var remaining = paragraph.Length - start;
                if (gfx.MeasureString(paragraph.Substring(start, remaining), font).Width <= maxWidth)
                {
                    lines.Add(paragraph[start..]);
                    break;
                }

                // 二分搜尋單行可容納的最大字元數，將複雜度從 O(n^2) 降至 O(n log k)
                var low = 1;
                var high = remaining;
                var best = 1;
                while (low <= high)
                {
                    var mid = low + ((high - low) / 2);
                    var width = gfx.MeasureString(paragraph.Substring(start, mid), font).Width;
                    if (width <= maxWidth)
                    {
                        best = mid;
                        low = mid + 1;
                    }
                    else
                    {
                        high = mid - 1;
                    }
                }

                lines.Add(paragraph.Substring(start, best));
                start += best;
            }
        }

        return lines;
    }

    private PdfDocument OpenForImport(string filePath)
    {
        var password = _passwordStore?.GetPassword(filePath);
        try
        {
            return string.IsNullOrEmpty(password)
                ? PdfReader.Open(filePath, PdfDocumentOpenMode.Import)
                : PdfReader.Open(filePath, password, PdfDocumentOpenMode.Import);
        }
        catch (PdfReaderException ex) when (IsPasswordError(ex))
        {
            throw new PdfPasswordRequiredException(
                filePath,
                isIncorrectPassword: !string.IsNullOrEmpty(password),
                ex);
        }
    }

    private static bool IsPasswordError(PdfReaderException ex)
    {
        var message = ex.Message;
        return message.Contains("password", StringComparison.OrdinalIgnoreCase)
            || message.Contains("encrypted", StringComparison.OrdinalIgnoreCase);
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
