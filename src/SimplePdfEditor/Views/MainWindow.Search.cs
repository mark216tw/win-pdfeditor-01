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
    // ─── 最近開啟檔案 ──────────────────────────────────────────

    private void RefreshRecentFilesUi()
    {
        MenuRecentFiles.Items.Clear();
        RefreshEmptyStateRecentFiles();
        if (_viewModel.RecentFiles.Count == 0)
        {
            MenuRecentFiles.Items.Add(new MenuFlyoutItem
            {
                Text = _resourceService.GetString("MenuNoRecentFiles"),
                IsEnabled = false
            });
            return;
        }

        foreach (var item in _viewModel.RecentFiles)
        {
            var menuItem = new MenuFlyoutItem
            {
                Text = string.IsNullOrEmpty(item.DirectoryName)
                    ? item.FileName
                    : $"{item.FileName}  —  {item.DirectoryName}",
                Tag = item.FilePath
            };
            menuItem.Click += RecentFileMenuItem_Click;
            MenuRecentFiles.Items.Add(menuItem);
        }

        MenuRecentFiles.Items.Add(new MenuFlyoutSeparator());
        var clearItem = new MenuFlyoutItem
        {
            Text = _resourceService.GetString("MenuClearRecentFiles")
        };
        clearItem.Click += ClearRecentFiles_Click;
        MenuRecentFiles.Items.Add(clearItem);
    }

    private void RefreshEmptyStateRecentFiles()
    {
        const int maxItems = 5;
        EmptyRecentList.Children.Clear();
        foreach (var item in _viewModel.RecentFiles.Where(f => f.Exists).Take(maxItems))
        {
            var link = new HyperlinkButton
            {
                Content = new TextBlock { Text = item.FileName, TextTrimming = TextTrimming.CharacterEllipsis },
                HorizontalAlignment = HorizontalAlignment.Center,
                Tag = item.FilePath
            };
            AutomationProperties.SetName(link, item.FileName);
            ToolTipService.SetToolTip(link, item.FilePath);
            link.Click += async (_, _) => await OpenRecentFileAsync(item.FilePath);
            EmptyRecentList.Children.Add(link);
        }

        EmptyRecentPanel.Visibility = ToVisibility(EmptyRecentList.Children.Count > 0);
    }

    private async void RecentFileMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuFlyoutItem { Tag: string filePath })
        {
            await OpenRecentFileAsync(filePath);
        }
    }

    private void ClearRecentFiles_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.ClearRecentFiles();
    }

    private async Task OpenRecentFileAsync(string filePath)
    {
        if (!File.Exists(filePath))
        {
            _viewModel.RemoveRecentFile(filePath);
            _viewModel.ShowError(_resourceService.Format("ErrorFileNotFound", filePath));
            return;
        }

        await OpenDocumentWithPasswordPromptAsync(filePath);
    }

    // ─── 文字搜尋與複製 ────────────────────────────────────────

    private void Find_Click(object sender, RoutedEventArgs e) => OpenSearchPanel();

    private void OpenSearchPanel()
    {
        if (_viewModel.ActiveDocument is null)
        {
            return;
        }

        SearchPanel.Visibility = Visibility.Visible;
        SearchTextBox.Focus(FocusState.Programmatic);
        SearchTextBox.SelectAll();
    }

    private void CloseSearch_Click(object sender, RoutedEventArgs e) => CloseSearchPanel();

    private void CloseSearchPanel()
    {
        _searchCts?.Cancel();
        _searchCts?.Dispose();
        _searchCts = null;
        _isUpdatingSearchText = true;
        try
        {
            SearchTextBox.Text = string.Empty;
        }
        finally
        {
            _isUpdatingSearchText = false;
        }

        SearchPanel.Visibility = Visibility.Collapsed;
        _searchMatches = [];
        _activeSearchMatchIndex = -1;
        UpdateSearchUi();
        _ = RefreshSearchHighlightsAsync();
    }

    private void ResetSearchState()
    {
        _searchCts?.Cancel();
        _searchCts?.Dispose();
        _searchCts = null;
        _isUpdatingSearchText = true;
        try
        {
            SearchTextBox.Text = string.Empty;
        }
        finally
        {
            _isUpdatingSearchText = false;
        }

        SearchPanel.Visibility = Visibility.Collapsed;
        _searchMatches = [];
        _activeSearchMatchIndex = -1;
        _highlightedSearchPages.Clear();
        SearchResultText.Text = string.Empty;
        SearchPrevButton.IsEnabled = false;
        SearchNextButton.IsEnabled = false;
    }

    private void SearchTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isUpdatingSearchText)
        {
            return;
        }

        _ = RunSearchAsync(SearchTextBox.Text);
    }

    private void SearchTextBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Escape)
        {
            CloseSearchPanel();
            e.Handled = true;
            return;
        }

        if (e.Key == VirtualKey.Enter && _searchMatches.Count > 0)
        {
            var shiftState = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift);
            var backwards = shiftState.HasFlag(CoreVirtualKeyStates.Down);
            NavigateToSearchMatch(_activeSearchMatchIndex + (backwards ? -1 : 1));
            e.Handled = true;
        }
    }

    private void SearchPrev_Click(object sender, RoutedEventArgs e)
    {
        if (_searchMatches.Count > 0)
        {
            NavigateToSearchMatch(_activeSearchMatchIndex - 1);
        }
    }

    private void SearchNext_Click(object sender, RoutedEventArgs e)
    {
        if (_searchMatches.Count > 0)
        {
            NavigateToSearchMatch(_activeSearchMatchIndex + 1);
        }
    }

    private async Task RunSearchAsync(string query)
    {
        _searchCts?.Cancel();
        _searchCts?.Dispose();
        _searchCts = new CancellationTokenSource();
        var token = _searchCts.Token;
        var doc = _viewModel.ActiveDocument;
        var trimmed = query?.Trim() ?? string.Empty;

        if (doc is null || trimmed.Length == 0)
        {
            _searchMatches = [];
            _activeSearchMatchIndex = -1;
            UpdateSearchUi();
            await RefreshSearchHighlightsAsync();
            return;
        }

        SearchResultText.Text = _resourceService.GetString("SearchSearching");
        try
        {
            var matches = await _pdfTextService.SearchAsync(doc.GetPageModels(), trimmed, token);
            if (token.IsCancellationRequested || !ReferenceEquals(_viewModel.ActiveDocument, doc))
            {
                return;
            }

            _searchMatches = matches.ToList();
            _activeSearchMatchIndex = _searchMatches.Count > 0 ? 0 : -1;
            UpdateSearchUi();
            if (_activeSearchMatchIndex >= 0)
            {
                NavigateToSearchMatch(0);
            }
            else
            {
                await RefreshSearchHighlightsAsync();
            }
        }
        catch (OperationCanceledException)
        {
            // 新的搜尋要求已取代舊搜尋
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "搜尋文字失敗。");
            _searchMatches = [];
            _activeSearchMatchIndex = -1;
            UpdateSearchUi();
            SearchResultText.Text = _resourceService.GetString("SearchFailed");
            await RefreshSearchHighlightsAsync();
        }
    }

    private void UpdateSearchUi()
    {
        if (_searchMatches.Count == 0)
        {
            SearchResultText.Text = string.IsNullOrWhiteSpace(SearchTextBox.Text)
                ? string.Empty
                : _resourceService.GetString("SearchNoResults");
            SearchPrevButton.IsEnabled = false;
            SearchNextButton.IsEnabled = false;
            return;
        }

        SearchResultText.Text = _resourceService.Format(
            "SearchResultFormat",
            _activeSearchMatchIndex + 1,
            _searchMatches.Count);
        SearchPrevButton.IsEnabled = true;
        SearchNextButton.IsEnabled = true;
    }

    private void NavigateToSearchMatch(int matchIndex)
    {
        if (_searchMatches.Count == 0)
        {
            return;
        }

        var normalizedIndex = ((matchIndex % _searchMatches.Count) + _searchMatches.Count) % _searchMatches.Count;
        _activeSearchMatchIndex = normalizedIndex;
        var match = _searchMatches[normalizedIndex];
        UpdateSearchUi();
        ScrollToSearchMatch(match);
        _ = RefreshSearchHighlightsAsync();
    }

    private void ScrollToSearchMatch(PdfSearchMatch match)
    {
        var doc = _viewModel.ActiveDocument;
        if (doc is null || match.PageIndex < 0 || match.PageIndex >= _pageHosts.Count)
        {
            return;
        }

        _isUpdatingSelectionFromScroll = true;
        try
        {
            doc.SelectedPageIndex = match.PageIndex;
        }
        finally
        {
            _isUpdatingSelectionFromScroll = false;
        }

        double pageTop = 0;
        for (var i = 0; i < match.PageIndex; i++)
        {
            pageTop += _pageHosts[i].DisplayHeight + PageSpacing;
        }

        var host = _pageHosts[match.PageIndex];
        var focusRect = match.Rects.Count > 0 ? match.Rects[0] : default;
        var viewportHeight = PageScrollViewer.ViewportHeight > 0 ? PageScrollViewer.ViewportHeight : 800.0;
        var targetY = pageTop + (focusRect.Y * host.DisplayHeight) - (viewportHeight * 0.3);
        targetY = Math.Clamp(targetY, 0.0, Math.Max(0.0, PageScrollViewer.ScrollableHeight));
        PageScrollViewer.ChangeView(null, targetY, null, disableAnimation: false);
    }

    private async Task RefreshSearchHighlightsAsync()
    {
        var doc = _viewModel.ActiveDocument;
        if (doc is null || _pageHosts.Count != doc.Pages.Count)
        {
            _highlightedSearchPages.Clear();
            return;
        }

        var newPages = _searchMatches.Select(m => m.PageIndex).Where(i => i >= 0 && i < _pageHosts.Count).ToHashSet();
        var affectedPages = new HashSet<int>(_highlightedSearchPages);
        affectedPages.UnionWith(newPages);
        _highlightedSearchPages = newPages;

        foreach (var pageIndex in affectedPages)
        {
            if (pageIndex >= 0 && pageIndex < _pageHosts.Count && IsHostMaterialized(_pageHosts[pageIndex]))
            {
                await RenderAnnotationOverlayAsync(_pageHosts[pageIndex]);
            }
        }
    }

    private void DrawSearchHighlights(Canvas canvas, int pageIndex, double canvasWidth, double canvasHeight)
    {
        if (_searchMatches.Count == 0)
        {
            return;
        }

        var inactiveBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(92, 255, 214, 64));
        var activeBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(140, 255, 145, 0));
        for (var matchIndex = 0; matchIndex < _searchMatches.Count; matchIndex++)
        {
            var match = _searchMatches[matchIndex];
            if (match.PageIndex != pageIndex)
            {
                continue;
            }

            var brush = matchIndex == _activeSearchMatchIndex ? activeBrush : inactiveBrush;
            foreach (var rect in match.Rects)
            {
                var highlight = new Rectangle
                {
                    Width = Math.Max(2.0, rect.Width * canvasWidth),
                    Height = Math.Max(2.0, rect.Height * canvasHeight),
                    Fill = brush,
                    RadiusX = 2,
                    RadiusY = 2,
                    IsHitTestVisible = false
                };
                Canvas.SetLeft(highlight, rect.X * canvasWidth);
                Canvas.SetTop(highlight, rect.Y * canvasHeight);
                canvas.Children.Add(highlight);
            }
        }
    }

    private async void CopyCurrentPageText_Click(object sender, RoutedEventArgs e)
    {
        var page = _viewModel.ActiveDocument?.SelectedPage?.Model;
        if (page is null)
        {
            return;
        }

        await CopyPageTextAsync(page);
    }

    private async Task CopyPageTextAsync(PdfPageModel page)
    {
        try
        {
            var text = await _pdfTextService.GetPageTextAsync(page);
            if (string.IsNullOrWhiteSpace(text))
            {
                _viewModel.ShowInfo(_resourceService.GetString("InfoNoPageText"));
                return;
            }

            var dataPackage = new DataPackage();
            dataPackage.SetText(text);
            Clipboard.SetContent(dataPackage);
            _viewModel.ShowInfo(_resourceService.GetString("StatusCopiedPageText"));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "複製頁面文字失敗。");
            _viewModel.ShowError(_resourceService.GetString("ErrorCopyTextFailed"));
        }
    }

    // ─── 事件處理：拖放、鍵盤與屬性列 ──────────────────────────

    private void RootGrid_DragOver(object sender, DragEventArgs e)
    {
        if (e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            e.AcceptedOperation = DataPackageOperation.Copy;
        }
    }

    private async void RootGrid_Drop(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            return;
        }

        var items = await e.DataView.GetStorageItemsAsync();
        foreach (var item in items.OfType<StorageFile>())
        {
            if (string.Equals(item.FileType, ".pdf", StringComparison.OrdinalIgnoreCase))
            {
                await OpenDocumentWithPasswordPromptAsync(item.Path);
            }
        }
    }

    private async void RootGrid_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (_viewModel.IsBusy)
        {
            return;
        }

        var ctrlDown = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control)
            .HasFlag(CoreVirtualKeyStates.Down);
        var altDown = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Menu)
            .HasFlag(CoreVirtualKeyStates.Down);

        var focused = FocusManager.GetFocusedElement(RootGrid.XamlRoot);
        var isTextInputFocused = focused is TextBox or PasswordBox or RichEditBox or AutoSuggestBox or ComboBox;

        if (ctrlDown && !altDown && e.Key == VirtualKey.F)
        {
            OpenSearchPanel();
            e.Handled = true;
            return;
        }

        if (ctrlDown && !altDown && !isTextInputFocused)
        {
            if (e.Key == VirtualKey.C && HasDirectTextSelection)
            {
                CopyDirectSelectedText();
                e.Handled = true;
                return;
            }

            if (e.Key == VirtualKey.A && _viewModel.IsSelectTextMode)
            {
                await SelectAllTextOnCurrentPageAsync();
                e.Handled = true;
                return;
            }

            if (e.Key == VirtualKey.C && _selectedAnnotationId.HasValue)
            {
                CopySelectedAnnotationInternal();
                e.Handled = true;
                return;
            }

            if (e.Key == VirtualKey.V && _copiedAnnotation is not null)
            {
                await PasteAnnotationInternalAsync();
                e.Handled = true;
                return;
            }
        }

        if (ctrlDown || altDown)
        {
            return;
        }

        if (e.Key == VirtualKey.Escape)
        {
            if (SearchPanel.Visibility == Visibility.Visible)
            {
                CloseSearchPanel();
                e.Handled = true;
                return;
            }

            if (HasDirectTextSelection)
            {
                ClearDirectTextSelection();
                e.Handled = true;
                return;
            }

            if (_selectedAnnotationId.HasValue)
            {
                ClearAnnotationSelection();
                e.Handled = true;
            }

            return;
        }

        if (isTextInputFocused)
        {
            return;
        }

        if (e.Key == VirtualKey.Delete && _selectedAnnotationId.HasValue)
        {
            await DeleteSelectedAnnotationInternalAsync();
            e.Handled = true;
            return;
        }

        if (_selectedAnnotationId.HasValue
            && e.Key is VirtualKey.Left or VirtualKey.Right or VirtualKey.Up or VirtualKey.Down)
        {
            var shiftDown = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift)
                .HasFlag(CoreVirtualKeyStates.Down);
            var step = shiftDown ? 0.02 : 0.005;
            var dx = e.Key == VirtualKey.Left ? -step : e.Key == VirtualKey.Right ? step : 0.0;
            var dy = e.Key == VirtualKey.Up ? -step : e.Key == VirtualKey.Down ? step : 0.0;
            await NudgeSelectedAnnotationAsync(dx, dy);
            e.Handled = true;
            return;
        }

        switch (e.Key)
        {
            case VirtualKey.V:
                _viewModel.SelectTool(EditorToolMode.Browse);
                e.Handled = true;
                break;
            case VirtualKey.S:
                _viewModel.SelectTool(EditorToolMode.SelectText);
                e.Handled = true;
                break;
            case VirtualKey.T:
                _viewModel.SelectTool(EditorToolMode.Text);
                e.Handled = true;
                break;
            case VirtualKey.H:
                _viewModel.SelectTool(EditorToolMode.Highlight);
                e.Handled = true;
                break;
            case VirtualKey.N:
                _viewModel.SelectTool(EditorToolMode.Ink);
                e.Handled = true;
                break;
            case VirtualKey.I:
                e.Handled = true;
                await InsertImageFromPickerAsync();
                break;
            case VirtualKey.W:
                _viewModel.SelectTool(EditorToolMode.Whiteout);
                e.Handled = true;
                break;
            case VirtualKey.R:
                _viewModel.SelectTool(EditorToolMode.Rectangle);
                e.Handled = true;
                break;
            case VirtualKey.O:
                _viewModel.SelectTool(EditorToolMode.Ellipse);
                e.Handled = true;
                break;
            case VirtualKey.M:
                _viewModel.SelectTool(EditorToolMode.Mosaic);
                e.Handled = true;
                break;
            case VirtualKey.X:
                _viewModel.SelectTool(EditorToolMode.Ocr);
                e.Handled = true;
                break;
        }
    }

    private async void FontSizeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializingStyleBar)
        {
            return;
        }

        if (FontSizeComboBox.SelectedItem is double fontSize)
        {
            _viewModel.SelectedFontSize = fontSize;
            var selected = GetSelectedAnnotation();
            var doc = _viewModel.ActiveDocument;
            if (selected is { Annotation.Kind: AnnotationKind.Text } && doc is not null)
            {
                var (host, annotation) = selected.Value;
                var scale = doc.ZoomFactor * PageDisplayScale;
                var boxWidth = Math.Max(MinEditableWidth, annotation.NormalizedWidth * host.DisplayWidth);
                var requiredHeight = AnnotationLayoutHelper.CalculateRequiredHeight(
                    annotation.Text,
                    boxWidth,
                    fontSize * scale,
                    annotation.IsBold);
                var maxHeight = Math.Max(0.015, 1.0 - annotation.NormalizedY);
                var normalizedHeight = Math.Clamp(
                    requiredHeight / Math.Max(1.0, host.DisplayHeight),
                    0.015,
                    maxHeight);
                await ApplyStyleChangeToSelectedAnnotationAsync(a =>
                {
                    a.FontSize = fontSize;
                    a.NormalizedHeight = normalizedHeight;
                });
            }
            else
            {
                await ApplyStyleChangeToSelectedAnnotationAsync(a => a.FontSize = fontSize);
            }
        }
    }

    private async void BoldToggleButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isInitializingStyleBar)
        {
            return;
        }

        var isBold = BoldToggleButton.IsChecked == true;
        _viewModel.SelectedIsBold = isBold;

        var selected = GetSelectedAnnotation();
        var doc = _viewModel.ActiveDocument;
        if (selected is { Annotation.Kind: AnnotationKind.Text } && doc is not null)
        {
            var (host, annotation) = selected.Value;
            var scale = doc.ZoomFactor * PageDisplayScale;
            var boxWidth = Math.Max(MinEditableWidth, annotation.NormalizedWidth * host.DisplayWidth);
            var requiredHeight = AnnotationLayoutHelper.CalculateRequiredHeight(
                annotation.Text,
                boxWidth,
                annotation.FontSize * scale,
                isBold);
            var maxHeight = Math.Max(0.015, 1.0 - annotation.NormalizedY);
            var normalizedHeight = Math.Clamp(
                requiredHeight / Math.Max(1.0, host.DisplayHeight),
                0.015,
                maxHeight);
            await ApplyStyleChangeToSelectedAnnotationAsync(a =>
            {
                a.IsBold = isBold;
                a.NormalizedHeight = normalizedHeight;
            });
        }
        else
        {
            await ApplyStyleChangeToSelectedAnnotationAsync(a => a.IsBold = isBold);
        }
    }

    private async void StrokeThicknessComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializingStyleBar)
        {
            return;
        }

        if (StrokeThicknessComboBox.SelectedItem is double thickness)
        {
            _viewModel.SelectedStrokeThickness = thickness;
            await ApplyStyleChangeToSelectedAnnotationAsync(a => a.StrokeThickness = thickness);
        }
    }

    private async void MosaicBlockSizeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializingStyleBar)
        {
            return;
        }

        if (MosaicBlockSizeComboBox.SelectedItem is not MosaicIntensityOption option)
        {
            return;
        }

        var blockSize = MosaicHelper.ClampBlockSizePoints(option.BlockSizePoints);
        _viewModel.SelectedMosaicBlockSize = blockSize;

        var selected = GetSelectedAnnotation();
        var doc = _viewModel.ActiveDocument;
        if (selected is not { Annotation.Kind: AnnotationKind.Mosaic } || doc is null || _isMosaicGenerating)
        {
            return;
        }

        var (host, annotation) = selected.Value;
        if (Math.Abs(annotation.MosaicBlockSize - blockSize) < 0.05)
        {
            return;
        }

        _isMosaicGenerating = true;
        byte[]? patch = null;
        try
        {
            patch = await _pageMosaicService.CreateMosaicPatchAsync(
                host.Model,
                annotation.NormalizedX,
                annotation.NormalizedY,
                annotation.NormalizedWidth,
                annotation.NormalizedHeight,
                blockSize);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "調整馬賽克強度失敗。");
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
                a.MosaicBlockSize = blockSize;
                a.ImageBytes = patch;
                a.ContentRotation = 0;
            }))
            {
                await RenderAnnotationOverlayAsync(host);
            }
        }
    }

    private async void EditSelectedText_Click(object sender, RoutedEventArgs e)
    {
        var selected = GetSelectedAnnotation();
        if (selected is { Annotation.Kind: AnnotationKind.Text })
        {
            await EditTextAnnotationAsync(selected.Value.Host, selected.Value.Annotation);
        }
    }

    private async void EditSelectedWatermark_Click(object sender, RoutedEventArgs e)
    {
        var selected = GetSelectedAnnotation();
        if (selected is { Annotation.Kind: AnnotationKind.Watermark })
        {
            await EditWatermarkAnnotationAsync(selected.Value.Host, selected.Value.Annotation);
        }
    }

    private async void ReplaceSelectedImage_Click(object sender, RoutedEventArgs e)
    {
        var selected = GetSelectedAnnotation();
        if (selected is { Annotation.Kind: AnnotationKind.Image })
        {
            await ReplaceImageAnnotationAsync(selected.Value.Host, selected.Value.Annotation);
        }
    }

    private async void DeleteSelectedAnnotation_Click(object sender, RoutedEventArgs e)
    {
        await DeleteSelectedAnnotationInternalAsync();
    }

    private async Task DeleteSelectedAnnotationInternalAsync()
    {
        var selected = GetSelectedAnnotation();
        if (selected is null || _viewModel.ActiveDocument is null)
        {
            return;
        }

        var (host, annotation) = selected.Value;
        _annotationImageCache.Remove(annotation.Id);
        if (_viewModel.ActiveDocument.RemoveAnnotationFromPage(host.PageIndex, annotation.Id))
        {
            ClearAnnotationSelection(renderPrevious: false);
            await RenderAnnotationOverlayAsync(host);
        }
    }
}
