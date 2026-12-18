using Com.Mark.SimplePdfEditor.Helpers;
using Com.Mark.SimplePdfEditor.Models;

namespace Com.Mark.SimplePdfEditor.Tests;

public sealed class DocumentTextFormatterTests
{
    [Fact]
    public void Format_Txt_PreservesLinesAndUsesActualPageNumbers()
    {
        var pages = new List<TextExportPage>
        {
            new(1, "第一行\r\n第二行"),
            new(2, "   "),
            new(3, "Page 3")
        };

        var output = DocumentTextFormatter.Format("報告", pages, TextExportFormat.Txt, "第 {0} 頁");

        var expected =
            "報告\n\n" +
            "===== 第 1 頁 =====\n" +
            "第一行\n第二行\n\n" +
            "===== 第 3 頁 =====\n" +
            "Page 3\n";
        Assert.Equal(expected, output);
    }

    [Fact]
    public void Format_Markdown_EscapesSpecialCharactersAndPreservesHardBreaks()
    {
        var pages = new List<TextExportPage>
        {
            new(2, "# 標題\n- 項目"),
            new(4, "第二頁")
        };

        var output = DocumentTextFormatter.Format("A *B*", pages, TextExportFormat.Markdown, "第 {0} 頁");

        var expected =
            "# A \\*B\\*\n\n" +
            "## 第 2 頁\n\n" +
            "\\# 標題  \n\\- 項目\n\n" +
            "## 第 4 頁\n\n" +
            "第二頁\n";
        Assert.Equal(expected, output);
    }

    [Fact]
    public void Format_Html_EscapesContentAndProducesCompleteDocument()
    {
        var pages = new List<TextExportPage>
        {
            new(2, "<script>alert('x')</script>\n第二行"),
            new(3, "   "),
            new(5, "內容")
        };

        var output = DocumentTextFormatter.Format("A & B <x>", pages, TextExportFormat.Html, "第 {0} 頁");

        Assert.StartsWith("<!DOCTYPE html>\n<html lang=\"zh-Hant\">\n", output);
        Assert.Contains("<meta charset=\"utf-8\">", output);
        Assert.Contains("<title>A &amp; B &lt;x&gt;</title>", output);
        Assert.Contains("<h1>A &amp; B &lt;x&gt;</h1>", output);
        Assert.Contains("<h2>第 2 頁</h2>", output);
        Assert.Contains("&lt;script&gt;", output);
        Assert.DoesNotContain("<script>", output);
        Assert.Contains("\n第二行</p>", output);
        Assert.Contains("white-space: pre-wrap;", output);
        Assert.Contains("<h2>第 5 頁</h2>", output);
        Assert.DoesNotContain("第 3 頁", output);
        Assert.EndsWith("</html>\n", output);
    }

    [Fact]
    public void Format_WhenAllPagesEmpty_ReturnsEmptyString()
    {
        var pages = new List<TextExportPage> { new(1, " \r\n ") };

        var output = DocumentTextFormatter.Format("文件", pages, TextExportFormat.Txt, "第 {0} 頁");

        Assert.Equal(string.Empty, output);
    }

    [Fact]
    public void Format_UnsupportedFormat_ThrowsArgumentOutOfRangeException()
    {
        var pages = new List<TextExportPage> { new(1, "內容") };

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            DocumentTextFormatter.Format("文件", pages, (TextExportFormat)999, "第 {0} 頁"));
    }
}
