namespace Com.Mark.SimplePdfEditor.Models;

public sealed class DocumentHistoryChange
{
    public DocumentHistoryChange(
        bool structureChanged,
        IReadOnlyList<int> overlayChangedPages,
        IReadOnlyList<int> rasterChangedPages,
        int previousSelectedPageIndex,
        int selectedPageIndex)
    {
        StructureChanged = structureChanged;
        OverlayChangedPages = overlayChangedPages;
        RasterChangedPages = rasterChangedPages;
        PreviousSelectedPageIndex = previousSelectedPageIndex;
        SelectedPageIndex = selectedPageIndex;
    }

    public bool StructureChanged { get; }

    public IReadOnlyList<int> OverlayChangedPages { get; }

    public IReadOnlyList<int> RasterChangedPages { get; }

    public int PreviousSelectedPageIndex { get; }

    public int SelectedPageIndex { get; }
}
