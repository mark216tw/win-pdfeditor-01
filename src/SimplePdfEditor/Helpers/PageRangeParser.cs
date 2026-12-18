using System.Globalization;

namespace Com.Mark.SimplePdfEditor.Helpers;

public static class PageRangeParser
{
    private static readonly char[] Separators = [',', ';', '，', '；', '、'];

    public static bool TryParse(string? input, int pageCount, out IReadOnlyList<int> pageNumbers)
    {
        pageNumbers = Array.Empty<int>();

        if (pageCount <= 0 || string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        var normalized = input
            .Replace('－', '-')
            .Replace('–', '-')
            .Replace('—', '-');
        var tokens = normalized.Split(Separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (tokens.Length == 0)
        {
            return false;
        }

        var parsed = new SortedSet<int>();
        foreach (var token in tokens)
        {
            if (!TryParseToken(token, pageCount, out var start, out var end))
            {
                return false;
            }

            for (var pageNumber = start; pageNumber <= end; pageNumber++)
            {
                parsed.Add(pageNumber);
            }
        }

        if (parsed.Count == 0)
        {
            return false;
        }

        pageNumbers = parsed.ToArray();
        return true;
    }

    private static bool TryParseToken(string token, int pageCount, out int start, out int end)
    {
        start = 0;
        end = 0;

        var dashIndex = token.IndexOf('-');
        if (dashIndex < 0)
        {
            if (!TryParsePageNumber(token, pageCount, out start))
            {
                return false;
            }

            end = start;
            return true;
        }

        if (dashIndex != token.LastIndexOf('-'))
        {
            return false;
        }

        var startText = token[..dashIndex].Trim();
        var endText = token[(dashIndex + 1)..].Trim();
        if (!TryParsePageNumber(startText, pageCount, out start)
            || !TryParsePageNumber(endText, pageCount, out end)
            || start > end)
        {
            return false;
        }

        return true;
    }

    private static bool TryParsePageNumber(string text, int pageCount, out int pageNumber)
    {
        return int.TryParse(
                   text,
                   NumberStyles.None,
                   CultureInfo.InvariantCulture,
                   out pageNumber)
               && pageNumber >= 1
               && pageNumber <= pageCount;
    }
}
