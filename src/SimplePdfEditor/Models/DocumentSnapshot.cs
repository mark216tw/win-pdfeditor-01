namespace Com.Mark.SimplePdfEditor.Models;

public sealed class DocumentSnapshot
{
    public DocumentSnapshot(IReadOnlyList<PdfPageModel> pages, int selectedPageIndex)
    {
        Pages = pages.Select(p => p.Clone()).ToList();
        SelectedPageIndex = selectedPageIndex;
    }

    public IReadOnlyList<PdfPageModel> Pages { get; }

    public int SelectedPageIndex { get; }
}
