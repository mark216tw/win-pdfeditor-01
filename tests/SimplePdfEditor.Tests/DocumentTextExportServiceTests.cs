using Com.Mark.SimplePdfEditor.Models;
using Com.Mark.SimplePdfEditor.Services;
using Microsoft.Extensions.Logging.Abstractions;

namespace Com.Mark.SimplePdfEditor.Tests;

public sealed class DocumentTextExportServiceTests
{
    [Fact]
    public async Task PrepareAsync_UsesSelectedPagesInDocumentOrderAndActualPageNumbers()
    {
        var pages = new[]
        {
            CreatePage(0),
            CreatePage(1),
            CreatePage(2),
            CreatePage(3)
        };
        var textService = new FakePdfTextService(new Dictionary<Guid, string>
        {
            [pages[0].Id] = "A",
            [pages[1].Id] = "   ",
            [pages[2].Id] = "C",
            [pages[3].Id] = "D"
        });
        var service = CreateService(textService);

        var result = await service.PrepareAsync(
            pages,
            [3, 0, 2, 0],
            "report",
            TextExportFormat.Markdown);

        Assert.True(result.HasText);
        Assert.Equal(TextExportFormat.Markdown, result.Format);
        Assert.Equal(3, result.SelectedPageCount);
        Assert.Equal(3, result.ExportedPageCount);
        Assert.DoesNotContain("第 2 頁", result.Content);

        var page1Index = result.Content.IndexOf("## 第 1 頁", StringComparison.Ordinal);
        var page3Index = result.Content.IndexOf("## 第 3 頁", StringComparison.Ordinal);
        var page4Index = result.Content.IndexOf("## 第 4 頁", StringComparison.Ordinal);
        Assert.True(page1Index >= 0);
        Assert.True(page3Index > page1Index);
        Assert.True(page4Index > page3Index);
        Assert.Contains("A", result.Content);
        Assert.Contains("C", result.Content);
        Assert.Contains("D", result.Content);
    }

    [Fact]
    public async Task PrepareAsync_WhenSelectedPagesHaveNoText_ReturnsEmptyResult()
    {
        var pages = new[]
        {
            new PdfPageModel(),
            CreatePage(0),
            CreatePage(1)
        };
        var textService = new FakePdfTextService(new Dictionary<Guid, string>
        {
            [pages[1].Id] = " \r\n ",
            [pages[2].Id] = string.Empty
        });
        var service = CreateService(textService);

        var result = await service.PrepareAsync(
            pages,
            [0, 1, 2],
            "scan",
            TextExportFormat.Html);

        Assert.False(result.HasText);
        Assert.Equal(string.Empty, result.Content);
        Assert.Equal(3, result.SelectedPageCount);
        Assert.Equal(0, result.ExportedPageCount);
    }

    [Fact]
    public async Task PrepareAsync_WhenTitleMissing_UsesDefaultTitle()
    {
        var page = CreatePage(0);
        var textService = new FakePdfTextService(new Dictionary<Guid, string>
        {
            [page.Id] = "內容"
        });
        var service = CreateService(textService);

        var result = await service.PrepareAsync([page], [0], null, TextExportFormat.Html);

        Assert.Contains("<title>文件</title>", result.Content);
        Assert.Contains("<h2>第 1 頁</h2>", result.Content);
    }

    [Theory]
    [InlineData(TextExportFormat.Txt, true)]
    [InlineData(TextExportFormat.Markdown, false)]
    [InlineData(TextExportFormat.Html, false)]
    public async Task WriteAsync_UsesExpectedUtf8Bom(TextExportFormat format, bool expectBom)
    {
        var tempDirectory = Path.Combine(Path.GetTempPath(), "SimplePdfEditorTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDirectory);
        try
        {
            var service = CreateService(new FakePdfTextService(new Dictionary<Guid, string>()));
            var prepared = new PreparedTextExport
            {
                Format = format,
                Content = "中文內容\n",
                SelectedPageCount = 1,
                ExportedPageCount = 1
            };
            var outputPath = Path.Combine(tempDirectory, $"output{GetExtension(format)}");

            await service.WriteAsync(prepared, outputPath);

            var bytes = await File.ReadAllBytesAsync(outputPath);
            var hasBom = bytes.Length >= 3
                && bytes[0] == 0xEF
                && bytes[1] == 0xBB
                && bytes[2] == 0xBF;
            Assert.Equal(expectBom, hasBom);
            Assert.Equal("中文內容\n", await File.ReadAllTextAsync(outputPath));
        }
        finally
        {
            Directory.Delete(tempDirectory, recursive: true);
        }
    }

    [Fact]
    public async Task WriteAsync_WithoutText_ThrowsInvalidOperationException()
    {
        var service = CreateService(new FakePdfTextService(new Dictionary<Guid, string>()));
        var prepared = new PreparedTextExport
        {
            Format = TextExportFormat.Txt,
            Content = string.Empty,
            SelectedPageCount = 1,
            ExportedPageCount = 0
        };
        var outputPath = Path.Combine(Path.GetTempPath(), $"SimplePdfEditor_{Guid.NewGuid():N}.txt");

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.WriteAsync(prepared, outputPath));
        Assert.False(File.Exists(outputPath));
    }

    private static string GetExtension(TextExportFormat format) => format switch
    {
        TextExportFormat.Markdown => ".md",
        TextExportFormat.Html => ".html",
        _ => ".txt"
    };

    private static PdfPageModel CreatePage(int sourcePageIndex) => new()
    {
        SourceFilePath = "sample.pdf",
        SourcePageIndex = sourcePageIndex
    };

    private static DocumentTextExportService CreateService(FakePdfTextService textService) =>
        new(textService, new FakeResourceService(), NullLogger<DocumentTextExportService>.Instance);

    private sealed class FakePdfTextService(IReadOnlyDictionary<Guid, string> texts) : IPdfTextService
    {
        public Task<IReadOnlyList<PdfSearchMatch>> SearchAsync(
            IReadOnlyList<PdfPageModel> pages,
            string query,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<PdfSearchMatch>>([]);

        public Task<string> GetPageTextAsync(PdfPageModel page, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(texts.GetValueOrDefault(page.Id, string.Empty));
        }

        public Task<PdfTextPage?> GetTextPageAsync(PdfPageModel page, CancellationToken cancellationToken = default) =>
            Task.FromResult<PdfTextPage?>(null);

        public Task<string> GetTextInRegionAsync(
            PdfPageModel page,
            Helpers.NormalizedRect visualRegion,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(string.Empty);

        public void InvalidateFile(string filePath)
        {
        }
    }

    private sealed class FakeResourceService : IResourceService
    {
        public string GetString(string key) => key switch
        {
            "TextExportPageHeadingFormat" => "第 {0} 頁",
            "TextExportDefaultTitle" => "文件",
            _ => key
        };

        public string Format(string key, params object[] args) =>
            string.Format(System.Globalization.CultureInfo.InvariantCulture, GetString(key), args);
    }
}
