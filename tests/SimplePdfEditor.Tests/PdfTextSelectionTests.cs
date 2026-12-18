using Com.Mark.SimplePdfEditor.Helpers;
using Com.Mark.SimplePdfEditor.Models;
using Com.Mark.SimplePdfEditor.Services;
using Microsoft.Extensions.Logging.Abstractions;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;
using Xunit;

namespace Com.Mark.SimplePdfEditor.Tests;

public sealed class PdfTextSelectionTests
{
    private static PdfTextPage BuildSamplePage()
    {
        // Line 1: "Hello World" at y=0.10..0.14
        // Line 2: "簡單PDF測試" at y=0.20..0.24
        var chars = new List<PdfTextCharacter>();
        var line1 = "Hello World";
        for (var i = 0; i < line1.Length; i++)
        {
            chars.Add(new PdfTextCharacter(line1[i], 0.10f + (i * 0.03f), 0.10f, 0.028f, 0.04f));
        }

        var line2 = "簡單PDF測試";
        for (var i = 0; i < line2.Length; i++)
        {
            chars.Add(new PdfTextCharacter(line2[i], 0.10f + (i * 0.04f), 0.20f, 0.038f, 0.04f));
        }

        return new PdfTextPage
        {
            PageIndex = 0,
            Text = line1 + line2,
            Characters = [.. chars]
        };
    }

    [Fact]
    public void FindCharIndexAtPoint_HitsExactCharacter_Unrotated()
    {
        var layout = PdfTextSelectionHelper.BuildVisualLayout(BuildSamplePage(), rotationDegrees: 0);

        // 'H' is at x=0.10..0.128, y=0.10..0.14
        var indexH = PdfTextSelectionHelper.FindCharIndexAtPoint(layout, 0.114, 0.12);
        // 'W' is index 6, x=0.28..0.308, y=0.10..0.14
        var indexW = PdfTextSelectionHelper.FindCharIndexAtPoint(layout, 0.294, 0.12);

        Assert.Equal(0, indexH);
        Assert.Equal(6, indexW);
    }

    [Fact]
    public void FindCharIndexAtPoint_Respects90DegreeRotation()
    {
        var layout = PdfTextSelectionHelper.BuildVisualLayout(BuildSamplePage(), rotationDegrees: 90);
        // Source char 'H' center is (0.114, 0.12).
        // Under 90° clockwise rotation, visual point is (1 - sy, sx) = (0.88, 0.114).
        var index = PdfTextSelectionHelper.FindCharIndexAtPoint(layout, 0.88, 0.114);

        Assert.True(index >= 0);
        Assert.Equal("H", PdfTextSelectionHelper.ExtractSelectedText(layout, index, index));
    }

    [Fact]
    public void FindCharIndexAtPoint_ReturnsMinusOne_WhenFarFromText()
    {
        var layout = PdfTextSelectionHelper.BuildVisualLayout(BuildSamplePage(), rotationDegrees: 0);

        var index = PdfTextSelectionHelper.FindCharIndexAtPoint(layout, 0.90, 0.90, maxDistance: 0.06);

        Assert.Equal(-1, index);
    }

    [Fact]
    public void ExtractSelectedText_SupportsForwardBackwardAndMultiLineSelection()
    {
        var layout = PdfTextSelectionHelper.BuildVisualLayout(BuildSamplePage(), rotationDegrees: 0);

        var singleLineForward = PdfTextSelectionHelper.ExtractSelectedText(layout, 0, 4);
        var singleLineBackward = PdfTextSelectionHelper.ExtractSelectedText(layout, 4, 0);
        var multiLine = PdfTextSelectionHelper.ExtractSelectedText(layout, 6, 15);

        Assert.Equal("Hello", singleLineForward);
        Assert.Equal("Hello", singleLineBackward);
        Assert.Equal($"World{Environment.NewLine}簡單PDF", multiLine);
    }

    [Fact]
    public void VisualOrderSelection_DoesNotJumpAcrossOutOfOrderPdfStream()
    {
        // PDF stream has Line 3 first, then Line 1 left, then Line 2, then Line 1 right.
        var page = new PdfTextPage
        {
            PageIndex = 0,
            Text = "FOOTERABMIDDLECD",
            Characters =
            [
                // Line 3 at y=0.80
                new PdfTextCharacter('F', 0.10f, 0.80f, 0.02f, 0.03f),
                new PdfTextCharacter('O', 0.12f, 0.80f, 0.02f, 0.03f),
                // Line 1 left at y=0.10
                new PdfTextCharacter('A', 0.10f, 0.10f, 0.02f, 0.03f),
                new PdfTextCharacter('B', 0.12f, 0.10f, 0.02f, 0.03f),
                // Line 2 at y=0.40
                new PdfTextCharacter('M', 0.10f, 0.40f, 0.02f, 0.03f),
                new PdfTextCharacter('I', 0.12f, 0.40f, 0.02f, 0.03f),
                // Line 1 right at y=0.10
                new PdfTextCharacter('C', 0.14f, 0.10f, 0.02f, 0.03f),
                new PdfTextCharacter('D', 0.16f, 0.10f, 0.02f, 0.03f)
            ]
        };

        var layout = PdfTextSelectionHelper.BuildVisualLayout(page, rotationDegrees: 0);
        var startIdx = PdfTextSelectionHelper.FindCharIndexAtPoint(layout, 0.11, 0.115);
        var endIdx = PdfTextSelectionHelper.FindCharIndexAtPoint(layout, 0.17, 0.115);

        Assert.Equal("ABCD", PdfTextSelectionHelper.ExtractSelectedText(layout, startIdx, endIdx));

        var rects = PdfTextSelectionHelper.BuildSelectionRects(layout, startIdx, endIdx);
        Assert.Single(rects);
        Assert.InRange(rects[0].Y, 0.09, 0.11);
        Assert.InRange(rects[0].Height, 0.025, 0.035);
    }

    [Fact]
    public void BuildSelectionRects_IgnoresOversizedPhantomWhitespaceAndOutlierHeight()
    {
        var page = new PdfTextPage
        {
            PageIndex = 0,
            Text = "A B C",
            Characters =
            [
                new PdfTextCharacter('A', 0.10f, 0.20f, 0.02f, 0.03f),
                // Phantom giant whitespace box (40% of page!)
                new PdfTextCharacter(' ', 0.10f, 0.05f, 0.40f, 0.40f),
                new PdfTextCharacter('B', 0.13f, 0.20f, 0.02f, 0.03f),
                // Abnormal tall glyph outlier
                new PdfTextCharacter('C', 0.15f, 0.10f, 0.02f, 0.20f)
            ]
        };

        var layout = PdfTextSelectionHelper.BuildVisualLayout(page, rotationDegrees: 0);
        var rects = PdfTextSelectionHelper.BuildSelectionRects(layout, 0, layout.CharacterCount - 1);

        Assert.Single(rects);
        Assert.True(rects[0].Height <= 0.04, $"Expected compact line highlight height, got {rects[0].Height}");
        Assert.True(rects[0].Width <= 0.10, $"Expected compact line highlight width, got {rects[0].Width}");
    }

    private static PdfTextPage BuildTwoColumnPage()
    {
        var chars = new List<PdfTextCharacter>();
        string[] leftLines = ["LEFT ONE", "LEFT TWO", "LEFT THREE"];
        string[] rightLines = ["RIGHT A", "RIGHT B", "RIGHT C"];
        for (var line = 0; line < leftLines.Length; line++)
        {
            var y = 0.10f + (line * 0.05f);
            for (var i = 0; i < leftLines[line].Length; i++)
            {
                chars.Add(new PdfTextCharacter(leftLines[line][i], 0.08f + (i * 0.015f), y, 0.014f, 0.02f));
            }

            for (var i = 0; i < rightLines[line].Length; i++)
            {
                chars.Add(new PdfTextCharacter(rightLines[line][i], 0.58f + (i * 0.015f), y, 0.014f, 0.02f));
            }
        }

        return new PdfTextPage
        {
            PageIndex = 0,
            Text = string.Concat(leftLines) + string.Concat(rightLines),
            Characters = [.. chars]
        };
    }

    [Fact]
    public void MultiColumnSelection_StaysWithinAnchorColumn()
    {
        var layout = PdfTextSelectionHelper.BuildVisualLayout(BuildTwoColumnPage(), rotationDegrees: 0);
        var anchor = PdfTextSelectionHelper.FindCharIndexAtPoint(layout, 0.085, 0.11);
        var focus = PdfTextSelectionHelper.FindCharIndexAtPoint(layout, 0.222, 0.21);

        var selected = PdfTextSelectionHelper.ExtractSelectedText(layout, anchor, focus);
        var rects = PdfTextSelectionHelper.BuildSelectionRects(layout, anchor, focus);

        Assert.Contains("LEFT ONE", selected);
        Assert.Contains("LEFT THREE", selected);
        Assert.DoesNotContain("RIGHT", selected);
        Assert.Equal(3, rects.Count);
        Assert.All(rects, r => Assert.True(r.X + r.Width < 0.50, $"Rect leaked into right column: {r.X}+{r.Width}"));
    }

    [Fact]
    public void SelectionHighlight_DoesNotExpandForWideOutlierCharacter()
    {
        var page = new PdfTextPage
        {
            PageIndex = 0,
            Text = "ABCD",
            Characters =
            [
                new PdfTextCharacter('A', 0.10f, 0.20f, 0.02f, 0.03f),
                new PdfTextCharacter('B', 0.13f, 0.20f, 0.02f, 0.03f),
                // 異常超寬但不滿足「同時超高」條件的佔位字元
                new PdfTextCharacter('C', 0.15f, 0.20f, 0.45f, 0.03f),
                new PdfTextCharacter('D', 0.18f, 0.20f, 0.02f, 0.03f)
            ]
        };

        var layout = PdfTextSelectionHelper.BuildVisualLayout(page, rotationDegrees: 0);
        var rects = PdfTextSelectionHelper.BuildSelectionRects(layout, 0, layout.CharacterCount - 1);

        Assert.Single(rects);
        Assert.True(rects[0].Width <= 0.12, $"Expected compact highlight width, got {rects[0].Width}");
    }

    [Fact]
    public void ExpandToWordRange_SelectsAsciiWordAndCjkSegment()
    {
        var layout = PdfTextSelectionHelper.BuildVisualLayout(BuildSamplePage(), rotationDegrees: 0);

        // 'l' inside "Hello" (index 2)
        var (asciiStart, asciiEnd) = PdfTextSelectionHelper.ExpandToWordRange(layout, 2);
        Assert.Equal((0, 4), (asciiStart, asciiEnd));
        Assert.Equal("Hello", PdfTextSelectionHelper.ExtractSelectedText(layout, asciiStart, asciiEnd));

        // '單' inside "簡單PDF測試" (index 12)
        var (cjkStart, cjkEnd) = PdfTextSelectionHelper.ExpandToWordRange(layout, 12);
        Assert.Equal((11, 12), (cjkStart, cjkEnd));
        Assert.Equal("簡單", PdfTextSelectionHelper.ExtractSelectedText(layout, cjkStart, cjkEnd));

        // 'D' inside "PDF" (index 14)
        var (pdfStart, pdfEnd) = PdfTextSelectionHelper.ExpandToWordRange(layout, 14);
        Assert.Equal((13, 15), (pdfStart, pdfEnd));
        Assert.Equal("PDF", PdfTextSelectionHelper.ExtractSelectedText(layout, pdfStart, pdfEnd));
    }

    [Fact]
    public void BuildSelectionRects_MergesSameLineCharactersIntoSeparateLineBoxes()
    {
        var layout = PdfTextSelectionHelper.BuildVisualLayout(BuildSamplePage(), rotationDegrees: 0);

        var rects = PdfTextSelectionHelper.BuildSelectionRects(layout, 6, 15);

        Assert.Equal(2, rects.Count);
        Assert.True(rects[0].Y < rects[1].Y);
        Assert.True(rects[0].Width > 0.10);
        Assert.True(rects[1].Width > 0.15);
    }

    [Fact]
    public void GetFullPageRange_ReturnsFirstAndLastVisibleCharacters()
    {
        var layout = PdfTextSelectionHelper.BuildVisualLayout(BuildSamplePage(), rotationDegrees: 0);

        var range = PdfTextSelectionHelper.GetFullPageRange(layout);

        Assert.NotNull(range);
        Assert.Equal((0, layout.CharacterCount - 1), range.Value);
    }

    [Fact]
    public void StyleResolver_SelectTextMode_HasNoAnnotationStyleControls()
    {
        Assert.Equal(
            AnnotationStyleFeatures.None,
            AnnotationStyleResolver.GetFeatures(EditorToolMode.SelectText));
    }

    [Fact]
    public async Task PdfiumChineseMultiLine_SelectionProducesCompactSingleLineHighlight()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "SimplePdfEditor_CjkTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var pdfPath = Path.Combine(tempDir, "cjk_multiline.pdf");
            GlobalFontSettings.FontResolver ??= new WindowsFontResolver();
            using (var doc = new PdfDocument())
            {
                var page = doc.AddPage();
                page.Width = XUnit.FromPoint(595);
                page.Height = XUnit.FromPoint(842);
                using var gfx = XGraphics.FromPdfPage(page);
                var font = new XFont(WindowsFontResolver.DefaultFontFamily, 12, XFontStyleEx.Regular);
                string[] lines =
                [
                    "第一行中文測試內容包含標準繁體中文與標點符號。",
                    "第二行中文選取測試驗證不會出現大片藍色色塊問題。",
                    "第三行繼續排列多行中文段落以模擬真實文件行距。",
                    "第四行檢查字元邊界高度與視覺行聚類是否正確分離。",
                    "第五行確認拖曳選取單行中文時反白高度維持緊湊。"
                ];
                for (var i = 0; i < lines.Length; i++)
                {
                    gfx.DrawString(lines[i], font, XBrushes.Black, new XPoint(60, 100 + (i * 15)));
                }

                doc.Save(pdfPath);
            }

            using var library = new PdfiumLibrary(NullLogger<PdfiumLibrary>.Instance);
            Assert.True(library.IsAvailable);

            using var fallbackText = new PdfTextService(NullLogger<PdfTextService>.Instance);
            using var textService = new PdfiumTextService(
                library,
                fallbackText,
                NullLogger<PdfiumTextService>.Instance);

            var pageModel = new PdfPageModel
            {
                SourceFilePath = pdfPath,
                SourcePageIndex = 0
            };

            var textPage = await textService.GetTextPageAsync(pageModel);
            Assert.NotNull(textPage);
            Assert.NotEmpty(textPage.Characters);

            var layout = PdfTextSelectionHelper.BuildVisualLayout(textPage, rotationDegrees: 0);

            var sampleCharInfo = string.Join(
                ", ",
                textPage.Characters.Take(6).Select(c => $"{c.Value}(x={c.X:F4},y={c.Y:F4},w={c.Width:F4},h={c.Height:F4})"));

            var fullRange = PdfTextSelectionHelper.GetFullPageRange(layout);
            Assert.NotNull(fullRange);
            var fullRects = PdfTextSelectionHelper.BuildSelectionRects(layout, fullRange.Value.StartIndex, fullRange.Value.EndIndex);
            var rectSummary = string.Join(
                "; ",
                fullRects.Select(r => $"[x={r.X:F4},y={r.Y:F4},w={r.Width:F4},h={r.Height:F4}]"));
            Assert.True(
                fullRects.Count == 5,
                $"Expected 5 line rects, got {fullRects.Count}: {rectSummary}. Sample chars: {sampleCharInfo}");

            // Line 2 is drawn at y=115pt on 842pt page (~0.130 normalized)
            var anchor = PdfTextSelectionHelper.FindCharIndexAtPoint(layout, 72.0 / 595.0, 110.0 / 842.0);
            var focus = PdfTextSelectionHelper.FindCharIndexAtPoint(layout, 120.0 / 595.0, 110.0 / 842.0);
            Assert.True(anchor >= 0 && focus >= 0, $"Hit test failed: anchor={anchor}, focus={focus}. Sample chars: {sampleCharInfo}");

            var rects = PdfTextSelectionHelper.BuildSelectionRects(layout, anchor, focus);
            Assert.Single(rects);
            Assert.True(
                rects[0].Height <= 0.03,
                $"Expected compact single-line highlight height <= 0.03, got {rects[0].Height:F4} (y={rects[0].Y:F4}). Sample chars: {sampleCharInfo}");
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
    public void TightChineseLinesWithTallBoxes_DoNotMergeIntoGiantBlock()
    {
        // 模擬中文字體外框較高（h=0.026）且行距緊密（每行 y 遞增 0.018）的段落：
        // 舊版聚類會因 centerDelta <= 0.65*h 與 MaxBottom 雪球效應將五整行合併成單一大色塊。
        var chars = new List<PdfTextCharacter>();
        string[] lines =
        [
            "中文第一行測試段落",
            "中文第二行選取範圍",
            "中文第三行不應合併",
            "中文第四行保持獨立",
            "中文第五行結束驗證"
        ];
        for (var line = 0; line < lines.Length; line++)
        {
            var y = 0.10f + (line * 0.018f);
            for (var i = 0; i < lines[line].Length; i++)
            {
                chars.Add(new PdfTextCharacter(lines[line][i], 0.10f + (i * 0.022f), y, 0.020f, 0.026f));
            }
        }

        var page = new PdfTextPage
        {
            PageIndex = 0,
            Text = string.Concat(lines),
            Characters = [.. chars]
        };

        var layout = PdfTextSelectionHelper.BuildVisualLayout(page, rotationDegrees: 0);

        // 選取第二行前四字（y=0.118..0.144，中心 0.131）
        var anchor = PdfTextSelectionHelper.FindCharIndexAtPoint(layout, 0.11, 0.131);
        var focus = PdfTextSelectionHelper.FindCharIndexAtPoint(layout, 0.175, 0.131);

        Assert.Equal("中文第二", PdfTextSelectionHelper.ExtractSelectedText(layout, anchor, focus));
        var rects = PdfTextSelectionHelper.BuildSelectionRects(layout, anchor, focus);
        Assert.Single(rects);
        Assert.True(rects[0].Height <= 0.032, $"Expected single-line height, got {rects[0].Height:F4}");
    }

    [Fact]
    public void CharBoxNormalizer_CjkOversizedLeftOverhang_AlignsCellToOrigin()
    {
        const double originX = 100.0;
        const double originY = 700.0;
        const double em = 12.0;

        var (left, right, _, _) = PdfCharBoxNormalizer.Normalize(
            left: originX - (em * 2.0),
            right: originX + em,
            bottom: originY - (em * 0.2),
            top: originY + (em * 0.8),
            originX,
            originY,
            em,
            em,
            angleRadians: 0.0,
            useCellBounds: true);

        Assert.Equal(originX, left, 6);
        Assert.Equal(originX + em, right, 6);
    }

    [Fact]
    public void CharBoxNormalizer_CjkSmallLeftOverhang_AlignsCellToOrigin()
    {
        const double originX = 100.0;
        const double originY = 700.0;
        const double em = 12.0;

        var (left, right, _, _) = PdfCharBoxNormalizer.Normalize(
            left: originX - (em * 0.2),
            right: originX + em,
            bottom: originY - (em * 0.2),
            top: originY + (em * 0.8),
            originX,
            originY,
            em,
            em,
            angleRadians: 0.0,
            useCellBounds: true);

        Assert.Equal(originX, left, 6);
        Assert.Equal(originX + em, right, 6);
    }

    [Fact]
    public void CharBoxNormalizer_CjkLeftOverhang_DoesNotExpandNarrowRightEdge()
    {
        const double originX = 100.0;
        const double originY = 700.0;
        const double em = 12.0;

        var (left, right, _, _) = PdfCharBoxNormalizer.Normalize(
            left: originX - (em * 0.2),
            right: originX + (em * 0.5),
            bottom: originY - (em * 0.2),
            top: originY + (em * 0.8),
            originX,
            originY,
            em,
            em,
            angleRadians: 0.0,
            useCellBounds: true);

        Assert.Equal(originX, left, 6);
        Assert.Equal(originX + (em * 0.5), right, 6);
    }

    [Fact]
    public void CharBoxNormalizer_CjkRotated_AlignsAdvanceCellToOrigin()
    {
        const double originX = 100.0;
        const double originY = 700.0;
        const double em = 12.0;

        var (_, _, bottom, top) = PdfCharBoxNormalizer.Normalize(
            left: originX - (em * 2.0),
            right: originX + em,
            bottom: originY - (em * 2.0),
            top: originY + em,
            originX,
            originY,
            em,
            em,
            angleRadians: Math.PI / 2.0,
            useCellBounds: true);

        Assert.Equal(originY, bottom, 6);
        Assert.Equal(originY + em, top, 6);
    }

    [Fact]
    public void CharBoxNormalizer_NonCjkKeepsExistingClampBehavior()
    {
        const double originX = 100.0;
        const double originY = 700.0;
        const double em = 12.0;

        var (left, right, _, _) = PdfCharBoxNormalizer.Normalize(
            left: originX - (em * 2.0),
            right: originX + em,
            bottom: originY - (em * 0.2),
            top: originY + (em * 0.8),
            originX,
            originY,
            em,
            em,
            angleRadians: 0.0,
            useCellBounds: false);

        Assert.Equal(originX - (em * 0.10), left, 6);
        Assert.Equal(originX + em, right, 6);
    }

    [Fact]
    public void CjkNormalizedCell_SelectionHighlightDoesNotExtendLeftOfOrigin()
    {
        const double pageSize = 1000.0;
        const double em = 40.0;
        const double originX1 = 100.0;
        const double originX2 = 140.0;
        const double originY = 600.0;

        var first = PdfCharBoxNormalizer.Normalize(
            left: originX1 - (em * 2.0),
            right: originX1 + em,
            bottom: originY,
            top: originY + em,
            originX1,
            originY,
            em,
            em,
            angleRadians: 0.0,
            useCellBounds: true);
        var second = PdfCharBoxNormalizer.Normalize(
            left: originX2 - (em * 2.0),
            right: originX2 + em,
            bottom: originY,
            top: originY + em,
            originX2,
            originY,
            em,
            em,
            angleRadians: 0.0,
            useCellBounds: true);

        static PdfTextCharacter ToCharacter(char value, (double Left, double Right, double Bottom, double Top) box) =>
            new(
                value,
                (float)(box.Left / pageSize),
                (float)(1.0 - (box.Top / pageSize)),
                (float)((box.Right - box.Left) / pageSize),
                (float)((box.Top - box.Bottom) / pageSize));

        var page = new PdfTextPage
        {
            PageIndex = 0,
            Text = "中文",
            Characters = [ToCharacter('中', first), ToCharacter('文', second)]
        };

        var layout = PdfTextSelectionHelper.BuildVisualLayout(page, rotationDegrees: 0);
        var rects = PdfTextSelectionHelper.BuildSelectionRects(layout, 0, layout.CharacterCount - 1);

        Assert.Single(rects);
        Assert.Equal(originX1 / pageSize, rects[0].X, 3);
        Assert.Equal((originX2 + em) / pageSize, rects[0].X + rects[0].Width, 3);
    }
}
