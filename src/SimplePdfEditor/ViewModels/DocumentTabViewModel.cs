using System.Collections.ObjectModel;
using Com.Mark.SimplePdfEditor.Helpers;
using Com.Mark.SimplePdfEditor.Models;
using Com.Mark.SimplePdfEditor.Services;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Com.Mark.SimplePdfEditor.ViewModels;

public sealed partial class DocumentTabViewModel : ObservableObject
{
    private readonly UndoRedoManager _undoRedo = new();
    private readonly List<PdfPageModel> _pageSnapshots = [];

    public DocumentTabViewModel(string filePath, IReadOnlyList<PdfPageModel> initialPages, double defaultZoom)
    {
        FilePath = filePath;
        ZoomFactor = defaultZoom;
        RebuildPages(initialPages, initialPages.Count > 0 ? 0 : -1);
    }

    public Guid TabId { get; } = Guid.NewGuid();

    /// <summary>內容每次變動即遞增，用來判斷復原檔是否需要更新。</summary>
    public int Revision { get; private set; }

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

    public int ScrollAnchorPageIndex { get; set; } = -1;

    public double ScrollAnchorNormalizedX { get; set; }

    public double ScrollAnchorNormalizedY { get; set; }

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
        RotatePageModel(SelectedPage.Model, deltaDegrees);
        SelectedPage.NotifyRotationChanged();
        RefreshPageSnapshot(SelectedPageIndex);
        MarkDirty();
    }

    private static void RotatePageModel(PdfPageModel model, int deltaDegrees)
    {
        model.RotationDegrees = AnnotationRotationHelper.Normalize(model.RotationDegrees + deltaDegrees);
        foreach (var annotation in model.Annotations)
        {
            AnnotationRotationHelper.Rotate(annotation, deltaDegrees);
        }
    }

    public void InsertBlankPageAfterCurrent()
    {
        RecordHistory();
        var insertIndex = SelectedPageIndex >= 0 ? SelectedPageIndex + 1 : Pages.Count;
        var blankModel = new PdfPageModel();
        Pages.Insert(insertIndex, new PageThumbnailViewModel(blankModel, insertIndex + 1));
        _pageSnapshots.Insert(insertIndex, blankModel.Clone());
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
        _pageSnapshots.RemoveAt(removeIndex);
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
        var movedSnapshot = _pageSnapshots[currentIndex];
        _pageSnapshots.RemoveAt(currentIndex);
        _pageSnapshots.Insert(targetIndex, movedSnapshot);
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
            RotatePageModel(page.Model, deltaDegrees);
            page.NotifyRotationChanged();
            RefreshPageSnapshot(index);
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
            _pageSnapshots.RemoveAt(indices[i]);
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
        var rebuiltSnapshots = new List<PdfPageModel>(Pages.Count + indices.Count);
        var firstDuplicateIndex = -1;
        for (var i = 0; i < Pages.Count; i++)
        {
            rebuilt.Add(Pages[i]);
            rebuiltSnapshots.Add(_pageSnapshots[i]);
            if (!indexSet.Contains(i))
            {
                continue;
            }

            if (firstDuplicateIndex < 0)
            {
                firstDuplicateIndex = rebuilt.Count;
            }

            var duplicatedModel = Pages[i].Model.Clone(newIdentity: true);
            rebuilt.Add(new PageThumbnailViewModel(duplicatedModel, rebuilt.Count + 1));
            rebuiltSnapshots.Add(duplicatedModel.Clone());
        }

        Pages.Clear();
        foreach (var page in rebuilt)
        {
            Pages.Add(page);
        }

        _pageSnapshots.Clear();
        _pageSnapshots.AddRange(rebuiltSnapshots);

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
        _pageSnapshots.Insert(insertIndex, blankModel.Clone());
        RenumberPages();
        SelectedPageIndex = insertIndex;
        MarkDirty();
        NotifyCollectionState();
    }

    public void CommitThumbnailReorder(IReadOnlyList<PdfPageModel> previousPages, int previousSelectedIndex)
    {
        ArgumentNullException.ThrowIfNull(previousPages);
        _undoRedo.Record(new DocumentSnapshot(previousPages, previousSelectedIndex));
        SyncSnapshotsFromCurrentOrder();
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
        RefreshPageSnapshot(pageIndex);
        MarkDirty();
    }

    /// <summary>一次加入多個標註（例如跨行文字的螢光筆），只記錄一次復原步驟。</summary>
    public void AddAnnotationsToPage(int pageIndex, IReadOnlyList<PageAnnotation> annotations)
    {
        ArgumentNullException.ThrowIfNull(annotations);
        if (pageIndex < 0 || pageIndex >= Pages.Count || annotations.Count == 0)
        {
            return;
        }

        RecordHistory();
        Pages[pageIndex].Model.Annotations.AddRange(annotations);
        RefreshPageSnapshot(pageIndex);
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
        RefreshPageSnapshot(pageIndex);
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
        RefreshPageSnapshot(pageIndex);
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
        RefreshPageSnapshot(SelectedPageIndex);
        MarkDirty();
        return true;
    }

    public void AddWatermark(string text, string colorHex, bool applyToAllPages)
    {
        AddWatermark(new WatermarkOptions
        {
            Text = text,
            ColorHex = colorHex,
            ApplyToAllPages = applyToAllPages
        });
    }

    public void AddWatermark(WatermarkOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (string.IsNullOrWhiteSpace(options.Text) || Pages.Count == 0)
        {
            return;
        }

        RecordHistory();
        Guid? groupId = options.ApplyToAllPages && Pages.Count > 1 ? Guid.NewGuid() : null;
        if (options.ApplyToAllPages)
        {
            for (var i = 0; i < Pages.Count; i++)
            {
                Pages[i].Model.Annotations.Add(CreateWatermarkAnnotation(options, groupId));
                RefreshPageSnapshot(i);
            }
        }
        else if (SelectedPageIndex >= 0 && SelectedPageIndex < Pages.Count)
        {
            Pages[SelectedPageIndex].Model.Annotations.Add(CreateWatermarkAnnotation(options, groupId));
            RefreshPageSnapshot(SelectedPageIndex);
        }

        MarkDirty();
    }

    public bool UpdateWatermark(int pageIndex, Guid annotationId, WatermarkOptions options, bool applyToGroup = false)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (pageIndex < 0 || pageIndex >= Pages.Count || string.IsNullOrWhiteSpace(options.Text))
        {
            return false;
        }

        var existing = Pages[pageIndex].Model.Annotations.FirstOrDefault(a => a.Id == annotationId);
        if (existing is null || existing.Kind != AnnotationKind.Watermark)
        {
            return false;
        }

        RecordHistory();
        if (applyToGroup && existing.GroupId is { } groupId)
        {
            for (var i = 0; i < Pages.Count; i++)
            {
                var updatedAny = false;
                foreach (var annotation in Pages[i].Model.Annotations)
                {
                    if (annotation.Kind == AnnotationKind.Watermark && annotation.GroupId == groupId)
                    {
                        ApplyWatermarkOptions(annotation, options);
                        updatedAny = true;
                    }
                }

                if (updatedAny)
                {
                    RefreshPageSnapshot(i);
                }
            }
        }
        else
        {
            ApplyWatermarkOptions(existing, options);
            RefreshPageSnapshot(pageIndex);
        }

        MarkDirty();
        return true;
    }

    public int CountWatermarksInGroup(Guid? groupId)
    {
        if (groupId is null)
        {
            return 0;
        }

        var count = 0;
        foreach (var page in Pages)
        {
            count += page.Model.Annotations.Count(a => a.Kind == AnnotationKind.Watermark && a.GroupId == groupId);
        }

        return count;
    }

    public bool RemoveWatermarkGroup(Guid groupId)
    {
        var affectedPages = new List<int>();
        for (var i = 0; i < Pages.Count; i++)
        {
            if (Pages[i].Model.Annotations.Any(a => a.Kind == AnnotationKind.Watermark && a.GroupId == groupId))
            {
                affectedPages.Add(i);
            }
        }

        if (affectedPages.Count == 0)
        {
            return false;
        }

        RecordHistory();
        foreach (var pageIndex in affectedPages)
        {
            Pages[pageIndex].Model.Annotations.RemoveAll(a => a.Kind == AnnotationKind.Watermark && a.GroupId == groupId);
            RefreshPageSnapshot(pageIndex);
        }

        MarkDirty();
        return true;
    }

    private static PageAnnotation CreateWatermarkAnnotation(WatermarkOptions options, Guid? groupId)
    {
        var position = options.Position == WatermarkPosition.KeepCurrent ? WatermarkPosition.Center : options.Position;
        var bounds = WatermarkLayoutHelper.GetNormalizedBounds(position, options.IsTiled);
        return new PageAnnotation
        {
            Kind = AnnotationKind.Watermark,
            NormalizedX = bounds.X,
            NormalizedY = bounds.Y,
            NormalizedWidth = bounds.Width,
            NormalizedHeight = bounds.Height,
            Text = options.Text.Trim(),
            FontSize = WatermarkLayoutHelper.ClampFontSize(options.FontSize),
            IsBold = options.IsBold,
            ColorHex = options.ColorHex,
            Opacity = WatermarkLayoutHelper.ClampOpacity(options.Opacity),
            RotationDegrees = WatermarkLayoutHelper.ClampRotation(options.RotationDegrees),
            IsTiled = options.IsTiled,
            GroupId = groupId
        };
    }

    private static void ApplyWatermarkOptions(PageAnnotation target, WatermarkOptions options)
    {
        var wasTiled = target.IsTiled;
        target.Text = options.Text.Trim();
        target.ColorHex = options.ColorHex;
        target.FontSize = WatermarkLayoutHelper.ClampFontSize(options.FontSize);
        target.IsBold = options.IsBold;
        target.Opacity = WatermarkLayoutHelper.ClampOpacity(options.Opacity);
        target.RotationDegrees = WatermarkLayoutHelper.ClampRotation(options.RotationDegrees);
        target.IsTiled = options.IsTiled;

        if (options.IsTiled)
        {
            var tiledBounds = WatermarkLayoutHelper.GetNormalizedBounds(WatermarkPosition.Center, isTiled: true);
            target.NormalizedX = tiledBounds.X;
            target.NormalizedY = tiledBounds.Y;
            target.NormalizedWidth = tiledBounds.Width;
            target.NormalizedHeight = tiledBounds.Height;
        }
        else if (options.Position != WatermarkPosition.KeepCurrent || wasTiled)
        {
            var effectivePosition = options.Position == WatermarkPosition.KeepCurrent
                ? WatermarkPosition.Center
                : options.Position;
            var bounds = WatermarkLayoutHelper.GetNormalizedBounds(effectivePosition, isTiled: false);
            target.NormalizedX = bounds.X;
            target.NormalizedY = bounds.Y;
            target.NormalizedWidth = bounds.Width;
            target.NormalizedHeight = bounds.Height;
        }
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
            RefreshPageSnapshot(i);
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

        Revision++;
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

        Revision++;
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
            var source = snapshot.Pages[i];
            if (i < _pageSnapshots.Count && ReferenceEquals(_pageSnapshots[i], source))
            {
                continue;
            }

            var page = Pages[i];
            var model = page.Model;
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

            if (i < _pageSnapshots.Count)
            {
                _pageSnapshots[i] = source;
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
                || a.ContentRotation != b.ContentRotation
                || !a.StrokePoints.SequenceEqual(b.StrokePoints)
                || !(a.ImageBytes ?? []).SequenceEqual(b.ImageBytes ?? []))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>復原／重做紀錄中是否還引用指定的來源檔案。</summary>
    public bool HistoryReferences(string filePath) =>
        _undoRedo.Pages.Any(p => string.Equals(p.SourceFilePath, filePath, StringComparison.OrdinalIgnoreCase))
        || Pages.Any(p => string.Equals(p.Model.SourceFilePath, filePath, StringComparison.OrdinalIgnoreCase));

    /// <summary>目前頁面與復原紀錄引用的備份檔。</summary>
    public IReadOnlyList<string> GetBackupPaths() =>
        _undoRedo.Pages
            .Concat(GetPageModels())
            .Select(p => p.SourceFilePath)
            .OfType<string>()
            .Where(HistoryBackupStore.IsBackup)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary>覆寫來源檔案前建立的備份；復原紀錄改指向備份後即可在儲存後繼續復原。</summary>
    public void MarkSaved(
        string savedFilePath,
        IReadOnlyList<PdfPageModel> reloadedPages,
        string? overwrittenPath,
        string? backupPath)
    {
        if (overwrittenPath is not null && backupPath is not null)
        {
            _undoRedo.Transform(page => Repoint(page, overwrittenPath, backupPath));
        }

        ApplySaved(savedFilePath, reloadedPages);
    }

    /// <summary>儲存後清除復原紀錄。</summary>
    public void MarkSaved(string savedFilePath, IReadOnlyList<PdfPageModel> reloadedPages)
    {
        _undoRedo.Clear();
        ApplySaved(savedFilePath, reloadedPages);
    }

    private static PdfPageModel Repoint(PdfPageModel page, string fromPath, string toPath) =>
        string.Equals(page.SourceFilePath, fromPath, StringComparison.OrdinalIgnoreCase)
            ? page.WithSource(toPath)
            : page;

    private void ApplySaved(string savedFilePath, IReadOnlyList<PdfPageModel> reloadedPages)
    {
        Revision++;
        FilePath = savedFilePath;
        var keepIndex = Math.Clamp(SelectedPageIndex, 0, Math.Max(0, reloadedPages.Count - 1));
        RebuildPages(reloadedPages, reloadedPages.Count > 0 ? keepIndex : -1);
        IsDirty = false;
        NotifyHistoryState();
    }

    private DocumentSnapshot CreateSnapshot()
    {
        if (_pageSnapshots.Count != Pages.Count)
        {
            SyncSnapshotsFromCurrentOrder();
        }

        return DocumentSnapshot.FromImmutablePages([.. _pageSnapshots], SelectedPageIndex);
    }

    private void RefreshPageSnapshot(int pageIndex)
    {
        if (pageIndex >= 0 && pageIndex < Pages.Count)
        {
            if (_pageSnapshots.Count != Pages.Count)
            {
                SyncSnapshotsFromCurrentOrder();
                return;
            }

            _pageSnapshots[pageIndex] = Pages[pageIndex].Model.Clone();
        }
    }

    private void SyncSnapshotsFromCurrentOrder()
    {
        var existingById = new Dictionary<Guid, PdfPageModel>(_pageSnapshots.Count);
        foreach (var snapshot in _pageSnapshots)
        {
            existingById[snapshot.Id] = snapshot;
        }

        _pageSnapshots.Clear();
        for (var i = 0; i < Pages.Count; i++)
        {
            var model = Pages[i].Model;
            if (existingById.TryGetValue(model.Id, out var existing))
            {
                _pageSnapshots.Add(existing);
            }
            else
            {
                _pageSnapshots.Add(model.Clone());
            }
        }
    }

    private void RecordHistory()
    {
        _undoRedo.Record(CreateSnapshot());
        NotifyHistoryState();
    }

    private void MarkDirty()
    {
        Revision++;
        IsDirty = true;
        NotifyHistoryState();
    }

    private void RebuildPages(IReadOnlyList<PdfPageModel> models, int selectedIndex)
    {
        Pages.Clear();
        _pageSnapshots.Clear();
        for (var i = 0; i < models.Count; i++)
        {
            var cloned = models[i].Clone();
            Pages.Add(new PageThumbnailViewModel(cloned, i + 1));
            _pageSnapshots.Add(models[i].Clone());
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
