using Com.Mark.SimplePdfEditor.Helpers;
using Com.Mark.SimplePdfEditor.Models;
using Com.Mark.SimplePdfEditor.Services;
using Com.Mark.SimplePdfEditor.ViewModels;
using Microsoft.Extensions.Logging.Abstractions;

namespace Com.Mark.SimplePdfEditor.Tests;

public sealed class WatermarkAndMosaicTests
{
    [Fact]
    public void WatermarkLayoutHelper_ClampsPropertiesAndComputesBounds()
    {
        Assert.Equal(WatermarkLayoutHelper.MinFontSize, WatermarkLayoutHelper.ClampFontSize(4));
        Assert.Equal(WatermarkLayoutHelper.MaxFontSize, WatermarkLayoutHelper.ClampFontSize(200));
        Assert.Equal(WatermarkLayoutHelper.MinOpacity, WatermarkLayoutHelper.ClampOpacity(0.0));
        Assert.Equal(WatermarkLayoutHelper.MaxOpacity, WatermarkLayoutHelper.ClampOpacity(2.5));
        Assert.Equal(-180.0, WatermarkLayoutHelper.ClampRotation(-300));
        Assert.Equal(180.0, WatermarkLayoutHelper.ClampRotation(300));

        var tiled = WatermarkLayoutHelper.GetNormalizedBounds(WatermarkPosition.TopLeft, isTiled: true);
        Assert.Equal(0.0, tiled.X);
        Assert.Equal(0.0, tiled.Y);
        Assert.Equal(1.0, tiled.Width);
        Assert.Equal(1.0, tiled.Height);

        var topLeft = WatermarkLayoutHelper.GetNormalizedBounds(WatermarkPosition.TopLeft, isTiled: false);
        var bottomRight = WatermarkLayoutHelper.GetNormalizedBounds(WatermarkPosition.BottomRight, isTiled: false);
        Assert.True(topLeft.X < bottomRight.X);
        Assert.True(topLeft.Y < bottomRight.Y);

        var centers = WatermarkLayoutHelper.CalculateTileCenters(595, 842, "機密文件", 36, isBold: true);
        Assert.True(centers.Count >= 4);
        Assert.All(centers, pt =>
        {
            Assert.InRange(pt.X, -0.5, 1.5);
            Assert.InRange(pt.Y, 0.0, 1.5);
        });
    }

    [Fact]
    public void DocumentTab_WatermarkAddEditGroupAndUndoRedo_WorksEndToEnd()
    {
        var pages = new List<PdfPageModel>
        {
            new() { BaseWidthPoints = 595, BaseHeightPoints = 842 },
            new() { BaseWidthPoints = 595, BaseHeightPoints = 842 },
            new() { BaseWidthPoints = 595, BaseHeightPoints = 842 }
        };
        var tab = new DocumentTabViewModel("watermark.pdf", pages, 1.0);

        tab.AddWatermark(new WatermarkOptions
        {
            Text = "機密草稿",
            ColorHex = "#FFD32F2F",
            FontSize = 48,
            IsBold = true,
            Opacity = 0.25,
            RotationDegrees = -45,
            IsTiled = false,
            Position = WatermarkPosition.Center,
            ApplyToAllPages = true
        });

        Assert.All(tab.Pages, p => Assert.Single(p.Model.Annotations));
        var firstWm = tab.Pages[0].Model.Annotations[0];
        Assert.NotNull(firstWm.GroupId);
        Assert.Equal(3, tab.CountWatermarksInGroup(firstWm.GroupId));
        Assert.Equal(-45, firstWm.RotationDegrees);
        Assert.Equal(0.25, firstWm.Opacity, 3);
        Assert.True(firstWm.IsBold);

        // 單獨移動第 1 頁浮水印後再編輯（保留位置 + 群組同步更新）
        tab.UpdateAnnotationOnPage(0, firstWm.Id, a =>
        {
            a.NormalizedX = 0.22;
            a.NormalizedY = 0.31;
        });

        var updated = tab.UpdateWatermark(
            0,
            firstWm.Id,
            new WatermarkOptions
            {
                Text = "正式核准",
                ColorHex = "#FF1967D2",
                FontSize = 36,
                IsBold = false,
                Opacity = 0.40,
                RotationDegrees = 15,
                IsTiled = false,
                Position = WatermarkPosition.KeepCurrent
            },
            applyToGroup: true);

        Assert.True(updated);
        Assert.All(tab.Pages, p =>
        {
            var wm = Assert.Single(p.Model.Annotations);
            Assert.Equal("正式核准", wm.Text);
            Assert.Equal("#FF1967D2", wm.ColorHex);
            Assert.Equal(36, wm.FontSize);
            Assert.False(wm.IsBold);
            Assert.Equal(0.40, wm.Opacity, 3);
            Assert.Equal(15, wm.RotationDegrees);
        });
        // 第 1 頁維持移動後的位置
        Assert.Equal(0.22, tab.Pages[0].Model.Annotations[0].NormalizedX, 3);
        Assert.Equal(0.31, tab.Pages[0].Model.Annotations[0].NormalizedY, 3);

        // 切換為全頁平鋪並同步更新
        Assert.True(tab.UpdateWatermark(
            0,
            firstWm.Id,
            new WatermarkOptions
            {
                Text = "平鋪浮水印",
                ColorHex = "#FF5C6470",
                FontSize = 32,
                IsBold = true,
                Opacity = 0.20,
                RotationDegrees = -30,
                IsTiled = true
            },
            applyToGroup: true));
        Assert.All(tab.Pages, p =>
        {
            var wm = Assert.Single(p.Model.Annotations);
            Assert.True(wm.IsTiled);
            Assert.Equal(1.0, wm.NormalizedWidth);
            Assert.Equal(1.0, wm.NormalizedHeight);
        });

        // 復原應回到非平鋪「正式核准」
        Assert.True(tab.Undo());
        Assert.All(tab.Pages, p =>
        {
            var wm = Assert.Single(p.Model.Annotations);
            Assert.False(wm.IsTiled);
            Assert.Equal("正式核准", wm.Text);
        });

        // 刪除同組浮水印
        Assert.True(tab.RemoveWatermarkGroup(firstWm.GroupId!.Value));
        Assert.All(tab.Pages, p => Assert.Empty(p.Model.Annotations));
        Assert.True(tab.Undo());
        Assert.Equal(3, tab.CountWatermarksInGroup(firstWm.GroupId));
    }

    [Fact]
    public async Task PdfSharpEditService_AndAnnotationStore_RoundTripWatermarkAndMosaicProperties()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "SimplePdfEditorTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var editService = new PdfSharpEditService(NullLogger<PdfSharpEditService>.Instance);
            var store = new AnnotationStore(NullLogger<AnnotationStore>.Instance);

            var groupId = Guid.NewGuid();
            var page1 = new PdfPageModel { BaseWidthPoints = 595, BaseHeightPoints = 842 };
            page1.Annotations.Add(new PageAnnotation
            {
                Kind = AnnotationKind.Watermark,
                NormalizedX = 0.2,
                NormalizedY = 0.3,
                NormalizedWidth = 0.6,
                NormalizedHeight = 0.16,
                Text = "旋轉浮水印",
                FontSize = 42,
                IsBold = true,
                ColorHex = "#FF1967D2",
                Opacity = 0.35,
                RotationDegrees = -25,
                IsTiled = false,
                GroupId = groupId
            });
            page1.Annotations.Add(new PageAnnotation
            {
                Kind = AnnotationKind.Mosaic,
                NormalizedX = 0.1,
                NormalizedY = 0.1,
                NormalizedWidth = 0.25,
                NormalizedHeight = 0.12,
                MosaicBlockSize = 16.0
            });

            var page2 = new PdfPageModel { BaseWidthPoints = 595, BaseHeightPoints = 842 };
            page2.Annotations.Add(new PageAnnotation
            {
                Kind = AnnotationKind.Watermark,
                NormalizedX = 0.0,
                NormalizedY = 0.0,
                NormalizedWidth = 1.0,
                NormalizedHeight = 1.0,
                Text = "平鋪測試",
                FontSize = 36,
                IsBold = false,
                ColorHex = "#FF5C6470",
                Opacity = 0.20,
                RotationDegrees = 30,
                IsTiled = true,
                GroupId = groupId
            });

            // 1. 測試扁平化匯出單一與平鋪浮水印不拋錯且產出有效 PDF
            var flattenedPath = Path.Combine(tempDir, "flattened.pdf");
            await editService.SaveDocumentAsync([page1, page2], flattenedPath, flattenAnnotations: true);
            var flattenedPages = await editService.LoadPagesAsync(flattenedPath);
            Assert.Equal(2, flattenedPages.Count);

            // 2. 測試可編輯內嵌儲存完整往返保留所有新屬性
            var editablePath = Path.Combine(tempDir, "editable.pdf");
            await editService.SaveDocumentAsync([page1, page2], editablePath, flattenAnnotations: false);
            var reloaded = await editService.LoadPagesAsync(editablePath);
            var restored = await store.ApplyToPagesAsync(editablePath, reloaded);

            Assert.True(restored);
            var wm1 = reloaded[0].Annotations[0];
            Assert.Equal(AnnotationKind.Watermark, wm1.Kind);
            Assert.Equal(-25, wm1.RotationDegrees);
            Assert.Equal(0.35, wm1.Opacity, 3);
            Assert.False(wm1.IsTiled);
            Assert.Equal(groupId, wm1.GroupId);

            var mosaic1 = reloaded[0].Annotations[1];
            Assert.Equal(AnnotationKind.Mosaic, mosaic1.Kind);
            Assert.Equal(16.0, mosaic1.MosaicBlockSize);

            var wm2 = reloaded[1].Annotations[0];
            Assert.True(wm2.IsTiled);
            Assert.Equal(30, wm2.RotationDegrees);
            Assert.Equal(groupId, wm2.GroupId);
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
    public void MosaicHelper_ClampsBlockSizeAndAnnotationClonePreservesMosaicBlockSize()
    {
        Assert.Equal(MosaicHelper.MinBlockSizePoints, MosaicHelper.ClampBlockSizePoints(0.5));
        Assert.Equal(MosaicHelper.MaxBlockSizePoints, MosaicHelper.ClampBlockSizePoints(100));
        Assert.Equal(MosaicHelper.DefaultBlockSizePoints, MosaicHelper.ClampBlockSizePoints(double.NaN));
        Assert.Contains(MosaicHelper.DefaultBlockSizePoints, MosaicHelper.BlockSizePresets);

        var original = new PageAnnotation
        {
            Kind = AnnotationKind.Mosaic,
            NormalizedX = 0.1,
            NormalizedY = 0.2,
            NormalizedWidth = 0.3,
            NormalizedHeight = 0.15,
            MosaicBlockSize = 22.0
        };
        var cloned = original.Clone(newIdentity: true);
        Assert.Equal(22.0, cloned.MosaicBlockSize);
    }
}
