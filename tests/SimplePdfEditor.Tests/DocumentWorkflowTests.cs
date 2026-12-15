using Com.Mark.SimplePdfEditor.Helpers;
using Com.Mark.SimplePdfEditor.Models;
using Com.Mark.SimplePdfEditor.Services;
using Com.Mark.SimplePdfEditor.ViewModels;
using Microsoft.Extensions.Logging.Abstractions;

namespace Com.Mark.SimplePdfEditor.Tests;

public sealed class DocumentWorkflowTests
{
    [Fact]
    public void DocumentTabViewModel_RotateInsertDeleteAndUndoRedo_WorksConsistently()
    {
        var initialPages = new List<PdfPageModel>
        {
            new() { BaseWidthPoints = 595, BaseHeightPoints = 842 },
            new() { BaseWidthPoints = 595, BaseHeightPoints = 842 }
        };

        var vm = new DocumentTabViewModel("sample.pdf", initialPages, 1.0);

        Assert.Equal(2, vm.PageCount);
        Assert.False(vm.IsDirty);
        Assert.False(vm.CanUndo);

        vm.RotateCurrentPage(90);
        Assert.Equal(90, vm.SelectedPage!.RotationDegrees);
        Assert.True(vm.IsDirty);
        Assert.True(vm.CanUndo);

        vm.InsertBlankPageAfterCurrent();
        Assert.Equal(3, vm.PageCount);
        Assert.Equal(1, vm.SelectedPageIndex);

        Assert.True(vm.DeleteCurrentPage());
        Assert.Equal(2, vm.PageCount);

        Assert.True(vm.Undo());
        Assert.Equal(3, vm.PageCount);

        Assert.True(vm.Redo());
        Assert.Equal(2, vm.PageCount);
    }

    [Fact]
    public async Task PdfSharpEditService_SaveMergeAndExport_ProducesValidPdfFiles()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "SimplePdfEditorTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            var service = new PdfSharpEditService(NullLogger<PdfSharpEditService>.Instance);
            var file1 = Path.Combine(tempDir, "doc1.pdf");
            var file2 = Path.Combine(tempDir, "doc2.pdf");
            var merged = Path.Combine(tempDir, "merged.pdf");
            var exported = Path.Combine(tempDir, "exported.pdf");

            var page1 = new PdfPageModel();
            page1.Annotations.Add(new PageAnnotation
            {
                Kind = AnnotationKind.Text,
                NormalizedX = 0.1,
                NormalizedY = 0.1,
                NormalizedWidth = 0.3,
                NormalizedHeight = 0.05,
                Text = "簡單PDF編輯器測試",
                FontSize = 14,
                IsBold = true
            });
            page1.Annotations.Add(new PageAnnotation
            {
                Kind = AnnotationKind.Highlight,
                NormalizedX = 0.1,
                NormalizedY = 0.2,
                NormalizedWidth = 0.25,
                NormalizedHeight = 0.03
            });

            await service.SaveDocumentAsync([page1, new PdfPageModel { RotationDegrees = 90 }], file1);
            await service.SaveDocumentAsync([new PdfPageModel()], file2);

            var loaded1 = await service.LoadPagesAsync(file1);
            Assert.Equal(2, loaded1.Count);

            await service.MergeFilesAsync([file1, file2], merged);
            var loadedMerged = await service.LoadPagesAsync(merged);
            Assert.Equal(3, loadedMerged.Count);

            await service.ExportSinglePageAsync(loadedMerged[0], exported);
            var loadedExported = await service.LoadPagesAsync(exported);
            Assert.Single(loadedExported);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public async Task SettingsService_SaveAndLoad_PreservesWindowState()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "SimplePdfEditorTests", Guid.NewGuid().ToString("N"));
        var settingsPath = Path.Combine(tempDir, "settings.json");

        try
        {
            var service = new SettingsService(NullLogger<SettingsService>.Instance, settingsPath);
            var original = new UserSettings
            {
                WindowX = 120,
                WindowY = 80,
                WindowWidth = 1440,
                WindowHeight = 900,
                IsMaximized = true,
                ThemeMode = "Dark",
                IsSidebarOpen = false,
                RecentFiles = ["C:\\Docs\\a.pdf"]
            };

            await service.SaveAsync(original);
            var loaded = await service.LoadAsync();

            Assert.Equal(120, loaded.WindowX);
            Assert.Equal(80, loaded.WindowY);
            Assert.Equal(1440, loaded.WindowWidth);
            Assert.Equal(900, loaded.WindowHeight);
            Assert.True(loaded.IsMaximized);
            Assert.Equal("Dark", loaded.ThemeMode);
            Assert.False(loaded.IsSidebarOpen);
            Assert.Single(loaded.RecentFiles);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public async Task PdfSharpEditService_Phase2AnnotationsAndWatermarkAndPageNumbers_SavesValidPdf()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "SimplePdfEditorTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            var vm = new DocumentTabViewModel(
                "phase2.pdf",
                [new PdfPageModel(), new PdfPageModel()],
                1.0);

            // 1x1 紅色 PNG
            var tinyPng = Convert.FromBase64String(
                "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8DwHwAFBQIAX8jx0gAAAABJRU5ErkJggg==");

            vm.AddAnnotationToCurrentPage(new PageAnnotation
            {
                Kind = AnnotationKind.Ink,
                ColorHex = "#FFD32F2F",
                StrokeThickness = 3.0,
                StrokePoints =
                [
                    new NormalizedPoint(0.1, 0.1),
                    new NormalizedPoint(0.2, 0.15),
                    new NormalizedPoint(0.3, 0.12)
                ]
            });

            vm.AddAnnotationToCurrentPage(new PageAnnotation
            {
                Kind = AnnotationKind.Rectangle,
                NormalizedX = 0.2,
                NormalizedY = 0.25,
                NormalizedWidth = 0.3,
                NormalizedHeight = 0.15,
                ColorHex = "#FF1967D2",
                StrokeThickness = 2.0
            });

            vm.AddAnnotationToCurrentPage(new PageAnnotation
            {
                Kind = AnnotationKind.Ellipse,
                NormalizedX = 0.55,
                NormalizedY = 0.25,
                NormalizedWidth = 0.2,
                NormalizedHeight = 0.12,
                ColorHex = "#FF227A48",
                StrokeThickness = 2.5
            });

            vm.AddAnnotationToCurrentPage(new PageAnnotation
            {
                Kind = AnnotationKind.Image,
                NormalizedX = 0.2,
                NormalizedY = 0.5,
                NormalizedWidth = 0.2,
                NormalizedHeight = 0.1,
                ImageBytes = tinyPng
            });

            vm.AddWatermark("機密文件", "#FFD32F2F", applyToAllPages: true);
            vm.AddPageNumbers("#FF5C6470");

            Assert.Equal(6, vm.Pages[0].Model.Annotations.Count);
            Assert.Equal(2, vm.Pages[1].Model.Annotations.Count);

            var service = new PdfSharpEditService(NullLogger<PdfSharpEditService>.Instance);
            var outputPath = Path.Combine(tempDir, "phase2_out.pdf");
            await service.SaveDocumentAsync(vm.GetPageModels(), outputPath);

            var reloaded = await service.LoadPagesAsync(outputPath);
            Assert.Equal(2, reloaded.Count);
            Assert.True(new FileInfo(outputPath).Length > 0);

            // 驗證浮水印與頁碼可一鍵復原
            Assert.True(vm.Undo());
            Assert.Single(vm.Pages[1].Model.Annotations);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public void ColorHexHelper_ParseArgb_HandlesValidAndFallbackHex()
    {
        var (a1, r1, g1, b1) = ColorHexHelper.ParseArgb("#801967D2");
        Assert.Equal(0x80, a1);
        Assert.Equal(0x19, r1);
        Assert.Equal(0x67, g1);
        Assert.Equal(0xD2, b1);

        var (a2, r2, g2, b2) = ColorHexHelper.ParseArgb("D32F2F");
        Assert.Equal(255, a2);
        Assert.Equal(0xD3, r2);
        Assert.Equal(0x2F, g2);
        Assert.Equal(0x2F, b2);
    }

    [Fact]
    public void DocumentTabViewModel_UpdateAnnotationOnPage_SupportsReEditAndUndoRedo()
    {
        var vm = new DocumentTabViewModel(
            "reedit.pdf",
            [new PdfPageModel(), new PdfPageModel()],
            1.0);

        var textAnn = new PageAnnotation
        {
            Kind = AnnotationKind.Text,
            NormalizedX = 0.1,
            NormalizedY = 0.1,
            NormalizedWidth = 0.25,
            NormalizedHeight = 0.05,
            Text = "原始文字",
            FontSize = 14,
            ColorHex = "#FF1A1D24"
        };

        // 驗證跨頁（第 2 頁，index = 1）新增與再編輯
        vm.AddAnnotationToPage(1, textAnn);
        Assert.Single(vm.Pages[1].Model.Annotations);

        var updated = vm.UpdateAnnotationOnPage(1, textAnn.Id, a =>
        {
            a.Text = "修改後文字";
            a.NormalizedX = 0.3;
            a.NormalizedY = 0.4;
            a.NormalizedWidth = 0.35;
            a.NormalizedHeight = 0.08;
            a.ColorHex = "#FFD32F2F";
            a.FontSize = 18;
        });

        Assert.True(updated);
        var current = Assert.Single(vm.Pages[1].Model.Annotations);
        Assert.Equal("修改後文字", current.Text);
        Assert.Equal(0.3, current.NormalizedX);
        Assert.Equal("#FFD32F2F", current.ColorHex);
        Assert.Equal(18, current.FontSize);

        // Undo 應還原至修改前狀態
        Assert.True(vm.Undo());
        var reverted = Assert.Single(vm.Pages[1].Model.Annotations);
        Assert.Equal("原始文字", reverted.Text);
        Assert.Equal(0.1, reverted.NormalizedX);

        // Redo 應套用修改後狀態
        Assert.True(vm.Redo());
        var redone = Assert.Single(vm.Pages[1].Model.Annotations);
        Assert.Equal("修改後文字", redone.Text);
        Assert.Equal(0.3, redone.NormalizedX);

        // 粗體屬性可更新並隨復原還原
        Assert.True(vm.UpdateAnnotationOnPage(1, redone.Id, a => a.IsBold = true));
        Assert.True(vm.Pages[1].Model.Annotations[0].IsBold);
        Assert.True(vm.Undo());
        Assert.False(vm.Pages[1].Model.Annotations[0].IsBold);
    }
}
