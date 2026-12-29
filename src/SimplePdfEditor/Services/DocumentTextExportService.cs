using System.Text;
using Com.Mark.SimplePdfEditor.Helpers;
using Com.Mark.SimplePdfEditor.Models;
using Microsoft.Extensions.Logging;

namespace Com.Mark.SimplePdfEditor.Services;

public sealed class DocumentTextExportService : IDocumentTextExportService
{
    private const string PageHeadingResourceKey = "TextExportPageHeadingFormat";
    private const string DefaultTitleResourceKey = "TextExportDefaultTitle";

    private readonly IPdfTextService _pdfTextService;
    private readonly IResourceService _resourceService;
    private readonly ILogger<DocumentTextExportService> _logger;

    public DocumentTextExportService(
        IPdfTextService pdfTextService,
        IResourceService resourceService,
        ILogger<DocumentTextExportService> logger)
    {
        _pdfTextService = pdfTextService;
        _resourceService = resourceService;
        _logger = logger;
    }

    public async Task<PreparedTextExport> PrepareAsync(
        IReadOnlyList<PdfPageModel> pages,
        IReadOnlyList<int> pageIndices,
        string? documentTitle,
        TextExportFormat format,
        CancellationToken cancellationToken = default,
        IProgress<OperationProgress>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(pages);
        ArgumentNullException.ThrowIfNull(pageIndices);
        if (!Enum.IsDefined(format))
        {
            throw new ArgumentOutOfRangeException(nameof(format), format, "不支援的文字匯出格式。");
        }

        var selectedIndices = pageIndices
            .Where(index => index >= 0 && index < pages.Count)
            .Distinct()
            .Order()
            .ToArray();

        var textPages = new List<TextExportPage>(selectedIndices.Length);
        var completed = 0;
        foreach (var pageIndex in selectedIndices)
        {
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report(new OperationProgress(completed++, selectedIndices.Length));
            var page = pages[pageIndex];
            if (page.IsBlankPage)
            {
                continue;
            }

            var text = await _pdfTextService.GetPageTextAsync(page, cancellationToken).ConfigureAwait(false);
            var normalized = NormalizeText(text);
            if (normalized.Length == 0)
            {
                continue;
            }

            textPages.Add(new TextExportPage(pageIndex + 1, normalized));
        }

        if (textPages.Count == 0)
        {
            return new PreparedTextExport
            {
                Format = format,
                Content = string.Empty,
                SelectedPageCount = selectedIndices.Length,
                ExportedPageCount = 0
            };
        }

        var title = ResolveResourceString(DefaultTitleResourceKey, "文件");
        if (!string.IsNullOrWhiteSpace(documentTitle))
        {
            title = documentTitle.Trim();
        }

        var headingFormat = ResolveResourceString(PageHeadingResourceKey, "第 {0} 頁");
        var content = DocumentTextFormatter.Format(title, textPages, format, headingFormat);
        return new PreparedTextExport
        {
            Format = format,
            Content = content,
            SelectedPageCount = selectedIndices.Length,
            ExportedPageCount = textPages.Count
        };
    }

    public async Task WriteAsync(
        PreparedTextExport prepared,
        string outputPath,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(prepared);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        if (!prepared.HasText)
        {
            throw new InvalidOperationException("沒有可寫入的匯出內容。");
        }

        var encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: prepared.Format == TextExportFormat.Txt);
        await File.WriteAllTextAsync(outputPath, prepared.Content, encoding, cancellationToken).ConfigureAwait(false);
        _logger.LogInformation(
            "已匯出文字檔：{OutputPath}（格式：{Format}，頁數：{PageCount}）",
            outputPath,
            prepared.Format,
            prepared.ExportedPageCount);
    }

    private string ResolveResourceString(string key, string fallback)
    {
        var value = _resourceService.GetString(key);
        return string.IsNullOrWhiteSpace(value) || string.Equals(value, key, StringComparison.Ordinal)
            ? fallback
            : value;
    }

    private static string NormalizeText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        return text
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Trim();
    }
}
