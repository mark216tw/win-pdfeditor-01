using Com.Mark.SimplePdfEditor.Models;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Outline;

namespace Com.Mark.SimplePdfEditor.Services;

/// <summary>讀取 PDF 書籤（目錄）。</summary>
public static class PdfOutlineReader
{
    private const int MaxDepth = 32;

    public static IReadOnlyList<OutlineItem> Read(string filePath, string? password)
    {
        var options = new ParsingOptions { Password = password ?? string.Empty };
        using var document = PdfDocument.Open(filePath, options);
        return document.TryGetBookmarks(out var bookmarks) ? Convert(bookmarks.Roots, 0) : [];
    }

    private static List<OutlineItem> Convert(IReadOnlyList<BookmarkNode> nodes, int depth)
    {
        var result = new List<OutlineItem>(nodes.Count);
        foreach (var node in nodes)
        {
            var children = depth < MaxDepth ? Convert(node.Children, depth + 1) : [];
            var pageIndex = node is DocumentBookmarkNode target ? target.PageNumber - 1 : -1;
            result.Add(new OutlineItem(node.Title, pageIndex, children));
        }

        return result;
    }
}
