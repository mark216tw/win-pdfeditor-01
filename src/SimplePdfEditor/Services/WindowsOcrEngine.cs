using System.Runtime.InteropServices.WindowsRuntime;
using Com.Mark.SimplePdfEditor.Helpers;
using Com.Mark.SimplePdfEditor.Models;
using Microsoft.Extensions.Logging;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace Com.Mark.SimplePdfEditor.Services;

/// <summary>
/// 以 Windows 11 內建 <see cref="OcrEngine"/> 實作零依賴離線 OCR 引擎。
/// </summary>
public sealed class WindowsOcrEngine : IOcrEngine
{
    private readonly ILogger<WindowsOcrEngine> _logger;

    public WindowsOcrEngine(ILogger<WindowsOcrEngine> logger)
    {
        _logger = logger;
    }

    public int MaxImageDimension => (int)OcrEngine.MaxImageDimension;

    public IReadOnlyList<OcrLanguageOption> GetAvailableLanguages()
    {
        try
        {
            return OcrEngine.AvailableRecognizerLanguages
                .Select(lang => new OcrLanguageOption(lang.LanguageTag, lang.DisplayName))
                .OrderBy(option => option.DisplayName, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "無法列舉 Windows OCR 可用語言。");
            return [];
        }
    }

    public async Task<OcrRecognitionResult> RecognizeBgraAsync(
        byte[] bgraPixels,
        int width,
        int height,
        string? languageTag = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(bgraPixels);
        if (width <= 0 || height <= 0)
        {
            return OcrRecognitionResult.Empty(languageTag: languageTag ?? string.Empty);
        }

        if (bgraPixels.Length < width * height * 4)
        {
            throw new ArgumentException("像素資料長度不足。", nameof(bgraPixels));
        }

        cancellationToken.ThrowIfCancellationRequested();

        var engine = CreateEngine(languageTag);
        if (engine is null)
        {
            throw new InvalidOperationException("系統未安裝可用的 Windows OCR 語言包。請前往「Windows 設定 → 時間與語言 → 語言與地區」安裝對應語言。");
        }

        using var bitmap = SoftwareBitmap.CreateCopyFromBuffer(
            bgraPixels.AsBuffer(),
            BitmapPixelFormat.Bgra8,
            width,
            height,
            BitmapAlphaMode.Premultiplied);

        var ocrResult = await engine.RecognizeAsync(bitmap).AsTask(cancellationToken).ConfigureAwait(false);
        var resolvedTag = engine.RecognizerLanguage?.LanguageTag ?? languageTag ?? string.Empty;

        if (ocrResult.Lines.Count == 0)
        {
            return OcrRecognitionResult.Empty(languageTag: resolvedTag);
        }

        var lines = new List<OcrTextLine>(ocrResult.Lines.Count);
        var formattedLines = new List<string>(ocrResult.Lines.Count);
        foreach (var line in ocrResult.Lines)
        {
            var normalizedText = OcrTextFormattingHelper.NormalizeLineText(line.Text);
            if (string.IsNullOrEmpty(normalizedText))
            {
                continue;
            }

            var bounds = ComputeLineNormalizedBounds(line, width, height);
            lines.Add(new OcrTextLine(normalizedText, bounds));
            formattedLines.Add(normalizedText);
        }

        return new OcrRecognitionResult
        {
            Text = string.Join(Environment.NewLine, formattedLines),
            Lines = lines,
            LanguageTag = resolvedTag
        };
    }

    private OcrEngine? CreateEngine(string? languageTag)
    {
        if (!string.IsNullOrWhiteSpace(languageTag))
        {
            try
            {
                var requested = new Language(languageTag.Trim());
                if (OcrEngine.IsLanguageSupported(requested))
                {
                    var specific = OcrEngine.TryCreateFromLanguage(requested);
                    if (specific is not null)
                    {
                        return specific;
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "建立指定語言（{LanguageTag}）的 OCR 引擎失敗，改用系統預設語言。", languageTag);
            }
        }

        var profileEngine = OcrEngine.TryCreateFromUserProfileLanguages();
        if (profileEngine is not null)
        {
            return profileEngine;
        }

        var fallbackLanguage = OcrEngine.AvailableRecognizerLanguages.FirstOrDefault();
        return fallbackLanguage is not null
            ? OcrEngine.TryCreateFromLanguage(fallbackLanguage)
            : null;
    }

    private static NormalizedRect ComputeLineNormalizedBounds(OcrLine line, int imageWidth, int imageHeight)
    {
        if (line.Words.Count == 0 || imageWidth <= 0 || imageHeight <= 0)
        {
            return default;
        }

        var minLeft = double.MaxValue;
        var minTop = double.MaxValue;
        var maxRight = double.MinValue;
        var maxBottom = double.MinValue;

        foreach (var word in line.Words)
        {
            var rect = word.BoundingRect;
            minLeft = Math.Min(minLeft, rect.X);
            minTop = Math.Min(minTop, rect.Y);
            maxRight = Math.Max(maxRight, rect.X + rect.Width);
            maxBottom = Math.Max(maxBottom, rect.Y + rect.Height);
        }

        var x = Math.Clamp(minLeft / imageWidth, 0.0, 1.0);
        var y = Math.Clamp(minTop / imageHeight, 0.0, 1.0);
        var w = Math.Clamp((maxRight - minLeft) / imageWidth, 0.0, 1.0 - x);
        var h = Math.Clamp((maxBottom - minTop) / imageHeight, 0.0, 1.0 - y);
        return new NormalizedRect(x, y, w, h);
    }
}
