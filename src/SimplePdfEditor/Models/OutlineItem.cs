namespace Com.Mark.SimplePdfEditor.Models;

/// <summary>PDF 書籤節點；PageIndex 為來源檔案的 0-based 頁碼。</summary>
public sealed record OutlineItem(string Title, int PageIndex, IReadOnlyList<OutlineItem> Children)
{
    public override string ToString() => Title;
}
