namespace Com.Mark.SimplePdfEditor.Models;

public sealed class BrowsingSessionTab
{
    public string FilePath { get; set; } = string.Empty;

    public int SelectedPageIndex { get; set; }

    public double ZoomFactor { get; set; } = 1.0;

    public bool IsDirty { get; set; }

    public int ScrollAnchorPageIndex { get; set; } = -1;

    public double ScrollAnchorNormalizedX { get; set; }

    public double ScrollAnchorNormalizedY { get; set; }

    public List<PdfPageModel> Pages { get; set; } = [];

    /// <summary>僅供當機復原：寫入當下各來源檔案的狀態，來源變動後不套用復原內容。</summary>
    public List<SourceFileStamp> SourceStamps { get; set; } = [];
}
