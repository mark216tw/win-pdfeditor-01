using System.ComponentModel;
using System.Reflection;
using System.Runtime.InteropServices;
using Com.Mark.SimplePdfEditor.Helpers;
using Com.Mark.SimplePdfEditor.Models;
using Com.Mark.SimplePdfEditor.Services;
using Com.Mark.SimplePdfEditor.ViewModels;
using Microsoft.Extensions.Logging;
using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Text;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Shapes;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.System;
using Windows.UI.Core;
using WinRT.Interop;

namespace Com.Mark.SimplePdfEditor.Views;

public sealed partial class MainWindow : Window
{
    // ─── 事件處理：檔案選單與分頁 ────────────────────────────

    private async void OpenFile_Click(object sender, RoutedEventArgs e)
    {
        var filePath = await _dialogService.PickSinglePdfFileAsync();
        if (!string.IsNullOrEmpty(filePath))
        {
            await OpenDocumentWithPasswordPromptAsync(filePath);
        }
    }

    private async void DocumentTabView_AddTabButtonClick(TabView sender, object args)
    {
        var filePath = await _dialogService.PickSinglePdfFileAsync();
        if (!string.IsNullOrEmpty(filePath))
        {
            await OpenDocumentWithPasswordPromptAsync(filePath);
        }
    }

    private Task<DocumentTabViewModel?> OpenDocumentWithPasswordPromptAsync(string filePath) =>
        _viewModel.OpenDocumentAsync(filePath, _dialogService.PromptPdfPasswordAsync);

    private void CopySelectedAnnotation_Click(object sender, RoutedEventArgs e) =>
        CopySelectedAnnotationInternal();

    private async void PasteAnnotation_Click(object sender, RoutedEventArgs e) =>
        await PasteAnnotationInternalAsync();

    private void CopySelectedAnnotationInternal()
    {
        var selected = GetSelectedAnnotation();
        if (selected is null)
        {
            return;
        }

        _copiedAnnotation = selected.Value.Annotation.Clone(newIdentity: true);
        UpdateUiState();
        _viewModel.ShowInfo(_resourceService.GetString("StatusAnnotationCopied"));
    }

    private async Task PasteAnnotationInternalAsync()
    {
        var doc = _viewModel.ActiveDocument;
        if (doc is null || _copiedAnnotation is null || doc.SelectedPageIndex < 0)
        {
            return;
        }

        var pasted = _copiedAnnotation.Clone(newIdentity: true);
        pasted.NormalizedX = Math.Clamp(pasted.NormalizedX + 0.02, 0.0, Math.Max(0.0, 1.0 - pasted.NormalizedWidth));
        pasted.NormalizedY = Math.Clamp(pasted.NormalizedY + 0.02, 0.0, Math.Max(0.0, 1.0 - pasted.NormalizedHeight));
        if (pasted.Kind == AnnotationKind.Ink && pasted.StrokePoints.Count > 0)
        {
            for (var i = 0; i < pasted.StrokePoints.Count; i++)
            {
                var pt = pasted.StrokePoints[i];
                pasted.StrokePoints[i] = new NormalizedPoint(
                    Math.Clamp(pt.X + 0.02, 0.0, 1.0),
                    Math.Clamp(pt.Y + 0.02, 0.0, 1.0));
            }
        }

        // 下一次貼上繼續往右下微移，方便連貼
        _copiedAnnotation = pasted.Clone(newIdentity: true);

        var pageIndex = doc.SelectedPageIndex;
        doc.AddAnnotationToPage(pageIndex, pasted);
        if (pageIndex < _pageHosts.Count)
        {
            var host = _pageHosts[pageIndex];
            if (IsEditableAnnotation(pasted.Kind))
            {
                SelectAnnotation(pageIndex, pasted.Id, renderOverlays: false);
            }

            await RenderAnnotationOverlayAsync(host);
        }

        UpdateUiState();
        _viewModel.ShowInfo(_resourceService.GetString("StatusAnnotationPasted"));
    }

    private async Task NudgeSelectedAnnotationAsync(double dx, double dy)
    {
        var selected = GetSelectedAnnotation();
        var doc = _viewModel.ActiveDocument;
        if (selected is null || doc is null || _isMosaicGenerating)
        {
            return;
        }

        var (host, annotation) = selected.Value;
        if (annotation.Kind == AnnotationKind.Watermark && annotation.IsTiled)
        {
            return;
        }

        var nextX = Math.Clamp(annotation.NormalizedX + dx, 0.0, Math.Max(0.0, 1.0 - annotation.NormalizedWidth));
        var nextY = Math.Clamp(annotation.NormalizedY + dy, 0.0, Math.Max(0.0, 1.0 - annotation.NormalizedHeight));

        if (annotation.Kind == AnnotationKind.Mosaic)
        {
            _isMosaicGenerating = true;
            byte[]? patch = null;
            try
            {
                patch = await _pageMosaicService.CreateMosaicPatchAsync(
                    host.Model,
                    nextX,
                    nextY,
                    annotation.NormalizedWidth,
                    annotation.NormalizedHeight,
                    annotation.MosaicBlockSize);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "微調馬賽克標註位置時重新產生影像失敗。");
                _viewModel.ShowError(_resourceService.Format("ErrorMosaicFailed", ex.Message));
            }
            finally
            {
                _isMosaicGenerating = false;
            }

            if (patch is not null && ReferenceEquals(_viewModel.ActiveDocument, doc))
            {
                _annotationImageCache.Remove(annotation.Id);
                if (doc.UpdateAnnotationOnPage(host.PageIndex, annotation.Id, a =>
                {
                    a.NormalizedX = nextX;
                    a.NormalizedY = nextY;
                    a.ImageBytes = patch;
                    a.ContentRotation = 0;
                }))
                {
                    await RenderAnnotationOverlayAsync(host);
                    UpdateUiState();
                }
            }

            return;
        }

        var updated = doc.UpdateAnnotationOnPage(host.PageIndex, annotation.Id, a =>
        {
            a.NormalizedX = nextX;
            a.NormalizedY = nextY;
        });

        if (updated)
        {
            await RenderAnnotationOverlayAsync(host);
            UpdateUiState();
        }
    }

    private async Task CopySelectedRegionTextAsync(PdfPageModel page, NormalizedRect visualRegion)
    {
        try
        {
            var text = await _pdfTextService.GetTextInRegionAsync(page, visualRegion);
            if (string.IsNullOrWhiteSpace(text))
            {
                _viewModel.ShowInfo(_resourceService.GetString("InfoNoSelectedText"));
                return;
            }

            var dataPackage = new DataPackage();
            dataPackage.SetText(text);
            Clipboard.SetContent(dataPackage);
            _viewModel.ShowInfo(_resourceService.GetString("StatusCopiedSelectedText"));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "複製選取區域文字失敗。");
            _viewModel.ShowError(_resourceService.GetString("ErrorCopyTextFailed"));
        }
    }

    private void DocumentTabView_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isUpdatingTabSelection)
        {
            return;
        }

        if (DocumentTabView.SelectedItem is TabViewItem { Tag: DocumentTabViewModel doc })
        {
            _viewModel.ActiveDocument = doc;
        }
    }

    private async void DocumentTabView_TabCloseRequested(TabView sender, TabViewTabCloseRequestedEventArgs args)
    {
        if (args.Tab.Tag is not DocumentTabViewModel doc)
        {
            return;
        }

        if (doc.IsDirty && !await ConfirmUnsavedChangesAsync(doc))
        {
            return;
        }

        _viewModel.CloseDocument(doc);
    }

    private async void CloseActiveTab_Click(object sender, RoutedEventArgs e)
    {
        var doc = _viewModel.ActiveDocument;
        if (doc is null)
        {
            return;
        }

        if (doc.IsDirty && !await ConfirmUnsavedChangesAsync(doc))
        {
            return;
        }

        _viewModel.CloseDocument(doc);
    }

    private async void SaveFile_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.ActiveDocument is null)
        {
            return;
        }

        if (await _viewModel.SaveDocumentAsync(_viewModel.ActiveDocument))
        {
            ClearAnnotationSelection(renderPrevious: false);
            _ = RebuildPageHostsAsync(scrollToSelectedPage: true, renderThumbnailsAfter: true);
        }
    }

    private async void SaveAsFile_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.ActiveDocument is null)
        {
            return;
        }

        var outputPath = await _dialogService.PickSavePdfFileAsync(_viewModel.ActiveDocument.FileName);
        if (!string.IsNullOrEmpty(outputPath) && await _viewModel.SaveDocumentAsync(_viewModel.ActiveDocument, outputPath))
        {
            ClearAnnotationSelection(renderPrevious: false);
            _ = RebuildPageHostsAsync(scrollToSelectedPage: true, renderThumbnailsAfter: true);
        }
    }

    private async void MergeFiles_Click(object sender, RoutedEventArgs e)
    {
        var files = await _dialogService.PickMultiplePdfFilesAsync();
        if (files.Count < 2)
        {
            return;
        }

        var outputPath = await _dialogService.PickSavePdfFileAsync("合併文件.pdf");
        if (string.IsNullOrEmpty(outputPath))
        {
            return;
        }

        await _viewModel.MergeDocumentsAsync(files, outputPath);
    }

    private async void ExportCurrentPage_Click(object sender, RoutedEventArgs e)
    {
        var doc = _viewModel.ActiveDocument;
        if (doc?.SelectedPage is null)
        {
            return;
        }

        await ExportPageAsPdfAsync(doc, doc.SelectedPageIndex);
    }

    private async Task ExportPageAsPdfAsync(DocumentTabViewModel doc, int pageIndex)
    {
        if (!ReferenceEquals(_viewModel.ActiveDocument, doc) || pageIndex < 0 || pageIndex >= doc.Pages.Count)
        {
            return;
        }

        var page = doc.Pages[pageIndex].Model;
        var defaultName = $"{System.IO.Path.GetFileNameWithoutExtension(doc.FileName)}_P{pageIndex + 1}.pdf";
        var outputPath = await _dialogService.PickSavePdfFileAsync(defaultName);
        if (!string.IsNullOrEmpty(outputPath))
        {
            await _viewModel.ExportPageAsync(page, outputPath);
        }
    }

    private async void ExportFlattenedPdf_Click(object sender, RoutedEventArgs e)
    {
        var doc = _viewModel.ActiveDocument;
        if (doc is null)
        {
            return;
        }

        var baseName = System.IO.Path.GetFileNameWithoutExtension(doc.FileName);
        var outputPath = await _dialogService.PickSavePdfFileAsync($"{baseName}_flattened.pdf");
        if (!string.IsNullOrEmpty(outputPath))
        {
            await _viewModel.ExportFlattenedPdfAsync(outputPath);
        }
    }

    private async void ExportRedactedPdf_Click(object sender, RoutedEventArgs e)
    {
        var doc = _viewModel.ActiveDocument;
        if (doc is null)
        {
            return;
        }

        var dialog = new ContentDialog
        {
            Title = _resourceService.GetString("DialogRedactedTitle"),
            Content = new TextBlock
            {
                Text = _resourceService.GetString("DialogRedactedMessage"),
                TextWrapping = TextWrapping.Wrap
            },
            PrimaryButtonText = _resourceService.GetString("DialogOk"),
            CloseButtonText = _resourceService.GetString("DialogCancel"),
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = RootGrid.XamlRoot
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        var baseName = System.IO.Path.GetFileNameWithoutExtension(doc.FileName);
        var outputPath = await _dialogService.PickSavePdfFileAsync($"{baseName}_redacted.pdf");
        if (!string.IsNullOrEmpty(outputPath))
        {
            await _viewModel.ExportRedactedPdfAsync(outputPath);
        }
    }

    private async void ExportCurrentPagePng_Click(object sender, RoutedEventArgs e) =>
        await ExportCurrentPageImageAsync(asJpeg: false);

    private async void ExportCurrentPageJpg_Click(object sender, RoutedEventArgs e) =>
        await ExportCurrentPageImageAsync(asJpeg: true);

    private async Task ExportCurrentPageImageAsync(bool asJpeg)
    {
        var doc = _viewModel.ActiveDocument;
        if (doc?.SelectedPage is null)
        {
            return;
        }

        await ExportPageImageAsync(doc, doc.SelectedPageIndex, asJpeg);
    }

    private async Task ExportPageImageAsync(DocumentTabViewModel doc, int pageIndex, bool asJpeg)
    {
        if (!ReferenceEquals(_viewModel.ActiveDocument, doc) || pageIndex < 0 || pageIndex >= doc.Pages.Count)
        {
            return;
        }

        var page = doc.Pages[pageIndex].Model;
        var baseName = System.IO.Path.GetFileNameWithoutExtension(doc.FileName);
        var outputPath = await _dialogService.PickSaveImageFileAsync($"{baseName}_P{pageIndex + 1}", asJpeg);
        if (!string.IsNullOrEmpty(outputPath)
            && ReferenceEquals(_viewModel.ActiveDocument, doc)
            && ReferenceEquals(doc.Pages.ElementAtOrDefault(pageIndex)?.Model, page))
        {
            await _viewModel.ExportPageImageAsync(page, outputPath, asJpeg);
        }
    }

    private async void PrintCurrentPage_Click(object sender, RoutedEventArgs e) =>
        await PrintDocumentNativeAsync(allPages: false);

    private async void PrintAllPages_Click(object sender, RoutedEventArgs e) =>
        await PrintDocumentNativeAsync(allPages: true);

    private async Task PrintDocumentNativeAsync(bool allPages)
    {
        var doc = _viewModel.ActiveDocument;
        if (doc is null)
        {
            return;
        }

        var pages = allPages
            ? doc.GetPageModels()
            : doc.SelectedPage is not null ? [doc.SelectedPage.Model] : [];
        await PrintPagesNativeAsync(doc, pages, allPages);
    }

    private async Task PrintPageNativeAsync(DocumentTabViewModel doc, int pageIndex)
    {
        if (!ReferenceEquals(_viewModel.ActiveDocument, doc) || pageIndex < 0 || pageIndex >= doc.Pages.Count)
        {
            return;
        }

        await PrintPagesNativeAsync(doc, [doc.Pages[pageIndex].Model], allPages: false);
    }

    private async Task PrintPagesNativeAsync(
        DocumentTabViewModel doc,
        IReadOnlyList<PdfPageModel> pages,
        bool allPages)
    {
        if (pages.Count == 0)
        {
            return;
        }

        var pageImages = await _viewModel.RenderPrintPagesAsync(pages);
        if (pageImages is null || pageImages.Count == 0)
        {
            return;
        }

        try
        {
            _printHelper ??= new WinUiPrintHelper(WindowNative.GetWindowHandle(this));
            await _printHelper.PrintImagesAsync(doc.FileName, pageImages);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "原生列印介面啟動失敗，改以系統預設列印處理。");
            await _viewModel.PrintAsync(pages, allPages);
        }
    }

    private void ExitApp_Click(object sender, RoutedEventArgs e) => Close();
}
