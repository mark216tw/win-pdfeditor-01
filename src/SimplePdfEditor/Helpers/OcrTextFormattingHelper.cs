using System.Text;

namespace Com.Mark.SimplePdfEditor.Helpers;

public static class OcrTextFormattingHelper
{
    /// <summary>
    /// 移除 Windows OCR 在 CJK 字元（中文、日文假名、全形標點）之間插入的多餘空白，
    /// 同時保留英文單字與數字間的正常空格。
    /// </summary>
    public static string NormalizeLineText(string? rawLine)
    {
        if (string.IsNullOrWhiteSpace(rawLine))
        {
            return string.Empty;
        }

        var trimmed = rawLine.Trim();
        var builder = new StringBuilder(trimmed.Length);

        for (var i = 0; i < trimmed.Length; i++)
        {
            var current = trimmed[i];
            if (char.IsWhiteSpace(current))
            {
                // 合併連續空白並查看前後非空白字元
                var nextIndex = i + 1;
                while (nextIndex < trimmed.Length && char.IsWhiteSpace(trimmed[nextIndex]))
                {
                    nextIndex++;
                }

                if (builder.Length > 0 && nextIndex < trimmed.Length)
                {
                    var prev = builder[^1];
                    var next = trimmed[nextIndex];
                    if (!ShouldRemoveSpaceBetween(prev, next))
                    {
                        builder.Append(' ');
                    }
                }

                i = nextIndex - 1;
                continue;
            }

            builder.Append(current);
        }

        return builder.ToString();
    }

    public static string CombineLines(IEnumerable<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);

        var normalized = new List<string>();
        foreach (var line in lines)
        {
            var formatted = NormalizeLineText(line);
            if (!string.IsNullOrEmpty(formatted))
            {
                normalized.Add(formatted);
            }
        }

        return string.Join(Environment.NewLine, normalized);
    }

    public static string CombineDocumentPages(
        IReadOnlyList<(int PageNumber, string Text)> pageResults,
        string pageHeaderFormat)
    {
        ArgumentNullException.ThrowIfNull(pageResults);
        ArgumentException.ThrowIfNullOrEmpty(pageHeaderFormat);

        var sections = new List<string>(pageResults.Count);
        foreach (var (pageNumber, text) in pageResults)
        {
            var trimmed = text?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(trimmed))
            {
                continue;
            }

            var header = string.Format(pageHeaderFormat, pageNumber);
            sections.Add($"{header}{Environment.NewLine}{trimmed}");
        }

        return string.Join($"{Environment.NewLine}{Environment.NewLine}", sections);
    }

    private static bool ShouldRemoveSpaceBetween(char prev, char next)
    {
        return IsCjkOrFullWidth(prev) && IsCjkOrFullWidth(next);
    }

    private static bool IsCjkOrFullWidth(char ch)
    {
        return ch is (>= '\u4E00' and <= '\u9FFF')       // CJK Unified Ideographs
            or (>= '\u3400' and <= '\u4DBF')             // CJK Extension A
            or (>= '\uF900' and <= '\uFAFF')             // CJK Compatibility Ideographs
            or (>= '\u3000' and <= '\u303F')             // CJK Symbols and Punctuation
            or (>= '\u3040' and <= '\u309F')             // Hiragana
            or (>= '\u30A0' and <= '\u30FF')             // Katakana
            or (>= '\uFF00' and <= '\uFFEF')             // Halfwidth and Fullwidth Forms
            or (>= '\uAC00' and <= '\uD7AF');            // Hangul Syllables
    }
}
