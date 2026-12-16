namespace Com.Mark.SimplePdfEditor.Models;

public sealed class DocumentSnapshot
{
    public DocumentSnapshot(IReadOnlyList<PdfPageModel> pages, int selectedPageIndex)
        : this(pages.Select(p => p.Clone()).ToArray(), selectedPageIndex, alreadyImmutable: true)
    {
    }

    private DocumentSnapshot(IReadOnlyList<PdfPageModel> immutablePages, int selectedPageIndex, bool alreadyImmutable)
    {
        _ = alreadyImmutable;
        Pages = immutablePages;
        SelectedPageIndex = selectedPageIndex;
    }

    public static DocumentSnapshot FromImmutablePages(IReadOnlyList<PdfPageModel> immutablePages, int selectedPageIndex)
    {
        ArgumentNullException.ThrowIfNull(immutablePages);
        return new DocumentSnapshot(immutablePages, selectedPageIndex, alreadyImmutable: true);
    }

    public IReadOnlyList<PdfPageModel> Pages { get; }

    public int SelectedPageIndex { get; }
}
