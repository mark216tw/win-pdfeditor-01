using Com.Mark.SimplePdfEditor.Models;
using Com.Mark.SimplePdfEditor.Services;
using Com.Mark.SimplePdfEditor.ViewModels;
using Microsoft.Extensions.Logging.Abstractions;

namespace Com.Mark.SimplePdfEditor.Tests;

public sealed class FeatureEnhancementTests
{
    private static string CreateTempDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), "SimplePdfEditorTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }

    private static void TryDeleteDirectory(string directory)
    {
        try
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
        catch
        {
            // 忽略測試暫存目錄清理失敗
        }
    }

    [Fact]
    public async Task AnnotationStore_SaveAndApply_RestoresEditableAnnotations()
    {
        var tempDir = CreateTempDirectory();
        try
        {
            var editService = new PdfSharpEditService(NullLogger<PdfSharpEditService>.Instance);
            var store = new AnnotationStore(NullLogger<AnnotationStore>.Instance);
            var pdfPath = Path.Combine(tempDir, "editable.pdf");

            var page = new PdfPageModel();
            page.Annotations.Add(new PageAnnotation
            {
                Kind = AnnotationKind.Text,
                NormalizedX = 0.1,
                NormalizedY = 0.15,
                NormalizedWidth = 0.4,
                NormalizedHeight = 0.08,
                Text = "可編輯標註",
                FontSize = 20,
                IsBold = true,
                ColorHex = "#FF1967D2"
            });
            page.Annotations.Add(new PageAnnotation
            {
                Kind = AnnotationKind.Ink,
                ColorHex = "#FFD32F2F",
                StrokeThickness = 3.5,
                StrokePoints = [new NormalizedPoint(0.1, 0.5), new NormalizedPoint(0.3, 0.55)]
            });

            await editService.SaveDocumentAsync([page], pdfPath, flattenAnnotations: false);
            await store.SaveAsync(pdfPath, [page]);

            var sidecarPath = store.GetSidecarPath(pdfPath);
            Assert.True(File.Exists(sidecarPath));

            var reloaded = await editService.LoadPagesAsync(pdfPath);
            Assert.Empty(reloaded[0].Annotations);

            var applied = await store.ApplyToPagesAsync(pdfPath, reloaded);
            Assert.True(applied);
            Assert.Equal(2, reloaded[0].Annotations.Count);
            var text = reloaded[0].Annotations[0];
            Assert.Equal(AnnotationKind.Text, text.Kind);
            Assert.Equal("可編輯標註", text.Text);
            Assert.True(text.IsBold);
            Assert.Equal(20, text.FontSize);
            Assert.Equal(2, reloaded[0].Annotations[1].StrokePoints.Count);
        }
        finally
        {
            TryDeleteDirectory(tempDir);
        }
    }

    [Fact]
    public async Task AnnotationStore_RejectsSidecarWhenPdfChanged()
    {
        var tempDir = CreateTempDirectory();
        try
        {
            var store = new AnnotationStore(NullLogger<AnnotationStore>.Instance);
            var pdfPath = Path.Combine(tempDir, "changed.pdf");
            await File.WriteAllBytesAsync(pdfPath, [1, 2, 3, 4]);

            var page = new PdfPageModel();
            page.Annotations.Add(new PageAnnotation { Kind = AnnotationKind.Highlight, NormalizedWidth = 0.2, NormalizedHeight = 0.05 });
            await store.SaveAsync(pdfPath, [page]);

            await File.WriteAllBytesAsync(pdfPath, [1, 2, 3, 4, 5, 6]);

            var reloaded = new List<PdfPageModel> { new() };
            var applied = await store.ApplyToPagesAsync(pdfPath, reloaded);
            Assert.False(applied);
            Assert.Empty(reloaded[0].Annotations);
        }
        finally
        {
            TryDeleteDirectory(tempDir);
        }
    }

    [Fact]
    public async Task PdfTextService_SearchFindsMatchesWithRectsAndExtractsPageText()
    {
        var tempDir = CreateTempDirectory();
        try
        {
            var editService = new PdfSharpEditService(NullLogger<PdfSharpEditService>.Instance);
            var textService = new PdfTextService(NullLogger<PdfTextService>.Instance);
            var pdfPath = Path.Combine(tempDir, "searchable.pdf");

            var page = new PdfPageModel();
            page.Annotations.Add(new PageAnnotation
            {
                Kind = AnnotationKind.Text,
                NormalizedX = 0.1,
                NormalizedY = 0.1,
                NormalizedWidth = 0.8,
                NormalizedHeight = 0.1,
                Text = "Hello Search World",
                FontSize = 18
            });
            await editService.SaveDocumentAsync([page], pdfPath, flattenAnnotations: true);

            var pages = await editService.LoadPagesAsync(pdfPath);
            var pageText = await textService.GetPageTextAsync(pages[0]);
            Assert.Contains("Search", pageText);

            var matches = await textService.SearchAsync(pages, "search");
            Assert.NotEmpty(matches);
            Assert.All(matches, m =>
            {
                Assert.Equal(0, m.PageIndex);
                Assert.NotEmpty(m.Rects);
            });

            var noMatches = await textService.SearchAsync(pages, "不存在字串XYZ");
            Assert.Empty(noMatches);
        }
        finally
        {
            TryDeleteDirectory(tempDir);
        }
    }

    [Fact]
    public async Task PdfSharpEditService_FlattenToggleControlsAnnotationTextInOutput()
    {
        var tempDir = CreateTempDirectory();
        try
        {
            var editService = new PdfSharpEditService(NullLogger<PdfSharpEditService>.Instance);
            var textService = new PdfTextService(NullLogger<PdfTextService>.Instance);
            var page = new PdfPageModel();
            page.Annotations.Add(new PageAnnotation
            {
                Kind = AnnotationKind.Text,
                NormalizedX = 0.1,
                NormalizedY = 0.1,
                NormalizedWidth = 0.8,
                NormalizedHeight = 0.1,
                Text = "FlattenMarkerText",
                FontSize = 18
            });

            var editablePath = Path.Combine(tempDir, "editable.pdf");
            var flattenedPath = Path.Combine(tempDir, "flattened.pdf");
            await editService.SaveDocumentAsync([page], editablePath, flattenAnnotations: false);
            await editService.SaveDocumentAsync([page], flattenedPath, flattenAnnotations: true);

            var editablePages = await editService.LoadPagesAsync(editablePath);
            var flattenedPages = await editService.LoadPagesAsync(flattenedPath);

            Assert.DoesNotContain("FlattenMarkerText", await textService.GetPageTextAsync(editablePages[0]));
            Assert.Contains("FlattenMarkerText", await textService.GetPageTextAsync(flattenedPages[0]));
        }
        finally
        {
            TryDeleteDirectory(tempDir);
        }
    }

    [Fact]
    public void DocumentTabViewModel_BatchRotateDuplicateDeleteAndReorder_WorkWithUndo()
    {
        var initialPages = new List<PdfPageModel>
        {
            new() { BaseWidthPoints = 595, BaseHeightPoints = 842 },
            new() { BaseWidthPoints = 595, BaseHeightPoints = 842 },
            new() { BaseWidthPoints = 595, BaseHeightPoints = 842 }
        };
        var vm = new DocumentTabViewModel("batch.pdf", initialPages, 1.0);

        vm.RotatePages([0, 2], 90);
        Assert.Equal(90, vm.Pages[0].Model.RotationDegrees);
        Assert.Equal(0, vm.Pages[1].Model.RotationDegrees);
        Assert.Equal(90, vm.Pages[2].Model.RotationDegrees);

        var originalAnnotation = new PageAnnotation { Kind = AnnotationKind.Highlight, NormalizedWidth = 0.3, NormalizedHeight = 0.1 };
        vm.AddAnnotationToPage(0, originalAnnotation);
        vm.DuplicatePages([0]);
        Assert.Equal(4, vm.PageCount);
        Assert.NotEqual(vm.Pages[0].Model.Id, vm.Pages[1].Model.Id);
        Assert.NotEqual(vm.Pages[0].Model.Annotations[0].Id, vm.Pages[1].Model.Annotations[0].Id);

        Assert.True(vm.DeletePages([1, 3]));
        Assert.Equal(2, vm.PageCount);

        vm.DuplicatePages([0, 1]);
        Assert.Equal(4, vm.PageCount);
        var beforeOrder = vm.Pages.Select(p => p.Model.Id).ToList();
        var previousPages = vm.Pages.Select(p => p.Model.Clone()).ToList();
        var moved = vm.Pages[3];
        vm.Pages.Move(3, 0);
        vm.CommitThumbnailReorder(previousPages, 0);
        Assert.True(vm.IsDirty);
        Assert.NotEqual(beforeOrder[0], vm.Pages[0].Model.Id);
        Assert.Same(moved, vm.Pages[0]);

        Assert.True(vm.Undo());
        Assert.Equal(beforeOrder, vm.Pages.Select(p => p.Model.Id).ToList());
    }

    [Fact]
    public void DocumentTabViewModel_AnnotationUndoRedo_AppliesInPlaceWithoutRebuildingPages()
    {
        var vm = new DocumentTabViewModel(
            "annotations.pdf",
            [new PdfPageModel(), new PdfPageModel()],
            1.0);
        var pageBefore = vm.Pages[0];
        var modelBefore = pageBefore.Model;

        var annotation = new PageAnnotation
        {
            Kind = AnnotationKind.Rectangle,
            NormalizedX = 0.1,
            NormalizedY = 0.1,
            NormalizedWidth = 0.3,
            NormalizedHeight = 0.2
        };
        vm.AddAnnotationToPage(0, annotation);

        var undoChange = vm.UndoWithChange();
        Assert.NotNull(undoChange);
        Assert.False(undoChange.StructureChanged);
        Assert.Equal([0], undoChange.OverlayChangedPages);
        Assert.Empty(undoChange.RasterChangedPages);
        Assert.Same(pageBefore, vm.Pages[0]);
        Assert.Same(modelBefore, vm.Pages[0].Model);
        Assert.Empty(modelBefore.Annotations);

        var redoChange = vm.RedoWithChange();
        Assert.NotNull(redoChange);
        Assert.False(redoChange.StructureChanged);
        Assert.Equal([0], redoChange.OverlayChangedPages);
        Assert.Empty(redoChange.RasterChangedPages);
        Assert.Same(pageBefore, vm.Pages[0]);
        Assert.Same(modelBefore, vm.Pages[0].Model);
        var restored = Assert.Single(modelBefore.Annotations);
        Assert.Equal(annotation.Id, restored.Id);
    }

    [Fact]
    public void DocumentTabViewModel_RotationUndo_ReportsRasterAndOverlayChanges()
    {
        var vm = new DocumentTabViewModel(
            "rotation.pdf",
            [new PdfPageModel(), new PdfPageModel()],
            1.0);
        var pageBefore = vm.Pages[1];
        var modelBefore = pageBefore.Model;

        vm.RotatePages([1], 90);
        Assert.Equal(90, modelBefore.RotationDegrees);

        var undoChange = vm.UndoWithChange();
        Assert.NotNull(undoChange);
        Assert.False(undoChange.StructureChanged);
        Assert.Equal([1], undoChange.RasterChangedPages);
        Assert.Equal([1], undoChange.OverlayChangedPages);
        Assert.Equal(0, modelBefore.RotationDegrees);
        Assert.Same(pageBefore, vm.Pages[1]);
        Assert.Same(modelBefore, vm.Pages[1].Model);
    }

    [Fact]
    public void DocumentTabViewModel_ReorderUndo_ReportsStructuralChange()
    {
        var vm = new DocumentTabViewModel(
            "reorder.pdf",
            [new PdfPageModel(), new PdfPageModel()],
            1.0);
        var originalOrder = vm.Pages.Select(p => p.Model.Id).ToList();
        var previousPages = vm.Pages.Select(p => p.Model.Clone()).ToList();
        vm.Pages.Move(1, 0);
        vm.CommitThumbnailReorder(previousPages, 0);

        var undoChange = vm.UndoWithChange();
        Assert.NotNull(undoChange);
        Assert.True(undoChange.StructureChanged);
        Assert.Equal([0, 1], undoChange.OverlayChangedPages);
        Assert.Equal([0, 1], undoChange.RasterChangedPages);
        Assert.Equal(originalOrder, vm.Pages.Select(p => p.Model.Id).ToList());
    }
}
