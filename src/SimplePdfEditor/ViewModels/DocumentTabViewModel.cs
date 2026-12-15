using System.Collections.ObjectModel;
using Com.Mark.SimplePdfEditor.Models;
using Com.Mark.SimplePdfEditor.Services;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Com.Mark.SimplePdfEditor.ViewModels;

public sealed partial class DocumentTabViewModel : ObservableObject
{
    private readonly UndoRedoManager _undoRedo = new();

    public DocumentTabViewModel(string filePath, IReadOnlyList<PdfPageModel> initialPages, double defaultZoom)
    {
        FilePath = filePath;
        ZoomFactor = defaultZoom;
        RebuildPages(initialPages, initialPages.Count > 0 ? 0 : -1);
    }

    public Guid TabId { get; } = Guid.NewGuid();

    public ObservableCollection<PageThumbnailViewModel> Pages { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FileName))]
    [NotifyPropertyChangedFor(nameof(DisplayTitle))]
    public partial string FilePath { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayTitle))]
    public partial bool IsDirty { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedPage))]
    [NotifyPropertyChangedFor(nameof(CurrentPageNumber))]
    [NotifyPropertyChangedFor(nameof(CanGoPrevious))]
    [NotifyPropertyChangedFor(nameof(CanGoNext))]
    [NotifyPropertyChangedFor(nameof(CanMovePageUp))]
    [NotifyPropertyChangedFor(nameof(CanMovePageDown))]
    public partial int SelectedPageIndex { get; set; } = -1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ZoomPercentText))]
    public partial double ZoomFactor { get; set; } = 1.0;

    public string FileName => string.IsNullOrEmpty(FilePath) ? "未命名.pdf" : Path.GetFileName(FilePath);

    public string DisplayTitle => IsDirty ? $"{FileName} *" : FileName;

    public int PageCount => Pages.Count;

    public int CurrentPageNumber => SelectedPageIndex >= 0 ? SelectedPageIndex + 1 : 0;

    public PageThumbnailViewModel? SelectedPage =>
        SelectedPageIndex >= 0 && SelectedPageIndex < Pages.Count ? Pages[SelectedPageIndex] : null;

    public string ZoomPercentText => $"{Math.Round(ZoomFactor * 100)}%";

    public bool CanUndo => _undoRedo.CanUndo;

    public bool CanRedo => _undoRedo.CanRedo;

    public bool CanGoPrevious => SelectedPageIndex > 0;

    public bool CanGoNext => SelectedPageIndex >= 0 && SelectedPageIndex < Pages.Count - 1;

    public bool CanMovePageUp => SelectedPageIndex > 0;

    public bool CanMovePageDown => SelectedPageIndex >= 0 && SelectedPageIndex < Pages.Count - 1;

    public bool CanDeletePage => Pages.Count > 1 && SelectedPage is not null;

    public IReadOnlyList<PdfPageModel> GetPageModels() => Pages.Select(p => p.Model).ToList();

    public void RotateCurrentPage(int deltaDegrees)
    {
        if (SelectedPage is null)
        {
            return;
        }

        RecordHistory();
        SelectedPage.Model.RotationDegrees = ((SelectedPage.Model.RotationDegrees + deltaDegrees) % 360 + 360) % 360;
        SelectedPage.NotifyRotationChanged();
        MarkDirty();
    }

    public void InsertBlankPageAfterCurrent()
    {
        RecordHistory();
        var insertIndex = SelectedPageIndex >= 0 ? SelectedPageIndex + 1 : Pages.Count;
        var blankModel = new PdfPageModel();
        Pages.Insert(insertIndex, new PageThumbnailViewModel(blankModel, insertIndex + 1));
        RenumberPages();
        SelectedPageIndex = insertIndex;
        MarkDirty();
        NotifyCollectionState();
    }

    public bool DeleteCurrentPage()
    {
        if (!CanDeletePage)
        {
            return false;
        }

        RecordHistory();
        var removeIndex = SelectedPageIndex;
        Pages.RemoveAt(removeIndex);
        RenumberPages();
        SelectedPageIndex = Math.Min(removeIndex, Pages.Count - 1);
        MarkDirty();
        NotifyCollectionState();
        return true;
    }

    public bool MoveCurrentPage(int offset)
    {
        var currentIndex = SelectedPageIndex;
        var targetIndex = currentIndex + offset;
        if (currentIndex < 0 || targetIndex < 0 || targetIndex >= Pages.Count)
        {
            return false;
        }

        RecordHistory();
        Pages.Move(currentIndex, targetIndex);
        RenumberPages();
        SelectedPageIndex = targetIndex;
        MarkDirty();
        NotifyCollectionState();
        return true;
    }

    public void RotatePages(IEnumerable<int> pageIndices, int deltaDegrees)
    {
        var indices = NormalizePageIndices(pageIndices);
        if (indices.Count == 0)
        {
            return;
        }

        RecordHistory();
        foreach (var index in indices)
        {
            var page = Pages[index];
            page.Model.RotationDegrees = ((page.Model.RotationDegrees + deltaDegrees) % 360 + 360) % 360;
            page.NotifyRotationChanged();
        }

        MarkDirty();
        NotifyCollectionState();
    }

    public bool DeletePages(IEnumerable<int> pageIndices)
    {
        var indices = NormalizePageIndices(pageIndices);
        if (indices.Count == 0 || indices.Count >= Pages.Count)
        {
            return false;
        }

        RecordHistory();
        var firstRemoved = indices[0];
        for (var i = indices.Count - 1; i >= 0; i--)
        {
            Pages.RemoveAt(indices[i]);
        }

        RenumberPages();
        SelectedPageIndex = Math.Clamp(firstRemoved, 0, Pages.Count - 1);
        MarkDirty();
        NotifyCollectionState();
        return true;
    }

    public void DuplicatePages(IEnumerable<int> pageIndices)
    {
        var indices = NormalizePageIndices(pageIndices);
        if (indices.Count == 0)
        {
            return;
        }

        var indexSet = indices.ToHashSet();
        RecordHistory();
        var rebuilt = new List<PageThumbnailViewModel>(Pages.Count + indices.Count);
        var firstDuplicateIndex = -1;
        for (var i = 0; i < Pages.Count; i++)
        {
            rebuilt.Add(Pages[i]);
            if (!indexSet.Contains(i))
            {
                continue;
            }

            if (firstDuplicateIndex < 0)
            {
                firstDuplicateIndex = rebuilt.Count;
            }

            rebuilt.Add(new PageThumbnailViewModel(Pages[i].Model.Clone(newIdentity: true), rebuilt.Count + 1));
        }

        Pages.Clear();
        foreach (var page in rebuilt)
        {
            Pages.Add(page);
        }

        RenumberPages();
        SelectedPageIndex = firstDuplicateIndex >= 0 ? firstDuplicateIndex : Math.Clamp(SelectedPageIndex, 0, Pages.Count - 1);
        MarkDirty();
        NotifyCollectionState();
    }

    public void InsertBlankPageAfter(int pageIndex)
    {
        RecordHistory();
        var insertIndex = pageIndex >= 0 && pageIndex < Pages.Count ? pageIndex + 1 : Pages.Count;
        var blankModel = new PdfPageModel();
        Pages.Insert(insertIndex, new PageThumbnailViewModel(blankModel, insertIndex + 1));
        RenumberPages();
        SelectedPageIndex = insertIndex;
        MarkDirty();
        NotifyCollectionState();
    }

    public void CommitThumbnailReorder(IReadOnlyList<PdfPageModel> previousPages, int previousSelectedIndex)
    {
        ArgumentNullException.ThrowIfNull(previousPages);
        _undoRedo.Record(new DocumentSnapshot(previousPages, previousSelectedIndex));
        RenumberPages();
        SelectedPageIndex = Math.Clamp(SelectedPageIndex, 0, Math.Max(0, Pages.Count - 1));
        MarkDirty();
        NotifyCollectionState();
    }

    public PageThumbnailViewModel? FindPageByModelId(Guid modelId)
    {
        return Pages.FirstOrDefault(p => p.Model.Id == modelId);
    }

    private List<int> NormalizePageIndices(IEnumerable<int> pageIndices)
    {
        ArgumentNullException.ThrowIfNull(pageIndices);
        return pageIndices
            .Where(i => i >= 0 && i < Pages.Count)
            .Distinct()
            .OrderBy(i => i)
            .ToList();
    }

    public void AddAnnotationToCurrentPage(PageAnnotation annotation)
    {
        AddAnnotationToPage(SelectedPageIndex, annotation);
    }

    public void AddAnnotationToPage(int pageIndex, PageAnnotation annotation)
    {
        if (pageIndex < 0 || pageIndex >= Pages.Count)
        {
            return;
        }

        RecordHistory();
        Pages[pageIndex].Model.Annotations.Add(annotation);
        MarkDirty();
    }

    public bool RemoveAnnotationFromCurrentPage(Guid annotationId)
    {
        return RemoveAnnotationFromPage(SelectedPageIndex, annotationId);
    }

    public bool RemoveAnnotationFromPage(int pageIndex, Guid annotationId)
    {
        if (pageIndex < 0 || pageIndex >= Pages.Count)
        {
            return false;
        }

        var existing = Pages[pageIndex].Model.Annotations.FirstOrDefault(a => a.Id == annotationId);
        if (existing is null)
        {
            return false;
        }

        RecordHistory();
        Pages[pageIndex].Model.Annotations.Remove(existing);
        MarkDirty();
        return true;
    }

    public bool UpdateAnnotationOnPage(int pageIndex, Guid annotationId, Action<PageAnnotation> updateAction)
    {
        ArgumentNullException.ThrowIfNull(updateAction);

        if (pageIndex < 0 || pageIndex >= Pages.Count)
        {
            return false;
        }

        var existing = Pages[pageIndex].Model.Annotations.FirstOrDefault(a => a.Id == annotationId);
        if (existing is null)
        {
            return false;
        }

        RecordHistory();
        updateAction(existing);
        MarkDirty();
        return true;
    }

    public bool ClearCurrentPageAnnotations()
    {
        if (SelectedPage is null || SelectedPage.Model.Annotations.Count == 0)
        {
            return false;
        }

        RecordHistory();
        SelectedPage.Model.Annotations.Clear();
        MarkDirty();
        return true;
    }

    public void AddWatermark(string text, string colorHex, bool applyToAllPages)
    {
        if (string.IsNullOrWhiteSpace(text) || Pages.Count == 0)
        {
            return;
        }

        RecordHistory();
        IEnumerable<PageThumbnailViewModel> targetPages = applyToAllPages
            ? Pages
            : SelectedPage is not null ? [SelectedPage] : [];

        foreach (var page in targetPages)
        {
            page.Model.Annotations.Add(new PageAnnotation
            {
                Kind = AnnotationKind.Watermark,
                NormalizedX = 0.15,
                NormalizedY = 0.42,
                NormalizedWidth = 0.70,
                NormalizedHeight = 0.16,
                Text = text.Trim(),
                FontSize = 44.0,
                ColorHex = colorHex,
                Opacity = 0.3
            });
        }

        MarkDirty();
    }

    public void AddPageNumbers(string colorHex)
    {
        if (Pages.Count == 0)
        {
            return;
        }

        RecordHistory();
        var total = Pages.Count;
        for (var i = 0; i < total; i++)
        {
            Pages[i].Model.Annotations.Add(new PageAnnotation
            {
                Kind = AnnotationKind.Text,
                NormalizedX = 0.44,
                NormalizedY = 0.945,
                NormalizedWidth = 0.18,
                NormalizedHeight = 0.035,
                Text = $"第 {i + 1} / {total} 頁",
                FontSize = 11.0,
                ColorHex = colorHex
            });
        }

        MarkDirty();
    }

    public bool Undo() => UndoWithChange() is not null;

    public bool Redo() => RedoWithChange() is not null;

    public DocumentHistoryChange? UndoWithChange()
    {
        var previous = _undoRedo.Undo(CreateSnapshot());
        if (previous is null)
        {
            return null;
        }

        var change = ApplySnapshot(previous);
        IsDirty = true;
        NotifyHistoryState();
        return change;
    }

    public DocumentHistoryChange? RedoWithChange()
    {
        var next = _undoRedo.Redo(CreateSnapshot());
        if (next is null)
        {
            return null;
        }

        var change = ApplySnapshot(next);
        IsDirty = true;
        NotifyHistoryState();
        return change;
    }

    private DocumentHistoryChange ApplySnapshot(DocumentSnapshot snapshot)
    {
        var previousSelectedIndex = SelectedPageIndex;
        var targetSelectedIndex = snapshot.Pages.Count > 0
            ? Math.Clamp(snapshot.SelectedPageIndex, 0, snapshot.Pages.Count - 1)
            : -1;

        if (!HasSamePageStructure(snapshot.Pages))
        {
            RebuildPages(snapshot.Pages, targetSelectedIndex);
            var allIndices = Enumerable.Range(0, Pages.Count).ToList();
            return new DocumentHistoryChange(
                structureChanged: true,
                overlayChangedPages: allIndices,
                rasterChangedPages: allIndices,
                previousSelectedPageIndex: previousSelectedIndex,
                selectedPageIndex: SelectedPageIndex);
        }

        var overlayChangedPages = new List<int>();
        var rasterChangedPages = new List<int>();
        for (var i = 0; i < Pages.Count; i++)
        {
            var page = Pages[i];
            var model = page.Model;
            var source = snapshot.Pages[i];
            var rotationChanged = model.RotationDegrees != source.RotationDegrees;
            var annotationsChanged = !AnnotationsEqual(model.Annotations, source.Annotations);

            if (rotationChanged)
            {
                model.RotationDegrees = source.RotationDegrees;
                page.ThumbnailImage = null;
                page.NotifyRotationChanged();
                rasterChangedPages.Add(i);
            }

            if (annotationsChanged)
            {
                model.Annotations.Clear();
                foreach (var annotation in source.Annotations)
                {
                    model.Annotations.Add(annotation.Clone());
                }
            }

            if (rotationChanged || annotationsChanged)
            {
                overlayChangedPages.Add(i);
            }
        }

        if (SelectedPageIndex != targetSelectedIndex)
        {
            SelectedPageIndex = targetSelectedIndex;
        }
        else
        {
            NotifyCollectionState();
        }

        return new DocumentHistoryChange(
            structureChanged: false,
            overlayChangedPages: overlayChangedPages,
            rasterChangedPages: rasterChangedPages,
            previousSelectedPageIndex: previousSelectedIndex,
            selectedPageIndex: SelectedPageIndex);
    }

    private bool HasSamePageStructure(IReadOnlyList<PdfPageModel> models)
    {
        if (Pages.Count != models.Count)
        {
            return false;
        }

        for (var i = 0; i < models.Count; i++)
        {
            var model = Pages[i].Model;
            var other = models[i];
            if (model.Id != other.Id
                || model.SourceFilePath != other.SourceFilePath
                || model.SourcePageIndex != other.SourcePageIndex
                || model.BaseWidthPoints != other.BaseWidthPoints
                || model.BaseHeightPoints != other.BaseHeightPoints)
            {
                return false;
            }
        }

        return true;
    }

    private static bool AnnotationsEqual(
        IReadOnlyList<PageAnnotation> left,
        IReadOnlyList<PageAnnotation> right)
    {
        if (left.Count != right.Count)
        {
            return false;
        }

        for (var i = 0; i < left.Count; i++)
        {
            var a = left[i];
            var b = right[i];
            if (a.Id != b.Id
                || a.Kind != b.Kind
                || a.NormalizedX != b.NormalizedX
                || a.NormalizedY != b.NormalizedY
                || a.NormalizedWidth != b.NormalizedWidth
                || a.NormalizedHeight != b.NormalizedHeight
                || a.Text != b.Text
                || a.FontSize != b.FontSize
                || a.IsBold != b.IsBold
                || a.ColorHex != b.ColorHex
                || a.StrokeThickness != b.StrokeThickness
                || a.Opacity != b.Opacity
                || !a.StrokePoints.SequenceEqual(b.StrokePoints)
                || !(a.ImageBytes ?? []).SequenceEqual(b.ImageBytes ?? []))
            {
                return false;
            }
        }

        return true;
    }

    public void MarkSaved(string savedFilePath, IReadOnlyList<PdfPageModel> reloadedPages)
    {
        FilePath = savedFilePath;
        var keepIndex = Math.Clamp(SelectedPageIndex, 0, Math.Max(0, reloadedPages.Count - 1));
        RebuildPages(reloadedPages, reloadedPages.Count > 0 ? keepIndex : -1);
        _undoRedo.Clear();
        IsDirty = false;
        NotifyHistoryState();
    }

    private DocumentSnapshot CreateSnapshot()
    {
        return new DocumentSnapshot(GetPageModels(), SelectedPageIndex);
    }

    private void RecordHistory()
    {
        _undoRedo.Record(CreateSnapshot());
        NotifyHistoryState();
    }

    private void MarkDirty()
    {
        IsDirty = true;
        NotifyHistoryState();
    }

    private void RebuildPages(IReadOnlyList<PdfPageModel> models, int selectedIndex)
    {
        Pages.Clear();
        for (var i = 0; i < models.Count; i++)
        {
            Pages.Add(new PageThumbnailViewModel(models[i].Clone(), i + 1));
        }

        SelectedPageIndex = models.Count > 0 ? Math.Clamp(selectedIndex, 0, models.Count - 1) : -1;
        NotifyCollectionState();
    }

    private void RenumberPages()
    {
        for (var i = 0; i < Pages.Count; i++)
        {
            Pages[i].PageNumber = i + 1;
        }
    }

    private void NotifyCollectionState()
    {
        OnPropertyChanged(nameof(PageCount));
        OnPropertyChanged(nameof(SelectedPage));
        OnPropertyChanged(nameof(CurrentPageNumber));
        OnPropertyChanged(nameof(CanGoPrevious));
        OnPropertyChanged(nameof(CanGoNext));
        OnPropertyChanged(nameof(CanMovePageUp));
        OnPropertyChanged(nameof(CanMovePageDown));
        OnPropertyChanged(nameof(CanDeletePage));
    }

    private void NotifyHistoryState()
    {
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
    }
}
