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
    // ─── 事件處理：編輯、頁面、浮水印與頁碼 ──────────────────

    private async void Undo_Click(object sender, RoutedEventArgs e)
    {
        var doc = _viewModel.ActiveDocument;
        var change = doc?.UndoWithChange();
        if (doc is not null && change is not null)
        {
            await ApplyDocumentHistoryChangeAsync(doc, change);
        }
    }

    private async void Redo_Click(object sender, RoutedEventArgs e)
    {
        var doc = _viewModel.ActiveDocument;
        var change = doc?.RedoWithChange();
        if (doc is not null && change is not null)
        {
            await ApplyDocumentHistoryChangeAsync(doc, change);
        }
    }

    private async Task ApplyDocumentHistoryChangeAsync(
        DocumentTabViewModel doc,
        DocumentHistoryChange change)
    {
        ClearAnnotationSelection(renderPrevious: false);
        if (change.StructureChanged || _pageHosts.Count != doc.Pages.Count)
        {
            await RebuildPageHostsAsync(scrollToSelectedPage: true, renderThumbnailsAfter: true);
            return;
        }

        var rasterChangedPages = change.RasterChangedPages.ToHashSet();
        var overlayChangedPages = change.OverlayChangedPages;
        var affectedAnnotationIds = overlayChangedPages
            .Where(index => index >= 0 && index < doc.Pages.Count)
            .SelectMany(index => doc.Pages[index].Model.Annotations.Select(annotation => annotation.Id))
            .ToHashSet();
        foreach (var cachedId in _annotationImageCache.Keys.ToList())
        {
            if (affectedAnnotationIds.Contains(cachedId))
            {
                _annotationImageCache.Remove(cachedId);
            }
        }

        if (rasterChangedPages.Count > 0)
        {
            CancelPageRender();
            _pageRenderCts = new CancellationTokenSource();
            foreach (var pageIndex in rasterChangedPages)
            {
                if (pageIndex < 0 || pageIndex >= _pageHosts.Count)
                {
                    continue;
                }

                var host = _pageHosts[pageIndex];
                host.Model = doc.Pages[pageIndex].Model;
                var displayWidth = Math.Max(
                    120.0,
                    host.Model.EffectiveWidthPoints * PageDisplayScale * doc.ZoomFactor);
                var displayHeight = Math.Max(
                    120.0,
                    host.Model.EffectiveHeightPoints * PageDisplayScale * doc.ZoomFactor);

                host.DisplayWidth = displayWidth;
                host.DisplayHeight = displayHeight;
                host.Container.Width = displayWidth;
                host.Container.Height = displayHeight;
                if (IsHostMaterialized(host))
                {
                    host.SurfaceGrid.Width = displayWidth;
                    host.SurfaceGrid.Height = displayHeight;
                    host.OverlayCanvas.Width = displayWidth;
                    host.OverlayCanvas.Height = displayHeight;
                }

                host.RenderedRasterWidth = 0;
                host.RenderingRasterWidth = 0;
                host.IsOverlayRendered = false;
            }
        }

        foreach (var pageIndex in overlayChangedPages)
        {
            if (pageIndex < 0 || pageIndex >= _pageHosts.Count)
            {
                continue;
            }

            var host = _pageHosts[pageIndex];
            host.Model = doc.Pages[pageIndex].Model;
            host.IsOverlayRendered = false;
            if (!rasterChangedPages.Contains(pageIndex) && IsHostMaterialized(host))
            {
                await RenderAnnotationOverlayAsync(host);
            }
        }

        if (rasterChangedPages.Count > 0 && _viewModel.ActiveDocument == doc)
        {
            await RenderVisiblePagesAsync();
            if (_viewModel.ActiveDocument == doc)
            {
                _ = RenderAllThumbnailsAsync();
            }
        }
    }

    private async void ClearAnnotations_Click(object sender, RoutedEventArgs e)
    {
        var doc = _viewModel.ActiveDocument;
        if (doc is not null)
        {
            await ClearPageAnnotationsAsync(doc, doc.SelectedPageIndex);
        }
    }

    private async Task ClearPageAnnotationsAsync(DocumentTabViewModel doc, int pageIndex)
    {
        if (!TryActivateContextPage(doc, pageIndex) || !doc.ClearCurrentPageAnnotations())
        {
            return;
        }

        ClearAnnotationSelection(renderPrevious: false);
        if (doc.SelectedPageIndex >= 0 && doc.SelectedPageIndex < _pageHosts.Count)
        {
            await RenderAnnotationOverlayAsync(_pageHosts[doc.SelectedPageIndex]);
        }
    }

    private void RotateLeft_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.ActiveDocument?.RotateCurrentPage(-90);
        _ = RebuildPageHostsAsync(scrollToSelectedPage: true, renderThumbnailsAfter: true);
    }

    private void RotateRight_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.ActiveDocument?.RotateCurrentPage(90);
        _ = RebuildPageHostsAsync(scrollToSelectedPage: true, renderThumbnailsAfter: true);
    }

    private void MovePageUp_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.ActiveDocument?.MoveCurrentPage(-1) == true)
        {
            _ = RebuildPageHostsAsync(scrollToSelectedPage: true);
        }
    }

    private void MovePageDown_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.ActiveDocument?.MoveCurrentPage(1) == true)
        {
            _ = RebuildPageHostsAsync(scrollToSelectedPage: true);
        }
    }

    private void InsertBlankPage_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.ActiveDocument?.InsertBlankPageAfterCurrent();
        _ = RebuildPageHostsAsync(scrollToSelectedPage: true);
    }

    private async void DeletePage_Click(object sender, RoutedEventArgs e)
    {
        var doc = _viewModel.ActiveDocument;
        if (doc is null)
        {
            return;
        }

        if (!doc.CanDeletePage)
        {
            _viewModel.ShowError(_resourceService.GetString("ErrorCannotDeleteLastPage"));
            return;
        }

        var dialog = new ContentDialog
        {
            Title = _resourceService.GetString("DialogConfirmTitle"),
            Content = _resourceService.Format("DialogDeletePageMessage", doc.CurrentPageNumber),
            PrimaryButtonText = _resourceService.GetString("DialogDelete"),
            CloseButtonText = _resourceService.GetString("DialogCancel"),
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = RootGrid.XamlRoot
        };

        if (await dialog.ShowAsync() == ContentDialogResult.Primary && doc.DeleteCurrentPage())
        {
            ClearAnnotationSelection(renderPrevious: false);
            _ = RebuildPageHostsAsync(scrollToSelectedPage: true);
        }
    }

    private async void AddWatermark_Click(object sender, RoutedEventArgs e)
    {
        var doc = _viewModel.ActiveDocument;
        if (doc is null)
        {
            return;
        }

        var initial = new WatermarkOptions
        {
            Text = string.Empty,
            ColorHex = _viewModel.SelectedColorHex,
            FontSize = WatermarkLayoutHelper.DefaultFontSize,
            IsBold = false,
            Opacity = WatermarkLayoutHelper.DefaultOpacity,
            RotationDegrees = WatermarkLayoutHelper.DefaultRotationDegrees,
            IsTiled = false,
            Position = WatermarkPosition.Center,
            ApplyToAllPages = true
        };

        var result = await PromptWatermarkOptionsAsync(initial, isEdit: false, groupCount: 0);
        if (result is null)
        {
            return;
        }

        doc.AddWatermark(result);
        _viewModel.ShowInfo(_resourceService.GetString("StatusWatermarkAdded"));
        await RenderVisiblePagesAsync(forceRefreshOverlays: true);
    }

    private async Task EditWatermarkAnnotationAsync(PageViewHost host, PageAnnotation annotation)
    {
        var doc = _viewModel.ActiveDocument;
        if (doc is null || annotation.Kind != AnnotationKind.Watermark)
        {
            return;
        }

        var groupCount = doc.CountWatermarksInGroup(annotation.GroupId);
        var initial = new WatermarkOptions
        {
            Text = annotation.Text,
            ColorHex = annotation.ColorHex,
            FontSize = WatermarkLayoutHelper.ClampFontSize(annotation.FontSize),
            IsBold = annotation.IsBold,
            Opacity = WatermarkLayoutHelper.ClampOpacity(annotation.Opacity),
            RotationDegrees = WatermarkLayoutHelper.ClampRotation(annotation.RotationDegrees),
            IsTiled = annotation.IsTiled,
            Position = annotation.IsTiled ? WatermarkPosition.Center : WatermarkPosition.KeepCurrent,
            ApplyToAllPages = groupCount > 1
        };

        var result = await PromptWatermarkOptionsAsync(initial, isEdit: true, groupCount: groupCount);
        if (result is null || !ReferenceEquals(_viewModel.ActiveDocument, doc))
        {
            return;
        }

        if (doc.UpdateWatermark(host.PageIndex, annotation.Id, result, applyToGroup: result.ApplyToAllPages && groupCount > 1))
        {
            SyncStyleBarFromSelectedAnnotation();
            _viewModel.ShowInfo(_resourceService.GetString("StatusWatermarkUpdated"));
            await RenderVisiblePagesAsync(forceRefreshOverlays: true);
        }
    }

    private sealed record WatermarkPositionOption(WatermarkPosition Position, string Label)
    {
        public override string ToString() => Label;
    }

    private async Task<WatermarkOptions?> PromptWatermarkOptionsAsync(
        WatermarkOptions initial,
        bool isEdit,
        int groupCount)
    {
        var selectedColorHex = initial.ColorHex;

        var inputBox = new TextBox
        {
            Header = _resourceService.GetString("DialogWatermarkTextLabel"),
            PlaceholderText = _resourceService.GetString("DialogWatermarkPlaceholder"),
            Text = initial.Text,
            MinWidth = 380
        };

        // 字體大小與粗體
        var fontSizeLabel = new TextBlock
        {
            Text = $"{_resourceService.GetString("DialogWatermarkFontSizeLabel")}：{Math.Round(initial.FontSize)} pt",
            Style = (Style)Application.Current.Resources["AppCaptionTextStyle"]
        };
        var fontSizeSlider = new Slider
        {
            Minimum = WatermarkLayoutHelper.MinFontSize,
            Maximum = WatermarkLayoutHelper.MaxFontSize,
            StepFrequency = 2,
            Value = WatermarkLayoutHelper.ClampFontSize(initial.FontSize),
            IsThumbToolTipEnabled = false
        };
        fontSizeSlider.ValueChanged += (_, args) =>
            fontSizeLabel.Text = $"{_resourceService.GetString("DialogWatermarkFontSizeLabel")}：{Math.Round(args.NewValue)} pt";

        var boldCheckBox = new CheckBox
        {
            Content = _resourceService.GetString("DialogWatermarkBoldLabel"),
            IsChecked = initial.IsBold
        };

        // 不透明度
        var initialOpacityPercent = Math.Round(WatermarkLayoutHelper.ClampOpacity(initial.Opacity) * 100.0);
        var opacityLabel = new TextBlock
        {
            Text = $"{_resourceService.GetString("DialogWatermarkOpacityLabel")}：{initialOpacityPercent:0}%",
            Style = (Style)Application.Current.Resources["AppCaptionTextStyle"]
        };
        var opacitySlider = new Slider
        {
            Minimum = 10,
            Maximum = 100,
            StepFrequency = 5,
            Value = Math.Clamp(initialOpacityPercent, 10, 100),
            IsThumbToolTipEnabled = false
        };
        opacitySlider.ValueChanged += (_, args) =>
            opacityLabel.Text = $"{_resourceService.GetString("DialogWatermarkOpacityLabel")}：{Math.Round(args.NewValue):0}%";

        // 旋轉角度
        var initialAngle = Math.Round(WatermarkLayoutHelper.ClampRotation(initial.RotationDegrees));
        var rotationLabel = new TextBlock
        {
            Text = $"{_resourceService.GetString("DialogWatermarkRotationLabel")}：{initialAngle:0}°",
            Style = (Style)Application.Current.Resources["AppCaptionTextStyle"]
        };
        var rotationSlider = new Slider
        {
            Minimum = -90,
            Maximum = 90,
            StepFrequency = 5,
            Value = Math.Clamp(initialAngle, -90, 90),
            IsThumbToolTipEnabled = false
        };
        rotationSlider.ValueChanged += (_, args) =>
            rotationLabel.Text = $"{_resourceService.GetString("DialogWatermarkRotationLabel")}：{Math.Round(args.NewValue):0}°";

        // 顏色選擇列
        var colorLabel = new TextBlock
        {
            Text = _resourceService.GetString("DialogWatermarkColorLabel"),
            Style = (Style)Application.Current.Resources["AppCaptionTextStyle"]
        };
        var colorGrid = new Grid
        {
            ColumnSpacing = 6,
            RowSpacing = 6
        };
        const int swatchColumns = 10;
        var swatchRows = (ColorPalette.All.Count + swatchColumns - 1) / swatchColumns;
        for (var c = 0; c < swatchColumns; c++)
        {
            colorGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        }

        for (var r = 0; r < swatchRows; r++)
        {
            colorGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }

        var swatchButtons = new List<Button>(ColorPalette.All.Count);
        void RefreshSwatchSelection()
        {
            var selectedBorder = (Brush)Application.Current.Resources["AppTextPrimaryBrush"];
            var normalBorder = (Brush)Application.Current.Resources["AppBorderBrush"];
            foreach (var btn in swatchButtons)
            {
                var isSelected = string.Equals(btn.Tag as string, selectedColorHex, StringComparison.OrdinalIgnoreCase);
                btn.BorderBrush = isSelected ? selectedBorder : normalBorder;
                btn.BorderThickness = isSelected ? new Thickness(3) : new Thickness(1);
            }
        }

        for (var i = 0; i < ColorPalette.All.Count; i++)
        {
            var paletteColor = ColorPalette.All[i];
            var capturedHex = paletteColor.Hex;
            var colorName = _resourceService.GetString(paletteColor.NameResourceKey);
            var swatch = new Button
            {
                Style = (Style)Application.Current.Resources["ColorSwatchButtonStyle"],
                Width = 28,
                Height = 28,
                Background = new SolidColorBrush(ColorHexHelper.ToUiColor(capturedHex)),
                Tag = capturedHex
            };
            AutomationProperties.SetName(swatch, _resourceService.Format("ColorSwatchAutomationFormat", colorName));
            ToolTipService.SetToolTip(swatch, colorName);
            Grid.SetColumn(swatch, i % swatchColumns);
            Grid.SetRow(swatch, i / swatchColumns);
            swatch.Click += (_, _) =>
            {
                selectedColorHex = capturedHex;
                RefreshSwatchSelection();
            };
            swatchButtons.Add(swatch);
            colorGrid.Children.Add(swatch);
        }

        RefreshSwatchSelection();

        // 排列方式（平鋪 vs 單一位置）
        var tiledCheckBox = new CheckBox
        {
            Content = _resourceService.GetString("DialogWatermarkTiledLabel"),
            IsChecked = initial.IsTiled
        };

        var positionOptions = new List<WatermarkPositionOption>();
        if (isEdit && !initial.IsTiled)
        {
            positionOptions.Add(new WatermarkPositionOption(
                WatermarkPosition.KeepCurrent,
                _resourceService.GetString("WatermarkPositionKeepCurrent")));
        }

        positionOptions.Add(new WatermarkPositionOption(WatermarkPosition.Center, _resourceService.GetString("WatermarkPositionCenter")));
        positionOptions.Add(new WatermarkPositionOption(WatermarkPosition.TopCenter, _resourceService.GetString("WatermarkPositionTopCenter")));
        positionOptions.Add(new WatermarkPositionOption(WatermarkPosition.BottomCenter, _resourceService.GetString("WatermarkPositionBottomCenter")));
        positionOptions.Add(new WatermarkPositionOption(WatermarkPosition.TopLeft, _resourceService.GetString("WatermarkPositionTopLeft")));
        positionOptions.Add(new WatermarkPositionOption(WatermarkPosition.TopRight, _resourceService.GetString("WatermarkPositionTopRight")));
        positionOptions.Add(new WatermarkPositionOption(WatermarkPosition.BottomLeft, _resourceService.GetString("WatermarkPositionBottomLeft")));
        positionOptions.Add(new WatermarkPositionOption(WatermarkPosition.BottomRight, _resourceService.GetString("WatermarkPositionBottomRight")));

        var positionComboBox = new ComboBox
        {
            Header = _resourceService.GetString("DialogWatermarkPositionLabel"),
            ItemsSource = positionOptions,
            SelectedItem = positionOptions.FirstOrDefault(p => p.Position == initial.Position) ?? positionOptions[0],
            HorizontalAlignment = HorizontalAlignment.Stretch,
            IsEnabled = !initial.IsTiled
        };

        tiledCheckBox.Checked += (_, _) => positionComboBox.IsEnabled = false;
        tiledCheckBox.Unchecked += (_, _) => positionComboBox.IsEnabled = true;

        var panel = new StackPanel { Spacing = 10, MinWidth = 380 };
        panel.Children.Add(inputBox);
        panel.Children.Add(colorLabel);
        panel.Children.Add(colorGrid);
        panel.Children.Add(fontSizeLabel);
        panel.Children.Add(fontSizeSlider);
        panel.Children.Add(boldCheckBox);
        panel.Children.Add(opacityLabel);
        panel.Children.Add(opacitySlider);
        panel.Children.Add(rotationLabel);
        panel.Children.Add(rotationSlider);
        panel.Children.Add(tiledCheckBox);
        panel.Children.Add(positionComboBox);

        CheckBox? applyScopeCheckBox = null;
        if (!isEdit)
        {
            applyScopeCheckBox = new CheckBox
            {
                Content = _resourceService.GetString("DialogWatermarkApplyAll"),
                IsChecked = initial.ApplyToAllPages
            };
            panel.Children.Add(applyScopeCheckBox);
        }
        else if (groupCount > 1)
        {
            applyScopeCheckBox = new CheckBox
            {
                Content = _resourceService.Format("DialogWatermarkApplyGroupFormat", groupCount),
                IsChecked = true
            };
            panel.Children.Add(applyScopeCheckBox);
        }

        var scrollHost = new ScrollViewer
        {
            Content = panel,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            MaxHeight = 520
        };

        var dialog = new ContentDialog
        {
            Title = _resourceService.GetString(isEdit ? "DialogEditWatermarkTitle" : "DialogWatermarkTitle"),
            Content = scrollHost,
            PrimaryButtonText = _resourceService.GetString("DialogOk"),
            CloseButtonText = _resourceService.GetString("DialogCancel"),
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = RootGrid.XamlRoot
        };

        dialog.Opened += (_, _) =>
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                inputBox.Focus(FocusState.Programmatic);
                inputBox.SelectionStart = inputBox.Text.Length;
                inputBox.SelectionLength = 0;
            });
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary || string.IsNullOrWhiteSpace(inputBox.Text))
        {
            return null;
        }

        var chosenPosition = (positionComboBox.SelectedItem as WatermarkPositionOption)?.Position ?? WatermarkPosition.Center;
        return new WatermarkOptions
        {
            Text = inputBox.Text.Trim(),
            ColorHex = selectedColorHex,
            FontSize = fontSizeSlider.Value,
            IsBold = boldCheckBox.IsChecked == true,
            Opacity = opacitySlider.Value / 100.0,
            RotationDegrees = rotationSlider.Value,
            IsTiled = tiledCheckBox.IsChecked == true,
            Position = chosenPosition,
            ApplyToAllPages = applyScopeCheckBox?.IsChecked == true
        };
    }

    private async void AddPageNumbers_Click(object sender, RoutedEventArgs e)
    {
        var doc = _viewModel.ActiveDocument;
        if (doc is null)
        {
            return;
        }

        doc.AddPageNumbers("#FF5C6470");
        _viewModel.ShowInfo(_resourceService.GetString("StatusPageNumbersAdded"));
        await RenderVisiblePagesAsync(forceRefreshOverlays: true);
    }

    private void ThumbnailListView_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isUpdatingThumbnailSelection || _viewModel.ActiveDocument is null)
        {
            return;
        }

        if (ThumbnailListView.SelectedIndex >= 0)
        {
            _isUpdatingSelectionFromThumbnail = true;
            try
            {
                _viewModel.ActiveDocument.SelectedPageIndex = ThumbnailListView.SelectedIndex;
            }
            finally
            {
                _isUpdatingSelectionFromThumbnail = false;
            }
        }
    }

    private void ThumbnailListView_DragItemsStarting(object sender, DragItemsStartingEventArgs e) =>
        BeginPageDragReorder();

    private void PageBrowserGridView_DragItemsStarting(object sender, DragItemsStartingEventArgs e) =>
        BeginPageDragReorder();

    private void ThumbnailListView_DragItemsCompleted(ListViewBase sender, DragItemsCompletedEventArgs args) =>
        CompletePageDragReorder();

    private void PageBrowserGridView_DragItemsCompleted(ListViewBase sender, DragItemsCompletedEventArgs args) =>
        CompletePageDragReorder();

    private void BeginPageDragReorder()
    {
        var doc = _viewModel.ActiveDocument;
        if (doc is null)
        {
            _dragReorderPreviousPages = null;
            _dragReorderPreviousSelectedIndex = -1;
            _dragReorderSelectedModelId = null;
            return;
        }

        _dragReorderPreviousPages = doc.Pages.Select(p => p.Model.Clone()).ToList();
        _dragReorderPreviousSelectedIndex = doc.SelectedPageIndex;
        _dragReorderSelectedModelId = doc.SelectedPage?.Model.Id;
    }

    private void CompletePageDragReorder()
    {
        var previousPages = _dragReorderPreviousPages;
        var previousSelectedIndex = _dragReorderPreviousSelectedIndex;
        var selectedModelId = _dragReorderSelectedModelId;
        _dragReorderPreviousPages = null;
        _dragReorderPreviousSelectedIndex = -1;
        _dragReorderSelectedModelId = null;

        var doc = _viewModel.ActiveDocument;
        if (doc is null || previousPages is null || previousPages.Count != doc.Pages.Count)
        {
            return;
        }

        var orderChanged = false;
        for (var i = 0; i < previousPages.Count; i++)
        {
            if (previousPages[i].Id != doc.Pages[i].Model.Id)
            {
                orderChanged = true;
                break;
            }
        }

        if (!orderChanged)
        {
            return;
        }

        ClearAnnotationSelection(renderPrevious: false);
        doc.CommitThumbnailReorder(previousPages, previousSelectedIndex);
        if (selectedModelId is Guid modelId)
        {
            var selectedPage = doc.FindPageByModelId(modelId);
            if (selectedPage is not null)
            {
                var newIndex = doc.Pages.IndexOf(selectedPage);
                if (newIndex >= 0)
                {
                    doc.SelectedPageIndex = newIndex;
                }
            }
        }

        _ = RebuildPageHostsAsync(scrollToSelectedPage: !_viewModel.IsPageBrowserMode);
    }

    private void ThumbnailListView_RightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        var doc = _viewModel.ActiveDocument;
        if (doc is null)
        {
            return;
        }

        var source = e.OriginalSource as DependencyObject;
        while (source is not null and not ListViewItem)
        {
            source = VisualTreeHelper.GetParent(source);
        }

        if (source is not ListViewItem { DataContext: PageThumbnailViewModel pageVm })
        {
            return;
        }

        var pageIndex = doc.Pages.IndexOf(pageVm);
        if (pageIndex < 0)
        {
            return;
        }

        if (!ThumbnailListView.SelectedItems.Contains(pageVm))
        {
            _isUpdatingThumbnailSelection = true;
            _isUpdatingSelectionFromThumbnail = true;
            try
            {
                ThumbnailListView.SelectedItems.Clear();
                ThumbnailListView.SelectedItems.Add(pageVm);
                doc.SelectedPageIndex = pageIndex;
            }
            finally
            {
                _isUpdatingSelectionFromThumbnail = false;
                _isUpdatingThumbnailSelection = false;
            }
        }

        var selectedIndices = GetSelectedPageIndices(doc);
        if (selectedIndices.Count == 0)
        {
            selectedIndices = [pageIndex];
        }

        ShowThumbnailContextMenu(doc, selectedIndices, e.GetPosition(ThumbnailListView));
        e.Handled = true;
    }

    private List<int> GetSelectedPageIndices(DocumentTabViewModel doc)
    {
        var indices = ThumbnailListView.SelectedItems
            .OfType<PageThumbnailViewModel>()
            .Select(vm => doc.Pages.IndexOf(vm))
            .Where(i => i >= 0)
            .Distinct()
            .OrderBy(i => i)
            .ToList();
        if (indices.Count == 0 && doc.SelectedPageIndex >= 0)
        {
            indices.Add(doc.SelectedPageIndex);
        }

        return indices;
    }

    private void ShowThumbnailContextMenu(DocumentTabViewModel doc, IReadOnlyList<int> indices, Point position)
    {
        var flyout = new MenuFlyout();
        var isMulti = indices.Count > 1;

        MenuFlyoutItem AddItem(string resourceKey, Symbol symbol, Action action)
        {
            var item = new MenuFlyoutItem
            {
                Text = _resourceService.GetString(resourceKey),
                Icon = new SymbolIcon(symbol)
            };
            item.Click += (_, _) => action();
            flyout.Items.Add(item);
            return item;
        }

        AddItem("ThumbnailMenuRotateLeft", Symbol.Rotate, () =>
        {
            doc.RotatePages(indices, -90);
            AfterThumbnailBatchChange();
        });
        AddItem("ThumbnailMenuRotateRight", Symbol.Rotate, () =>
        {
            doc.RotatePages(indices, 90);
            AfterThumbnailBatchChange();
        });
        AddItem("ThumbnailMenuDuplicate", Symbol.Copy, () =>
        {
            doc.DuplicatePages(indices);
            AfterThumbnailBatchChange();
        });
        flyout.Items.Add(new MenuFlyoutSeparator());
        AddItem("ThumbnailMenuInsertBlank", Symbol.Add, () =>
        {
            doc.InsertBlankPageAfter(indices[^1]);
            AfterThumbnailBatchChange();
        });
        AddItem("ThumbnailMenuExport", Symbol.Save, () =>
        {
            _ = ExportSelectedPagesAsync(doc, indices);
        });

        var deleteItem = AddItem("ThumbnailMenuDelete", Symbol.Delete, () =>
        {
            _ = DeleteSelectedPagesAsync(doc, indices);
        });
        deleteItem.KeyboardAccelerators.Add(new KeyboardAccelerator { Key = VirtualKey.Delete });

        flyout.ShowAt(ThumbnailListView, new Microsoft.UI.Xaml.Controls.Primitives.FlyoutShowOptions
        {
            Position = position
        });
    }

    private void AfterThumbnailBatchChange()
    {
        ClearAnnotationSelection(renderPrevious: false);
        _ = RebuildPageHostsAsync(scrollToSelectedPage: true, renderThumbnailsAfter: true);
    }

    private async Task ExportSelectedPagesAsync(DocumentTabViewModel doc, IReadOnlyList<int> indices)
    {
        if (ReferenceEquals(doc, _viewModel.ActiveDocument) == false)
        {
            return;
        }

        var pages = indices
            .Where(i => i >= 0 && i < doc.Pages.Count)
            .Select(i => doc.Pages[i].Model)
            .ToList();
        if (pages.Count == 0)
        {
            return;
        }

        var baseName = System.IO.Path.GetFileNameWithoutExtension(doc.FileName);
        var savePicker = CreatePdfSavePicker($"{baseName}_pages.pdf");
        var outputFile = await savePicker.PickSaveFileAsync();
        if (outputFile is not null)
        {
            await _viewModel.ExportSelectedPagesAsync(pages, outputFile.Path);
        }
    }

    private async Task DeleteSelectedPagesAsync(DocumentTabViewModel doc, IReadOnlyList<int> indices)
    {
        if (!ReferenceEquals(doc, _viewModel.ActiveDocument))
        {
            return;
        }

        if (indices.Count >= doc.PageCount)
        {
            _viewModel.ShowError(_resourceService.GetString("ErrorCannotDeleteLastPage"));
            return;
        }

        var message = indices.Count == 1
            ? _resourceService.Format("DialogDeletePageMessage", indices[0] + 1)
            : _resourceService.Format("DialogDeletePagesMessage", indices.Count);
        var dialog = new ContentDialog
        {
            Title = _resourceService.GetString("DialogConfirmTitle"),
            Content = message,
            PrimaryButtonText = _resourceService.GetString("DialogDelete"),
            CloseButtonText = _resourceService.GetString("DialogCancel"),
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = RootGrid.XamlRoot
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        if (doc.DeletePages(indices))
        {
            AfterThumbnailBatchChange();
        }
    }

    private void PrevPage_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.ActiveDocument is { CanGoPrevious: true } doc)
        {
            doc.SelectedPageIndex--;
        }
    }

    private void NextPage_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.ActiveDocument is { CanGoNext: true } doc)
        {
            doc.SelectedPageIndex++;
        }
    }

    private void PageJumpFlyout_Opening(object sender, object e)
    {
        var doc = _viewModel.ActiveDocument;
        _isPreparingPageJump = true;
        PageJumpNumberBox.Maximum = Math.Max(1, doc?.PageCount ?? 1);
        PageJumpNumberBox.Value = doc?.CurrentPageNumber ?? 1;
        _isPreparingPageJump = false;
        if (doc is null || doc.PageCount == 0)
        {
            _pageJumpItems = [];
            PageJumpListView.ItemsSource = null;
            return;
        }

        var items = new List<string>(doc.PageCount);
        for (var pageNumber = 1; pageNumber <= doc.PageCount; pageNumber++)
        {
            items.Add(_resourceService.Format("PageJumpItemFormat", pageNumber));
        }

        _pageJumpItems = items;
        PageJumpListView.ItemsSource = items;
    }

    private void PageJumpListView_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (_viewModel.ActiveDocument is null || e.ClickedItem is not string clickedLabel)
        {
            return;
        }

        var targetIndex = _pageJumpItems.IndexOf(clickedLabel);
        if (targetIndex < 0 || targetIndex >= _viewModel.ActiveDocument.PageCount)
        {
            return;
        }

        PageJumpFlyout.Hide();
        NavigateToPage(targetIndex);
    }

    private void PageJumpNumberBox_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (_isPreparingPageJump || double.IsNaN(args.NewValue) || _viewModel.ActiveDocument is not { } doc)
        {
            return;
        }

        var pageIndex = Math.Clamp((int)Math.Round(args.NewValue), 1, doc.PageCount) - 1;
        PageJumpFlyout.Hide();
        NavigateToPage(pageIndex);
    }

    private void GoToPage_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.ActiveDocument is null)
        {
            return;
        }

        PageJumpFlyout.ShowAt(PageJumpButton);
        PageJumpNumberBox.Focus(FocusState.Programmatic);
    }

    private void FitWidth_Click(object sender, RoutedEventArgs e) => FitPageToViewport(wholePage: false);

    private void FitPage_Click(object sender, RoutedEventArgs e) => FitPageToViewport(wholePage: true);

    private void FitPageToViewport(bool wholePage)
    {
        var doc = _viewModel.ActiveDocument;
        if (doc?.SelectedPage is null)
        {
            return;
        }

        if (_viewModel.IsPageBrowserMode)
        {
            _viewModel.ViewMode = DocumentViewMode.Standard;
        }

        // 保留垂直捲軸寬度，避免出現水平捲動
        const double margin = 20.0;
        var model = doc.SelectedPage.Model;
        var zoom = (PageScrollViewer.ActualWidth - margin) / (model.EffectiveWidthPoints * PageDisplayScale);
        if (wholePage)
        {
            zoom = Math.Min(zoom, (PageScrollViewer.ActualHeight - margin) / (model.EffectiveHeightPoints * PageDisplayScale));
        }

        var pageIndex = doc.SelectedPageIndex;
        _viewModel.SetZoom(Math.Floor(zoom * 100.0) / 100.0);
        DispatcherQueue.TryEnqueue(() => ScrollToPage(pageIndex, disableAnimation: true));
    }

    private void NavigateToPage(int pageIndex)
    {
        var doc = _viewModel.ActiveDocument;
        if (doc is null || pageIndex < 0 || pageIndex >= doc.PageCount)
        {
            return;
        }

        _isUpdatingSelectionFromScroll = true;
        try
        {
            doc.SelectedPageIndex = pageIndex;
        }
        finally
        {
            _isUpdatingSelectionFromScroll = false;
        }

        if (_viewModel.IsPageBrowserMode)
        {
            SyncPageBrowserSelection(scrollIntoView: true);
        }
        else
        {
            ScrollToPage(pageIndex, disableAnimation: false);
        }
    }

    private void ViewModeToggle_Click(object sender, RoutedEventArgs e)
    {
        if (!_viewModel.HasActiveDocument)
        {
            UpdateViewModeToggleVisual();
            return;
        }

        _viewModel.ViewMode = _viewModel.IsPageBrowserMode
            ? DocumentViewMode.Standard
            : DocumentViewMode.PageBrowser;
    }

    private void PageBrowserGridView_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isUpdatingPageBrowserSelection || _viewModel.ActiveDocument is null)
        {
            return;
        }

        if (PageBrowserGridView.SelectedIndex >= 0)
        {
            _viewModel.ActiveDocument.SelectedPageIndex = PageBrowserGridView.SelectedIndex;
        }
    }

    private void PageBrowserItem_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        var doc = _viewModel.ActiveDocument;
        if (doc is null || sender is not FrameworkElement { DataContext: PageThumbnailViewModel pageVm })
        {
            return;
        }

        var pageIndex = doc.Pages.IndexOf(pageVm);
        if (pageIndex < 0)
        {
            return;
        }

        e.Handled = true;
        OpenPageFromBrowser(pageIndex);
    }

    private void OpenPageFromBrowser(int pageIndex)
    {
        var doc = _viewModel.ActiveDocument;
        if (doc is null || pageIndex < 0 || pageIndex >= doc.Pages.Count)
        {
            return;
        }

        _isUpdatingSelectionFromScroll = true;
        try
        {
            doc.SelectedPageIndex = pageIndex;
        }
        finally
        {
            _isUpdatingSelectionFromScroll = false;
        }

        _viewModel.ViewMode = DocumentViewMode.Standard;
    }

    // ─── 事件處理：檢視、工具、設定與檔案關聯 ─────────────────

    private void ZoomIn_Click(object sender, RoutedEventArgs e) => _viewModel.ZoomIn();

    private void ZoomOut_Click(object sender, RoutedEventArgs e) => _viewModel.ZoomOut();

    private void ResetZoom_Click(object sender, RoutedEventArgs e) => _viewModel.ResetZoom();

    private void ToggleSidebar_Click(object sender, RoutedEventArgs e) =>
        _viewModel.IsSidebarOpen = !_viewModel.IsSidebarOpen;

    private void SelectBrowseTool_Click(object sender, RoutedEventArgs e) =>
        SelectToolFromToolbar(EditorToolMode.Browse);

    private void SelectTextTool_Click(object sender, RoutedEventArgs e) =>
        SelectToolFromToolbar(EditorToolMode.Text);

    private async void SelectHighlightTool_Click(object sender, RoutedEventArgs e)
    {
        // 已有文字選取時直接套用螢光筆
        if (HasDirectTextSelection)
        {
            await ApplyTextMarkupAsync(AnnotationKind.Highlight);
            UpdateToolToggleState();
            return;
        }

        SelectToolFromToolbar(EditorToolMode.Highlight);
    }

    private void SelectWhiteoutTool_Click(object sender, RoutedEventArgs e) =>
        SelectToolFromToolbar(EditorToolMode.Whiteout);

    private void SelectInkTool_Click(object sender, RoutedEventArgs e) =>
        SelectToolFromToolbar(EditorToolMode.Ink);

    private void SelectRectangleTool_Click(object sender, RoutedEventArgs e) =>
        SelectToolFromToolbar(EditorToolMode.Rectangle);

    private void SelectEllipseTool_Click(object sender, RoutedEventArgs e) =>
        SelectToolFromToolbar(EditorToolMode.Ellipse);

    private void SelectMosaicTool_Click(object sender, RoutedEventArgs e) =>
        SelectToolFromToolbar(EditorToolMode.Mosaic);

    private void SelectToolFromToolbar(EditorToolMode mode)
    {
        _viewModel.SelectTool(mode);
        UpdateToolToggleState();
    }

    private async void InsertImageAnnotation_Click(object sender, RoutedEventArgs e) =>
        await InsertImageFromPickerAsync();

    private void StatusInfoBar_Closed(InfoBar sender, InfoBarClosedEventArgs args)
    {
        _infoBarAutoHideTimer?.Stop();
        _isPointerOverInfoBar = false;
        _viewModel.CloseNotification();
    }

    private void StatusInfoBar_PointerEntered(object sender, PointerRoutedEventArgs e)
    {
        _isPointerOverInfoBar = true;
        _infoBarAutoHideTimer?.Stop();
    }

    private void StatusInfoBar_PointerExited(object sender, PointerRoutedEventArgs e)
    {
        _isPointerOverInfoBar = false;
        if (_viewModel.IsInfoBarOpen)
        {
            ScheduleInfoBarAutoHide();
        }
    }

    private async void Settings_Click(object sender, RoutedEventArgs e)
    {
        var cardStyle = (Style)Application.Current.Resources["AppCardBorderStyle"];
        var subtitleStyle = (Style)Application.Current.Resources["AppSubtitleTextStyle"];
        var bodyStyle = (Style)Application.Current.Resources["AppBodyTextStyle"];
        var captionStyle = (Style)Application.Current.Resources["AppCaptionTextStyle"];

        Border CreateCard(UIElement child) => new()
        {
            Style = cardStyle,
            Padding = new Thickness(12),
            Child = child
        };

        TextBlock CreateHeader(string resourceKey) => new()
        {
            Text = _resourceService.GetString(resourceKey),
            Style = subtitleStyle,
            FontSize = 14
        };

        TextBlock CreateLabel(string resourceKey) => new()
        {
            Text = _resourceService.GetString(resourceKey),
            Style = bodyStyle,
            TextWrapping = TextWrapping.Wrap
        };

        TextBlock CreateCaption(string resourceKey) => new()
        {
            Text = _resourceService.GetString(resourceKey),
            Style = captionStyle,
            TextWrapping = TextWrapping.Wrap
        };

        Grid CreateSettingRow(FrameworkElement label, FrameworkElement control)
        {
            var row = new Grid { ColumnSpacing = 8 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            label.VerticalAlignment = VerticalAlignment.Center;
            control.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(control, 1);
            row.Children.Add(label);
            row.Children.Add(control);
            return row;
        }

        var assocStatusText = new TextBlock
        {
            Style = bodyStyle,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Right
        };

        void RefreshAssocStatus()
        {
            assocStatusText.Text = _viewModel.IsPdfAssociated
                ? _resourceService.GetString("SettingsFileAssocStatusRegistered")
                : _resourceService.GetString("SettingsFileAssocStatusNotRegistered");
        }

        RefreshAssocStatus();

        var assocButtonPadding = new Thickness(10, 4, 10, 4);
        var registerBtn = new Button
        {
            Content = _resourceService.GetString("SettingsRegisterAssocButton"),
            Style = (Style)Application.Current.Resources["AccentButtonStyle"],
            Padding = assocButtonPadding
        };
        registerBtn.Click += (_, _) =>
        {
            _viewModel.RegisterPdfAssociation();
            RefreshAssocStatus();
        };

        var unregisterBtn = new Button
        {
            Content = _resourceService.GetString("SettingsUnregisterAssocButton"),
            Padding = assocButtonPadding
        };
        unregisterBtn.Click += (_, _) =>
        {
            _viewModel.UnregisterPdfAssociation();
            RefreshAssocStatus();
        };

        var defaultAppsBtn = new Button
        {
            Content = _resourceService.GetString("SettingsOpenDefaultAppsButton"),
            Padding = assocButtonPadding
        };
        defaultAppsBtn.Click += (_, _) => _viewModel.OpenWindowsDefaultAppsSettings();

        var assocButtonsPanel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        assocButtonsPanel.Children.Add(registerBtn);
        assocButtonsPanel.Children.Add(unregisterBtn);
        assocButtonsPanel.Children.Add(defaultAppsBtn);

        var assocContent = new StackPanel { Spacing = 4 };
        assocContent.Children.Add(CreateSettingRow(CreateHeader("SettingsFileAssocHeader"), assocStatusText));
        assocContent.Children.Add(CreateCaption("SettingsFileAssocDescription"));
        assocContent.Children.Add(assocButtonsPanel);
        var assocCard = CreateCard(assocContent);
        Grid.SetColumnSpan(assocCard, 2);

        // 顯示模式與十款主題色彩
        const double ComboWidth = 180;
        var modeItems = new List<(string Key, string Label)>
        {
            ("System", "跟隨系統"),
            ("Light", "淺色"),
            ("Dark", "深色")
        };
        var modeCombo = new ComboBox
        {
            Width = ComboWidth,
            ItemsSource = modeItems.Select(m => m.Label).ToList(),
            SelectedIndex = Math.Max(0, modeItems.FindIndex(m => string.Equals(m.Key, _viewModel.Settings.ThemeMode, StringComparison.OrdinalIgnoreCase)))
        };
        AutomationProperties.SetName(modeCombo, _resourceService.GetString("SettingsDisplayModeLabel"));

        var themeItems = ThemeManager.Palettes.ToList();
        var themeCombo = new ComboBox
        {
            Width = ComboWidth,
            ItemsSource = themeItems.Select(t => t.DisplayName).ToList(),
            SelectedIndex = Math.Max(0, themeItems.FindIndex(t => string.Equals(t.Key, _viewModel.Settings.ColorTheme, StringComparison.OrdinalIgnoreCase)))
        };
        AutomationProperties.SetName(themeCombo, _resourceService.GetString("SettingsColorThemeLabel"));

        modeCombo.SelectionChanged += (_, _) =>
        {
            if (modeCombo.SelectedIndex >= 0 && themeCombo.SelectedIndex >= 0)
            {
                ApplyAppearance(themeItems[themeCombo.SelectedIndex].Key, modeItems[modeCombo.SelectedIndex].Key);
            }
        };

        themeCombo.SelectionChanged += (_, _) =>
        {
            if (modeCombo.SelectedIndex >= 0 && themeCombo.SelectedIndex >= 0)
            {
                ApplyAppearance(themeItems[themeCombo.SelectedIndex].Key, modeItems[modeCombo.SelectedIndex].Key);
            }
        };

        var appearanceContent = new StackPanel { Spacing = 4 };
        appearanceContent.Children.Add(CreateHeader("SettingsAppearanceHeader"));
        appearanceContent.Children.Add(CreateSettingRow(CreateLabel("SettingsDisplayModeLabel"), modeCombo));
        appearanceContent.Children.Add(CreateSettingRow(CreateLabel("SettingsColorThemeLabel"), themeCombo));
        var appearanceCard = CreateCard(appearanceContent);

        var preserveLabel = _resourceService.GetString("SettingsPreserveEditableLabel");
        var preserveToggle = new ToggleSwitch
        {
            IsOn = _viewModel.Settings.PreserveEditableAnnotations,
            MinWidth = 0,
            OnContent = string.Empty,
            OffContent = string.Empty
        };
        AutomationProperties.SetName(preserveToggle, preserveLabel);
        preserveToggle.Toggled += (_, _) =>
        {
            _viewModel.Settings.PreserveEditableAnnotations = preserveToggle.IsOn;
        };
        var savingContent = new StackPanel { Spacing = 4 };
        savingContent.Children.Add(CreateSettingRow(CreateLabel("SettingsPreserveEditableLabel"), preserveToggle));
        savingContent.Children.Add(CreateCaption("SettingsPreserveEditableDescription"));
        var savingCard = CreateCard(savingContent);

        var rememberLabel = _resourceService.GetString("SettingsRememberBrowsingLabel");
        var rememberToggle = new ToggleSwitch
        {
            IsOn = _viewModel.Settings.RememberBrowsingState,
            MinWidth = 0,
            OnContent = string.Empty,
            OffContent = string.Empty
        };
        AutomationProperties.SetName(rememberToggle, rememberLabel);
        rememberToggle.Toggled += (_, _) =>
        {
            _viewModel.Settings.RememberBrowsingState = rememberToggle.IsOn;
        };
        var browsingContent = new StackPanel { Spacing = 4 };
        browsingContent.Children.Add(CreateHeader("SettingsBrowsingHeader"));
        browsingContent.Children.Add(CreateSettingRow(CreateLabel("SettingsRememberBrowsingLabel"), rememberToggle));
        browsingContent.Children.Add(CreateCaption("SettingsRememberBrowsingDescription"));
        var browsingCard = CreateCard(browsingContent);

        var ocrLanguageOptions = BuildOcrLanguageOptions();
        var ocrLangCombo = new ComboBox
        {
            Width = ComboWidth,
            ItemsSource = ocrLanguageOptions,
            SelectedIndex = Math.Max(
                0,
                ocrLanguageOptions.FindIndex(opt =>
                    string.Equals(opt.LanguageTag, _viewModel.Settings.OcrLanguageTag, StringComparison.OrdinalIgnoreCase)))
        };
        AutomationProperties.SetName(ocrLangCombo, _resourceService.GetString("SettingsOcrLanguageLabel"));
        ocrLangCombo.SelectionChanged += (_, _) =>
        {
            if (ocrLangCombo.SelectedItem is OcrLanguageOption opt)
            {
                _viewModel.Settings.OcrLanguageTag = opt.LanguageTag;
            }
        };

        var ocrContent = new StackPanel { Spacing = 4 };
        ocrContent.Children.Add(CreateHeader("SettingsOcrHeader"));
        ocrContent.Children.Add(CreateSettingRow(CreateLabel("SettingsOcrLanguageLabel"), ocrLangCombo));
        ocrContent.Children.Add(CreateCaption("SettingsOcrLanguageDescription"));
        var ocrCard = CreateCard(ocrContent);

        var leftColumn = new StackPanel { Spacing = 8 };
        leftColumn.Children.Add(appearanceCard);
        leftColumn.Children.Add(savingCard);

        var rightColumn = new StackPanel { Spacing = 8 };
        rightColumn.Children.Add(ocrCard);
        rightColumn.Children.Add(browsingCard);

        var rootGrid = new Grid
        {
            MinWidth = 600,
            RowSpacing = 8,
            ColumnSpacing = 8
        };
        rootGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        rootGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        rootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        rootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetColumn(leftColumn, 0);
        Grid.SetRow(leftColumn, 1);
        Grid.SetColumn(rightColumn, 1);
        Grid.SetRow(rightColumn, 1);
        rootGrid.Children.Add(assocCard);
        rootGrid.Children.Add(leftColumn);
        rootGrid.Children.Add(rightColumn);

        var scrollViewer = new ScrollViewer
        {
            MaxHeight = 520,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = rootGrid
        };

        var dialog = new ContentDialog
        {
            Title = _resourceService.GetString("DialogSettingsTitle"),
            Content = scrollViewer,
            CloseButtonText = _resourceService.GetString("DialogOk"),
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = RootGrid.XamlRoot
        };
        dialog.Resources["ContentDialogMaxWidth"] = 700d;

        await dialog.ShowAsync();
        await _viewModel.SaveSettingsAsync();
    }

    private async void About_Click(object sender, RoutedEventArgs e)
    {
        var assembly = Assembly.GetExecutingAssembly();
        var version = assembly.GetName().Version?.ToString(3) ?? "1.5.0";
        var fileVersion = assembly.GetCustomAttribute<AssemblyFileVersionAttribute>()?.Version ?? "1.5.0.0";

        var dialog = new ContentDialog
        {
            Title = _resourceService.GetString("DialogAboutTitle"),
            Content = _resourceService.Format("DialogAboutBody", version, fileVersion),
            CloseButtonText = _resourceService.GetString("DialogOk"),
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = RootGrid.XamlRoot
        };

        await dialog.ShowAsync();
    }
}
