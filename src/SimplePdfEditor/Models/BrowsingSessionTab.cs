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
}
