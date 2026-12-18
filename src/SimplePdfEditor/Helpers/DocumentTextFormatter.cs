using System.Globalization;
using System.Net;
using System.Text;
using Com.Mark.SimplePdfEditor.Models;

namespace Com.Mark.SimplePdfEditor.Helpers;

public static class DocumentTextFormatter
{
    private const string MarkdownSpecialCharacters = "\\`*_{}[]()#+-.!|<>~&=";

    private const string HtmlStyle = """
        :root {
          color-scheme: light dark;
        }
        * {
          box-sizing: border-box;
        }
        body {
          margin: 0;
          background: #f6f7f9;
          color: #1f2328;
          font-family: "Segoe UI", "Microsoft JhengHei", "Noto Sans TC", sans-serif;
          line-height: 1.7;
        }
        main {
          max-width: 860px;
          margin: 32px auto;
          padding: 32px 40px;
          background: #ffffff;
          border-radius: 8px;
          box-shadow: 0 1px 3px rgba(0, 0, 0, 0.12);
        }
        h1 {
          margin: 0 0 24px;
          font-size: 28px;
          line-height: 1.35;
          overflow-wrap: anywhere;
        }
        section {
          margin-top: 24px;
          padding-top: 16px;
          border-top: 1px solid #d8dee4;
        }
        h2 {
          margin: 0 0 12px;
          font-size: 18px;
          font-weight: 600;
          color: #57606a;
        }
        p {
          margin: 0;
          white-space: pre-wrap;
          overflow-wrap: anywhere;
        }
        @media (prefers-color-scheme: dark) {
          body {
            background: #0d1117;
            color: #e6edf3;
          }
          main {
            background: #161b22;
            box-shadow: none;
          }
          section {
            border-top-color: #30363d;
          }
          h2 {
            color: #8b949e;
          }
        }
        @media (max-width: 640px) {
          main {
            margin: 0;
            padding: 20px;
            border-radius: 0;
          }
        }
        """;

    public static string Format(
        string? documentTitle,
        IReadOnlyList<TextExportPage> pages,
        TextExportFormat format,
        string? pageHeaderFormat)
    {
        ArgumentNullException.ThrowIfNull(pages);

        var title = NormalizeTitle(documentTitle);
        var headerFormat = string.IsNullOrWhiteSpace(pageHeaderFormat) ? "Page {0}" : pageHeaderFormat;
        var normalizedPages = NormalizePages(pages, headerFormat);
        if (normalizedPages.Count == 0)
        {
            return string.Empty;
        }

        return format switch
        {
            TextExportFormat.Txt => FormatPlainText(title, normalizedPages),
            TextExportFormat.Markdown => FormatMarkdown(title, normalizedPages),
            TextExportFormat.Html => FormatHtml(title, normalizedPages),
            _ => throw new ArgumentOutOfRangeException(nameof(format), format, "不支援的文字匯出格式。")
        };
    }

    private static List<(string Heading, string Text)> NormalizePages(
        IReadOnlyList<TextExportPage> pages,
        string headerFormat)
    {
        var result = new List<(string Heading, string Text)>(pages.Count);
        foreach (var page in pages)
        {
            if (page is null)
            {
                continue;
            }

            var text = NormalizeLineEndings(page.Text).Trim();
            if (text.Length == 0)
            {
                continue;
            }

            var heading = string.Format(CultureInfo.InvariantCulture, headerFormat, page.PageNumber);
            result.Add((heading, text));
        }

        return result;
    }

    private static string NormalizeTitle(string? documentTitle)
    {
        if (string.IsNullOrWhiteSpace(documentTitle))
        {
            return "Document";
        }

        return documentTitle
            .Replace("\r\n", " ", StringComparison.Ordinal)
            .Replace('\r', ' ')
            .Replace('\n', ' ')
            .Trim();
    }

    private static string NormalizeLineEndings(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        return text
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n');
    }

    private static string FormatPlainText(string title, IReadOnlyList<(string Heading, string Text)> pages)
    {
        var builder = new StringBuilder();
        builder.Append(title).Append("\n\n");
        foreach (var (heading, text) in pages)
        {
            builder.Append("===== ").Append(heading).Append(" =====\n");
            builder.Append(text).Append("\n\n");
        }

        return builder.ToString().TrimEnd() + "\n";
    }

    private static string FormatMarkdown(string title, IReadOnlyList<(string Heading, string Text)> pages)
    {
        var builder = new StringBuilder();
        builder.Append("# ").Append(EscapeMarkdown(title)).Append("\n\n");
        foreach (var (heading, text) in pages)
        {
            builder.Append("## ").Append(EscapeMarkdown(heading)).Append("\n\n");
            AppendMarkdownBody(builder, text);
            builder.Append("\n\n");
        }

        return builder.ToString().TrimEnd() + "\n";
    }

    private static void AppendMarkdownBody(StringBuilder builder, string text)
    {
        var lines = text.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            builder.Append(EscapeMarkdown(line));
            if (i < lines.Length - 1)
            {
                builder.Append(line.Length > 0 ? "  \n" : "\n");
            }
        }
    }

    private static string EscapeMarkdown(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(text.Length + 8);
        foreach (var ch in text)
        {
            if (MarkdownSpecialCharacters.Contains(ch))
            {
                builder.Append('\\');
            }

            builder.Append(ch);
        }

        return builder.ToString();
    }

    private static string FormatHtml(string title, IReadOnlyList<(string Heading, string Text)> pages)
    {
        var builder = new StringBuilder();
        builder.Append("<!DOCTYPE html>\n");
        builder.Append("<html lang=\"zh-Hant\">\n");
        builder.Append("<head>\n");
        builder.Append("<meta charset=\"utf-8\">\n");
        builder.Append("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">\n");
        builder.Append("<title>").Append(WebUtility.HtmlEncode(title)).Append("</title>\n");
        builder.Append("<style>\n").Append(HtmlStyle.Replace("\r\n", "\n", StringComparison.Ordinal)).Append("\n</style>\n");
        builder.Append("</head>\n");
        builder.Append("<body>\n");
        builder.Append("<main>\n");
        builder.Append("<header><h1>").Append(WebUtility.HtmlEncode(title)).Append("</h1></header>\n");
        foreach (var (heading, text) in pages)
        {
            builder.Append("<section>\n");
            builder.Append("<h2>").Append(WebUtility.HtmlEncode(heading)).Append("</h2>\n");
            builder.Append("<p>").Append(WebUtility.HtmlEncode(text)).Append("</p>\n");
            builder.Append("</section>\n");
        }

        builder.Append("</main>\n");
        builder.Append("</body>\n");
        builder.Append("</html>\n");
        return builder.ToString();
    }
}
