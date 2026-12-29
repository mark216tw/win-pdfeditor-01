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

                // 頁面本身帶有 90／270 度旋轉時，畫面上的寬高需對調
                if (MosaicRegionHelper.NormalizeDegrees(pdfPage.Rotate) is 90 or 270)
                {
                    (width, height) = (height, width);
                }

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

    public Task<PdfSaveResult> SaveDocumentAsync(
        IReadOnlyList<PdfPageModel> pages,
        string outputPath,
        CancellationToken cancellationToken = default,
        bool flattenAnnotations = true,
        IProgress<OperationProgress>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(pages);
        if (pages.Count == 0)
        {
            throw new InvalidOperationException("文件至少需要包含一個頁面。");
        }

        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();

            var password = pages
                .Where(p => !p.IsBlankPage)
                .Select(p => _passwordStore?.GetPassword(p.SourceFilePath!))
                .FirstOrDefault(p => !string.IsNullOrEmpty(p));
            var formFieldsLost = false;

            WriteAtomically(outputPath, tempPath =>
            {
                var openedSources = new Dictionary<string, PdfDocument>(StringComparer.OrdinalIgnoreCase);
                PdfDocument? outputDocument = null;
                try
                {
                    // 頁面組成未變時直接修改原文件，可完整保留書籤、表單與文件資訊
                    outputDocument = TryOpenForModify(pages);
                    var modifyInPlace = outputDocument is not null;
                    outputDocument ??= new PdfDocument();

                    var targetPages = new Dictionary<(string Path, int Index), PdfPage>();
                    for (var i = 0; i < pages.Count; i++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        progress?.Report(new OperationProgress(i, pages.Count));
                        var pageModel = pages[i];

                        PdfPage targetPage;
                        if (modifyInPlace)
                        {
                            targetPage = outputDocument.Pages[i];
                        }
                        else if (pageModel.IsBlankPage)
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
                                formFieldsLost |= HasFormFields(sourceDoc);
                            }

                            targetPage = outputDocument.AddPage(sourceDoc.Pages[pageModel.SourcePageIndex]);
                            targetPages.TryAdd((sourcePath.ToUpperInvariant(), pageModel.SourcePageIndex), targetPage);
                        }

                        // 舊的本程式註解一律移除，下面依目前模型重新寫入
                        AppAnnotationMarker.Strip(targetPage);

                        if (pageModel.RotationDegrees != 0)
                        {
                            targetPage.Rotate = (targetPage.Rotate + pageModel.RotationDegrees) % 360;
                        }

                        if (pageModel.Annotations.Count == 0)
                        {
                            continue;
                        }

                        if (flattenAnnotations)
                        {
                            DrawAnnotations(targetPage, targetPage.Rotate, pageModel.Annotations);
                        }
                        else
                        {
                            AddStandardAnnotations(outputDocument, targetPage, pageModel.Annotations);
                        }
                    }

                    if (!modifyInPlace)
                    {
                        CopyDocumentProperties(outputDocument, openedSources, targetPages);
                    }

                    outputDocument.Internals.Catalog.Elements.Remove(AnnotationStore.EmbeddedCatalogKey);
                    if (!flattenAnnotations && pages.Any(p => p.Annotations.Count > 0))
                    {
                        EmbedEditableAnnotations(outputDocument, pages);
                    }

                    ApplyPassword(outputDocument, password);
                    progress?.Report(new OperationProgress(pages.Count, pages.Count));
                    outputDocument.Save(tempPath);

                    // 寫入期間按下取消時，仍不覆寫目標檔案
                    cancellationToken.ThrowIfCancellationRequested();
                }
                finally
                {
                    outputDocument?.Dispose();
                    foreach (var sourceDoc in openedSources.Values)
                    {
                        sourceDoc.Dispose();
                    }
                }
            });

            // 之後重新讀取輸出檔案時需要同一組密碼
            _passwordStore?.SetPassword(outputPath, password);
            return new PdfSaveResult(formFieldsLost);
        }, cancellationToken);
    }

    public Task SaveImagePagesAsync(
        IReadOnlyList<ImagePdfPage> pages,
        string outputPath,
        string? password = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pages);
        if (pages.Count == 0)
        {
            throw new InvalidOperationException("文件至少需要包含一個頁面。");
        }

        return Task.Run(() =>
        {
            WriteAtomically(outputPath, tempPath =>
            {
                using var document = new PdfDocument();
                foreach (var pageImage in pages)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var page = document.AddPage();
                    page.Width = XUnit.FromPoint(pageImage.WidthPoints);
                    page.Height = XUnit.FromPoint(pageImage.HeightPoints);
                    using var gfx = XGraphics.FromPdfPage(page);
                    using var stream = new MemoryStream(pageImage.ImageBytes, writable: false);
                    using var image = XImage.FromStream(stream);
                    gfx.DrawImage(image, 0, 0, pageImage.WidthPoints, pageImage.HeightPoints);
                }

                ApplyPassword(document, password);
                document.Save(tempPath);
            });
            _passwordStore?.SetPassword(outputPath, password);
        }, cancellationToken);
    }

    private void WriteAtomically(string outputPath, Action<string> write)
    {
        var directory = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var tempPath = Path.Combine(
            string.IsNullOrEmpty(directory) ? Path.GetTempPath() : directory,
            $".{Path.GetFileName(outputPath)}.{Guid.NewGuid():N}.tmp");
        try
        {
            write(tempPath);
            File.Move(tempPath, outputPath, overwrite: true);
        }
        catch (OperationCanceledException)
        {
            TryDeleteFile(tempPath);
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "儲存 PDF 至 {OutputPath} 失敗。", outputPath);
            TryDeleteFile(tempPath);
            throw;
        }
    }

    private static void ApplyPassword(PdfDocument document, string? password)
    {
        if (string.IsNullOrEmpty(password))
        {
            return;
        }

        document.SecuritySettings.UserPassword = password;
        document.SecuritySettings.OwnerPassword = password;
    }

    /// <summary>頁面與單一來源文件完全一一對應時，開啟該文件以便原地修改。</summary>
    private PdfDocument? TryOpenForModify(IReadOnlyList<PdfPageModel> pages)
    {
        var sourcePath = pages[0].SourceFilePath;
        for (var i = 0; i < pages.Count; i++)
        {
            if (pages[i].IsBlankPage
                || pages[i].SourcePageIndex != i
                || !string.Equals(pages[i].SourceFilePath, sourcePath, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }
        }

        try
        {
            var password = _passwordStore?.GetPassword(sourcePath!);
            var document = string.IsNullOrEmpty(password)
                ? PdfReader.Open(sourcePath!, PdfDocumentOpenMode.Modify)
                : PdfReader.Open(sourcePath!, password, PdfDocumentOpenMode.Modify);
            if (document.PageCount == pages.Count)
            {
                return document;
            }

            document.Dispose();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "無法原地修改 PDF，改以逐頁複製：{SourcePath}", sourcePath);
        }

        return null;
    }

    private static bool HasFormFields(PdfDocument document) =>
        document.Internals.Catalog.Elements.GetDictionary("/AcroForm")?.Elements.GetArray("/Fields")?.Elements.Count > 0;

    /// <summary>逐頁複製時，另外帶入文件資訊與書籤。</summary>
    private void CopyDocumentProperties(
        PdfDocument output,
        Dictionary<string, PdfDocument> sources,
        Dictionary<(string Path, int Index), PdfPage> targetPages)
    {
        var isFirst = true;
        foreach (var (path, source) in sources)
        {
            try
            {
                if (isFirst)
                {
                    output.Info.Title = source.Info.Title;
                    output.Info.Author = source.Info.Author;
                    output.Info.Subject = source.Info.Subject;
                    output.Info.Keywords = source.Info.Keywords;
                    isFirst = false;
                }

                var pageMap = new Dictionary<PdfPage, PdfPage>();
                for (var i = 0; i < source.PageCount; i++)
                {
                    if (targetPages.TryGetValue((path.ToUpperInvariant(), i), out var target))
                    {
                        pageMap[source.Pages[i]] = target;
                    }
                }

                CopyOutlines(source.Outlines, output.Outlines, pageMap, depth: 0);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "複製書籤或文件資訊失敗：{SourcePath}", path);
            }
        }
    }

    private static void CopyOutlines(
        PdfOutlineCollection source,
        PdfOutlineCollection target,
        Dictionary<PdfPage, PdfPage> pageMap,
        int depth)
    {
        if (depth > 32)
        {
            return;
        }

        foreach (var outline in source)
        {
            if (outline.DestinationPage is { } sourcePage && pageMap.TryGetValue(sourcePage, out var page))
            {
                var copy = target.Add(outline.Title, page, outline.Opened);
                CopyOutlines(outline.Outlines, copy.Outlines, pageMap, depth + 1);
            }
            else
            {
                // 目的頁已被刪除：子書籤上移一層
                CopyOutlines(outline.Outlines, target, pageMap, depth + 1);
            }
        }
    }

    public Task MergeFilesAsync(
        IReadOnlyList<string> inputFilePaths,
        string outputPath,
        CancellationToken cancellationToken = default,
        IProgress<OperationProgress>? progress = null)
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
                    var completed = 0;
                    foreach (var inputPath in inputFilePaths)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        progress?.Report(new OperationProgress(completed++, inputFilePaths.Count));
                        using var sourceDoc = OpenForImport(inputPath);
                        for (var i = 0; i < sourceDoc.PageCount; i++)
                        {
                            // 合併後不再保留可編輯資料，讓既有註解成為一般註解以免被隱藏
                            AppAnnotationMarker.Unmark(outputDocument.AddPage(sourceDoc.Pages[i]));
                        }
                    }

                    progress?.Report(new OperationProgress(inputFilePaths.Count, inputFilePaths.Count));
                    outputDocument.Save(tempPath);
                }

                cancellationToken.ThrowIfCancellationRequested();
                File.Move(tempPath, outputPath, overwrite: true);
            }
            catch (OperationCanceledException)
            {
                TryDeleteFile(tempPath);
                throw;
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

    private static void DrawAnnotations(PdfPage page, int totalRotation, IReadOnlyList<PageAnnotation> annotations)
    {
        using var gfx = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append);
        var rawWidth = page.Width.Point;
        var rawHeight = page.Height.Point;
        var rotation = MosaicRegionHelper.NormalizeDegrees(totalRotation);
        var pageWidth = rotation is 90 or 270 ? rawHeight : rawWidth;
        var pageHeight = rotation is 90 or 270 ? rawWidth : rawHeight;

        var rootState = gfx.Save();
        try
        {
            ApplyVisualSpaceTransform(gfx, rawWidth, rawHeight, rotation);

            foreach (var annotation in annotations)
            {
                var x = annotation.NormalizedX * pageWidth;
                var y = annotation.NormalizedY * pageHeight;
                var w = Math.Max(8.0, annotation.NormalizedWidth * pageWidth);
                var h = Math.Max(8.0, annotation.NormalizedHeight * pageHeight);
                var rect = new XRect(x, y, w, h);
                var contentState = gfx.Save();
                try
                {
                    // 文字、圖片與線條隨頁面旋轉：以框中心旋轉，再以旋轉前的寬高繪製
                    var contentRotation = annotation.Kind is AnnotationKind.Ink or AnnotationKind.Watermark
                        ? 0
                        : MosaicRegionHelper.NormalizeDegrees(annotation.ContentRotation);
                    if (contentRotation != 0)
                    {
                        if (contentRotation is 90 or 270)
                        {
                            (w, h) = (h, w);
                        }

                        gfx.TranslateTransform(x + (rect.Width / 2.0), y + (rect.Height / 2.0));
                        gfx.RotateTransform(contentRotation);
                        rect = new XRect(-w / 2.0, -h / 2.0, w, h);
                    }

                    DrawAnnotation(gfx, annotation, rect, pageWidth, pageHeight);
                }
                finally
                {
                    gfx.Restore(contentState);
                }
            }
        }
        finally
        {
            gfx.Restore(rootState);
        }
    }

    private static void DrawAnnotation(
        XGraphics gfx,
        PageAnnotation annotation,
        XRect rect,
        double pageWidth,
        double pageHeight)
    {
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

            case AnnotationKind.Underline:
            case AnnotationKind.Strikethrough:
                var lineThickness = MarkupLineHelper.GetThickness(rect.Height);
                var lineTop = rect.Y + MarkupLineHelper.GetTop(annotation.Kind, rect.Height);
                gfx.DrawRectangle(new XSolidBrush(xColor), new XRect(rect.X, lineTop, rect.Width, lineThickness));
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

    /// <summary>把每個標註寫成帶外觀串流的標準 PDF 註解，讓其他閱讀器也能顯示與列印。</summary>
    private static void AddStandardAnnotations(
        PdfDocument document,
        PdfPage page,
        IReadOnlyList<PageAnnotation> annotations)
    {
        var rotation = MosaicRegionHelper.NormalizeDegrees(page.Rotate);
        var mediaBox = page.MediaBox;
        var list = page.Elements.GetArray("/Annots");
        if (list is null)
        {
            list = new PdfArray(document);
            page.Elements["/Annots"] = list;
        }

        foreach (var annotation in annotations)
        {
            // 在暫時頁面上繪製單一標註，再把內容搬進 Form XObject 作為註解外觀
            var scratch = document.AddPage();
            scratch.MediaBox = mediaBox;
            DrawAnnotations(scratch, rotation, [annotation]);

            using var content = new MemoryStream();
            for (var i = 0; i < scratch.Contents.Elements.Count; i++)
            {
                if (scratch.Contents.Elements.GetDictionary(i)?.Stream?.Value is { } bytes)
                {
                    content.Write(bytes);
                    content.WriteByte((byte)'\n');
                }
            }

            var bounds = GetAppearanceBounds(annotation, mediaBox, rotation);
            var group = new PdfDictionary(document);
            group.Elements["/S"] = new PdfName("/Transparency");

            var form = new PdfDictionary(document);
            form.Elements["/Type"] = new PdfName("/XObject");
            form.Elements["/Subtype"] = new PdfName("/Form");
            form.Elements["/BBox"] = new PdfRectangle(bounds.TopLeft, bounds.BottomRight);
            form.Elements["/Group"] = group;
            if (scratch.Elements["/Resources"] is { } resources)
            {
                form.Elements["/Resources"] = resources;
            }

            form.CreateStream(content.ToArray());
            document.Internals.AddObject(form);
            document.Pages.Remove(scratch);

            var appearance = new PdfDictionary(document);
            appearance.Elements["/N"] = form.Reference;

            var stamp = new PdfDictionary(document);
            stamp.Elements["/Type"] = new PdfName("/Annot");
            stamp.Elements["/Subtype"] = new PdfName("/Stamp");
            stamp.Elements["/Rect"] = new PdfRectangle(bounds.TopLeft, bounds.BottomRight);
            stamp.Elements["/F"] = new PdfInteger(4); // 列印時一併輸出
            stamp.Elements["/NM"] = new PdfString(annotation.Id.ToString("N"));
            stamp.Elements[AppAnnotationMarker.Key] = new PdfBoolean(true);
            stamp.Elements["/AP"] = appearance;
            stamp.Elements["/P"] = page.Reference;
            if (!string.IsNullOrEmpty(annotation.Text))
            {
                stamp.Elements["/Contents"] = new PdfString(annotation.Text, PdfStringEncoding.Unicode);
            }

            document.Internals.AddObject(stamp);
            list.Elements.Add(stamp.Reference!);
        }
    }

    /// <summary>計算註解外框（PDF 使用者座標）。</summary>
    private static XRect GetAppearanceBounds(PageAnnotation annotation, PdfRectangle mediaBox, int rotation)
    {
        var rawWidth = mediaBox.Width;
        var rawHeight = mediaBox.Height;
        var fullPage = new XRect(mediaBox.X1, mediaBox.Y1, rawWidth, rawHeight);
        if (annotation.Kind == AnnotationKind.Watermark || mediaBox.X1 != 0 || mediaBox.Y1 != 0)
        {
            return fullPage;
        }

        var swap = rotation is 90 or 270;
        var pageWidth = swap ? rawHeight : rawWidth;
        var pageHeight = swap ? rawWidth : rawHeight;

        var left = annotation.NormalizedX;
        var top = annotation.NormalizedY;
        var right = left + annotation.NormalizedWidth;
        var bottom = top + annotation.NormalizedHeight;
        if (annotation.Kind == AnnotationKind.Ink && annotation.StrokePoints.Count > 0)
        {
            left = annotation.StrokePoints.Min(p => p.X);
            top = annotation.StrokePoints.Min(p => p.Y);
            right = annotation.StrokePoints.Max(p => p.X);
            bottom = annotation.StrokePoints.Max(p => p.Y);
        }

        // 文字可能超出框線，外框多留一些空間避免被裁切
        var padding = annotation.Kind == AnnotationKind.Text
            ? Math.Max(4.0, annotation.FontSize * 1.5)
            : Math.Max(4.0, annotation.StrokeThickness);
        var x1 = (left * pageWidth) - padding;
        var y1 = (top * pageHeight) - padding;
        var x2 = Math.Max(right * pageWidth, (left * pageWidth) + 8.0) + padding;
        var y2 = Math.Max(bottom * pageHeight, (top * pageHeight) + 8.0) + padding;

        XPoint ToUser(double x, double y)
        {
            var (u, v) = rotation switch
            {
                90 => (y, rawHeight - x),
                180 => (rawWidth - x, rawHeight - y),
                270 => (rawWidth - y, x),
                _ => (x, y)
            };
            return new XPoint(u, rawHeight - v);
        }

        return new XRect(ToUser(x1, y1), ToUser(x2, y2));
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
