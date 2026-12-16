using Com.Mark.SimplePdfEditor.Helpers;
using Com.Mark.SimplePdfEditor.Models;
using Com.Mark.SimplePdfEditor.Services;
using Microsoft.Extensions.Logging.Abstractions;

namespace Com.Mark.SimplePdfEditor.Tests;

public sealed class PdfOcrTests
{
    [Theory]
    [InlineData("簡 單 編 輯 器", "簡單編輯器")]
    [InlineData("簡 單 PDF 編 輯 器", "簡單 PDF 編輯器")]
    [InlineData("Hello   World  2026", "Hello World 2026")]
    [InlineData("  第一行 ， 測試 ！  ", "第一行，測試！")]
    [InlineData("   ", "")]
    public void OcrTextFormattingHelper_NormalizeLineText_HandlesCjkAndLatin(string raw, string expected)
    {
        var actual = OcrTextFormattingHelper.NormalizeLineText(raw);
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void OcrTextFormattingHelper_CombineDocumentPages_SkipsEmptyAndFormatsHeaders()
    {
        var pages = new List<(int PageNumber, string Text)>
        {
            (1, "第一頁內容"),
            (2, "   "),
            (3, "第三頁內容")
        };

        var combined = OcrTextFormattingHelper.CombineDocumentPages(pages, "===== 第 {0} 頁 =====");

        var expected =
            $"===== 第 1 頁 ====={Environment.NewLine}第一頁內容{Environment.NewLine}{Environment.NewLine}" +
            $"===== 第 3 頁 ====={Environment.NewLine}第三頁內容";
        Assert.Equal(expected, combined);
    }

    [Fact]
    public void OcrImageHelper_CalculateRenderWidth_RespectsMaxDimensionForPortraitPage()
    {
        // A4 直向頁面（595 x 842，高寬比約 1.415），maxImageDimension = 2000 時寬度上限應 <= 1413
        var smallRegion = new NormalizedRect(0.1, 0.1, 0.2, 0.2);
        var width = OcrImageHelper.CalculateRenderWidth(smallRegion, 595.0, 842.0, maxImageDimension: 2000);

        Assert.InRange(width, 1200u, 1414u);
    }

    [Fact]
    public void OcrImageHelper_CropAndOrientBgra_CropsAndRotatesCorrectly()
    {
        // 建立 4x2 BGRA 測試影像，每個像素以 (x, y) 編碼
        const int pageW = 4;
        const int pageH = 2;
        var pixels = new byte[pageW * pageH * 4];
        for (var y = 0; y < pageH; y++)
        {
            for (var x = 0; x < pageW; x++)
            {
                var offset = (y * pageW + x) * 4;
                pixels[offset] = (byte)(x + 1);
                pixels[offset + 1] = (byte)(y + 1);
                pixels[offset + 2] = 0;
                pixels[offset + 3] = 255;
            }
        }

        // 裁切右半邊 (2x2)，旋轉 90°
        var sourceRect = new NormalizedRect(0.5, 0.0, 0.5, 1.0);
        var (cropped, w, h) = OcrImageHelper.CropAndOrientBgra(pixels, pageW, pageH, sourceRect, rotationDegrees: 90);

        Assert.Equal(2, w);
        Assert.Equal(2, h);
        Assert.Equal(2 * 2 * 4, cropped.Length);
    }

    [Fact]
    public async Task PdfOcrService_RecognizeRegionAsync_CropsAndPassesLanguageToEngine()
    {
        var fakeRender = new FakePdfRenderService(width: 200, height: 100);
        var fakeEngine = new FakeOcrEngine("辨識結果");
        var service = new PdfOcrService(fakeRender, fakeEngine, NullLogger<PdfOcrService>.Instance);

        var page = new PdfPageModel
        {
            SourceFilePath = "sample.pdf",
            SourcePageIndex = 0,
            BaseWidthPoints = 600,
            BaseHeightPoints = 300,
            RotationDegrees = 0
        };

        var result = await service.RecognizeRegionAsync(
            page,
            new NormalizedRect(0.25, 0.25, 0.5, 0.5),
            languageTag: "zh-Hant");

        Assert.Equal("辨識結果", result.Text);
        Assert.Equal("zh-Hant", fakeEngine.LastLanguageTag);
        Assert.Equal(100, fakeEngine.LastWidth);
        Assert.Equal(50, fakeEngine.LastHeight);
        Assert.Equal(1, fakeRender.RenderBgraCallCount);
    }

    [Fact]
    public async Task PdfOcrService_RecognizePageAsync_BlankPageSkipsRendering()
    {
        var fakeRender = new FakePdfRenderService(width: 100, height: 100);
        var fakeEngine = new FakeOcrEngine("不應被呼叫");
        var service = new PdfOcrService(fakeRender, fakeEngine, NullLogger<PdfOcrService>.Instance);

        var blankPage = new PdfPageModel();
        var result = await service.RecognizePageAsync(blankPage);

        Assert.True(result.IsEmpty);
        Assert.Equal(0, fakeRender.RenderBgraCallCount);
        Assert.Equal(0, fakeEngine.CallCount);
    }

    [Fact]
    public async Task PdfOcrService_RecognizeDocumentAsync_ReportsProgressAndSupportsCancellation()
    {
        var fakeRender = new FakePdfRenderService(width: 100, height: 100);
        var fakeEngine = new FakeOcrEngine("頁面文字");
        var service = new PdfOcrService(fakeRender, fakeEngine, NullLogger<PdfOcrService>.Instance);

        var pages = new List<PdfPageModel>
        {
            new() { SourceFilePath = "doc.pdf", SourcePageIndex = 0 },
            new() { SourceFilePath = "doc.pdf", SourcePageIndex = 1 },
            new() { SourceFilePath = "doc.pdf", SourcePageIndex = 2 }
        };

        var progressReports = new List<OcrProgressInfo>();
        var progress = new SyncProgress<OcrProgressInfo>(info => progressReports.Add(info));

        var results = await service.RecognizeDocumentAsync(pages, "zh-Hant", progress);

        Assert.Equal(3, results.Count);
        Assert.Equal(0, results[0].PageIndex);
        Assert.Equal(2, results[2].PageIndex);
        Assert.Contains(progressReports, p => p.CompletedPages == 3 && p.TotalPages == 3);

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => service.RecognizeDocumentAsync(pages, "zh-Hant", cancellationToken: cts.Token));
    }

    [Fact]
    public void InteractionStateMachine_RunningOcr_EnforcesMutualExclusion()
    {
        var machine = new InteractionStateMachine();
        Assert.True(machine.TryEnter(InteractionMode.RunningOcr));
        Assert.True(machine.IsRunningOcr);
        Assert.False(machine.TryEnter(InteractionMode.Drawing));

        machine.Exit(InteractionMode.RunningOcr);
        Assert.True(machine.IsIdle);
        Assert.True(machine.TryEnter(InteractionMode.Drawing));
    }

    private sealed class FakePdfRenderService : IPdfRenderService
    {
        private readonly int _width;
        private readonly int _height;

        public FakePdfRenderService(int width, int height)
        {
            _width = width;
            _height = height;
        }

        public int RenderBgraCallCount { get; private set; }

        public Task<byte[]?> RenderPageAsync(
            string filePath,
            int pageIndex,
            uint targetWidthPixels,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<byte[]?>(null);

        public Task<RenderedPageBitmap?> RenderPageBgraAsync(
            string filePath,
            int pageIndex,
            uint targetWidthPixels,
            CancellationToken cancellationToken = default)
        {
            RenderBgraCallCount++;
            return Task.FromResult<RenderedPageBitmap?>(
                new RenderedPageBitmap(new byte[_width * _height * 4], _width, _height));
        }

        public void InvalidateFile(string filePath)
        {
        }
    }

    private sealed class FakeOcrEngine : IOcrEngine
    {
        private readonly string _textToReturn;

        public FakeOcrEngine(string textToReturn)
        {
            _textToReturn = textToReturn;
        }

        public int MaxImageDimension => 4096;

        public int CallCount { get; private set; }

        public int LastWidth { get; private set; }

        public int LastHeight { get; private set; }

        public string? LastLanguageTag { get; private set; }

        public IReadOnlyList<OcrLanguageOption> GetAvailableLanguages() =>
            [new("zh-Hant", "中文（繁體）"), new("en-US", "English (United States)")];

        public Task<OcrRecognitionResult> RecognizeBgraAsync(
            byte[] bgraPixels,
            int width,
            int height,
            string? languageTag = null,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            CallCount++;
            LastWidth = width;
            LastHeight = height;
            LastLanguageTag = languageTag;

            return Task.FromResult(new OcrRecognitionResult
            {
                Text = _textToReturn,
                LanguageTag = languageTag ?? string.Empty
            });
        }
    }

    private sealed class SyncProgress<T>(Action<T> handler) : IProgress<T>
    {
        public void Report(T value) => handler(value);
    }
}
