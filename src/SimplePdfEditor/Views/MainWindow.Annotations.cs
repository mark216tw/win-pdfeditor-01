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
    // ─── 標註繪製與選取再編輯視覺呈現 ──────────────────────────

    private static bool IsHostMaterialized(PageViewHost host) => host.SurfaceGrid is not null;

    private async Task RenderAnnotationOverlayAsync(PageViewHost host)
    {
        if (!IsHostMaterialized(host))
        {
            return;
        }

        var canvas = host.OverlayCanvas;
        var pageModel = host.Model;
        var canvasWidth = host.DisplayWidth;
        var canvasHeight = host.DisplayHeight;

        canvas.Children.Clear();
        _selectionHandles.Clear();
        _editSelectionFrame = null;
        host.IsOverlayRendered = true;
        DrawSearchHighlights(canvas, host.PageIndex, canvasWidth, canvasHeight);
        DrawDirectTextSelectionHighlights(canvas, host.PageIndex, canvasWidth, canvasHeight);
        var zoom = _viewModel.ActiveDocument?.ZoomFactor ?? 1.0;
        var displayScale = zoom * PageDisplayScale;

        foreach (var annotation in pageModel.Annotations)
        {
            var left = annotation.NormalizedX * canvasWidth;
            var top = annotation.NormalizedY * canvasHeight;
            var width = Math.Max(MinEditableWidth, annotation.NormalizedWidth * canvasWidth);
            var height = Math.Max(MinEditableHeight, annotation.NormalizedHeight * canvasHeight);
            var strokeBrush = new SolidColorBrush(ColorHexHelper.ToUiColor(annotation.ColorHex, annotation.Opacity));
            var strokeThickness = Math.Max(1.0, annotation.StrokeThickness * zoom);

            FrameworkElement? element = null;
            var positionAtBounds = true;

            // 隨頁面旋轉的內容以旋轉前的寬高建立，再整體旋轉
            var contentRotation = annotation.Kind is AnnotationKind.Text or AnnotationKind.Image or AnnotationKind.Mosaic
                or AnnotationKind.Underline or AnnotationKind.Strikethrough
                    ? AnnotationRotationHelper.Normalize(annotation.ContentRotation)
                    : 0;
            var isSideways = contentRotation is 90 or 270;
            var innerWidth = isSideways ? height : width;
            var innerHeight = isSideways ? width : height;

            switch (annotation.Kind)
            {
                case AnnotationKind.Highlight:
                    element = new Border
                    {
                        Width = width,
                        Height = height,
                        Background = new SolidColorBrush(ColorHexHelper.ToUiColor(annotation.ColorHex, 0.42)),
                        CornerRadius = new CornerRadius(2)
                    };
                    break;

                case AnnotationKind.Whiteout:
                    element = new Border
                    {
                        Width = width,
                        Height = height,
                        Background = (Brush)Application.Current.Resources["AppWhiteoutBrush"],
                        BorderBrush = (Brush)Application.Current.Resources["AppBorderBrush"],
                        BorderThickness = new Thickness(1)
                    };
                    break;

                case AnnotationKind.Rectangle:
                    element = new Rectangle
                    {
                        Width = width,
                        Height = height,
                        Fill = new SolidColorBrush(Colors.Transparent),
                        Stroke = strokeBrush,
                        StrokeThickness = strokeThickness
                    };
                    break;

                case AnnotationKind.Ellipse:
                    element = new Ellipse
                    {
                        Width = width,
                        Height = height,
                        Fill = new SolidColorBrush(Colors.Transparent),
                        Stroke = strokeBrush,
                        StrokeThickness = strokeThickness
                    };
                    break;

                case AnnotationKind.Mosaic:
                    if (annotation.ImageBytes is { Length: > 0 })
                    {
                        if (!_annotationImageCache.TryGetValue(annotation.Id, out var blurBitmap))
                        {
                            blurBitmap = await BitmapHelper.FromBytesAsync(annotation.ImageBytes);
                            if (blurBitmap is not null)
                            {
                                _annotationImageCache[annotation.Id] = blurBitmap;
                            }
                        }

                        element = new Image
                        {
                            Width = innerWidth,
                            Height = innerHeight,
                            Source = blurBitmap,
                            Stretch = Stretch.Fill
                        };
                    }

                    break;

                case AnnotationKind.Ink:
                    if (annotation.StrokePoints.Count >= 2)
                    {
                        var polyline = new Polyline
                        {
                            Stroke = strokeBrush,
                            StrokeThickness = strokeThickness,
                            StrokeLineJoin = PenLineJoin.Round,
                            StrokeStartLineCap = PenLineCap.Round,
                            StrokeEndLineCap = PenLineCap.Round
                        };
                        foreach (var pt in annotation.StrokePoints)
                        {
                            polyline.Points.Add(new Point(pt.X * canvasWidth, pt.Y * canvasHeight));
                        }

                        element = polyline;
                        positionAtBounds = false;
                    }

                    break;

                case AnnotationKind.Image:
                    if (annotation.ImageBytes is { Length: > 0 })
                    {
                        if (!_annotationImageCache.TryGetValue(annotation.Id, out var bitmap))
                        {
                            bitmap = await BitmapHelper.FromBytesAsync(annotation.ImageBytes);
                            if (bitmap is not null)
                            {
                                _annotationImageCache[annotation.Id] = bitmap;
                            }
                        }

                        element = new Border
                        {
                            Width = innerWidth,
                            Height = innerHeight,
                            Background = new SolidColorBrush(Colors.Transparent),
                            BorderBrush = (Brush)Application.Current.Resources["AppBorderBrush"],
                            BorderThickness = new Thickness(1),
                            Child = new Image
                            {
                                Source = bitmap,
                                Stretch = Stretch.Uniform
                            }
                        };
                    }

                    break;

                case AnnotationKind.Watermark:
                    {
                        var wmFontSize = WatermarkLayoutHelper.ClampFontSize(annotation.FontSize);
                        var wmDisplayFontSize = Math.Max(12.0, wmFontSize * displayScale);
                        var wmOpacity = WatermarkLayoutHelper.ClampOpacity(annotation.Opacity);
                        var wmAngle = WatermarkLayoutHelper.ClampRotation(annotation.RotationDegrees);
                        var wmBrush = new SolidColorBrush(ColorHexHelper.ToUiColor(annotation.ColorHex, wmOpacity));
                        var wmWeight = annotation.IsBold ? FontWeights.Bold : FontWeights.Normal;

                        if (annotation.IsTiled)
                        {
                            var tileCanvas = new Canvas
                            {
                                Width = canvasWidth,
                                Height = canvasHeight,
                                Background = null,
                                Clip = new RectangleGeometry
                                {
                                    Rect = new Rect(0, 0, canvasWidth, canvasHeight)
                                }
                            };

                            var tileCenters = WatermarkLayoutHelper.CalculateTileCenters(
                                pageModel.EffectiveWidthPoints,
                                pageModel.EffectiveHeightPoints,
                                annotation.Text,
                                wmFontSize,
                                annotation.IsBold);
                            var tileHeight = Math.Max(48.0, wmDisplayFontSize * 2.2);
                            foreach (var center in tileCenters)
                            {
                                var tileHost = new Grid
                                {
                                    Width = canvasWidth,
                                    Height = tileHeight,
                                    Background = null,
                                    RenderTransformOrigin = new Point(0.5, 0.5),
                                    RenderTransform = new RotateTransform { Angle = wmAngle },
                                    Children =
                                    {
                                        new TextBlock
                                        {
                                            Text = annotation.Text,
                                            TextAlignment = TextAlignment.Center,
                                            HorizontalAlignment = HorizontalAlignment.Center,
                                            VerticalAlignment = VerticalAlignment.Center,
                                            FontSize = wmDisplayFontSize,
                                            FontWeight = wmWeight,
                                            Foreground = wmBrush
                                        }
                                    }
                                };
                                Canvas.SetLeft(tileHost, (center.X * canvasWidth) - (canvasWidth / 2.0));
                                Canvas.SetTop(tileHost, (center.Y * canvasHeight) - (tileHeight / 2.0));
                                tileCanvas.Children.Add(tileHost);
                            }

                            element = tileCanvas;
                            left = 0;
                            top = 0;
                            width = canvasWidth;
                            height = canvasHeight;
                        }
                        else
                        {
                            element = new Grid
                            {
                                Width = width,
                                Height = height,
                                Background = new SolidColorBrush(Colors.Transparent),
                                Children =
                                {
                                    new TextBlock
                                    {
                                        Text = annotation.Text,
                                        TextAlignment = TextAlignment.Center,
                                        HorizontalAlignment = HorizontalAlignment.Center,
                                        VerticalAlignment = VerticalAlignment.Center,
                                        FontSize = wmDisplayFontSize,
                                        FontWeight = wmWeight,
                                        Foreground = wmBrush,
                                        RenderTransformOrigin = new Point(0.5, 0.5),
                                        RenderTransform = new RotateTransform { Angle = wmAngle }
                                    }
                                }
                            };
                        }
                    }

                    break;

                case AnnotationKind.Underline:
                case AnnotationKind.Strikethrough:
                    var line = new Rectangle
                    {
                        Width = innerWidth,
                        Height = MarkupLineHelper.GetThickness(innerHeight),
                        Fill = strokeBrush,
                        VerticalAlignment = VerticalAlignment.Top,
                        Margin = new Thickness(0, MarkupLineHelper.GetTop(annotation.Kind, innerHeight), 0, 0)
                    };
                    element = new Grid
                    {
                        Width = innerWidth,
                        Height = innerHeight,
                        Background = new SolidColorBrush(Colors.Transparent),
                        Children = { line }
                    };
                    break;

                case AnnotationKind.Text:
                    var textDisplayFontSize = Math.Max(4.0, annotation.FontSize * displayScale);
                    element = new Border
                    {
                        Width = innerWidth,
                        Height = innerHeight,
                        Padding = new Thickness(0),
                        Background = (Brush)Application.Current.Resources["AppAccentSoftBrush"],
                        BorderBrush = strokeBrush,
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(4),
                        Child = new TextBlock
                        {
                            Text = annotation.Text,
                            FontSize = textDisplayFontSize,
                            FontWeight = annotation.IsBold ? FontWeights.Bold : FontWeights.Normal,
                            LineHeight = textDisplayFontSize * AnnotationLayoutHelper.TextLineHeightFactor,
                            LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                            Foreground = strokeBrush,
                            TextWrapping = TextWrapping.Wrap,
                            HorizontalAlignment = HorizontalAlignment.Stretch,
                            VerticalAlignment = VerticalAlignment.Center
                        }
                    };
                    break;
            }

            if (element is null)
            {
                continue;
            }

            if (contentRotation != 0)
            {
                element = WrapRotated(element, width, height, innerWidth, innerHeight, contentRotation);
            }

            var capturedAnnotation = annotation;
            var capturedElement = element;

            if (positionAtBounds)
            {
                Canvas.SetLeft(element, left);
                Canvas.SetTop(element, top);
            }

            // 支援點選、拖曳移動與雙擊再編輯
            if (IsEditableAnnotation(capturedAnnotation.Kind))
            {
                element.PointerPressed += (_, e) =>
                {
                    if (_viewModel.IsSelectTextMode)
                    {
                        return;
                    }

                    var pt = e.GetCurrentPoint(canvas);
                    if (!pt.Properties.IsLeftButtonPressed)
                    {
                        return;
                    }

                    e.Handled = true;
                    if (capturedAnnotation.Kind == AnnotationKind.Watermark && capturedAnnotation.IsTiled)
                    {
                        SelectAnnotation(host.PageIndex, capturedAnnotation.Id);
                        return;
                    }

                    SelectAnnotation(host.PageIndex, capturedAnnotation.Id, renderOverlays: false);
                    BeginEditDrag(host, capturedAnnotation, capturedElement, AnnotationEditDragMode.Move, pt.Position, e.Pointer);
                };

                element.DoubleTapped += async (_, e) =>
                {
                    if (_viewModel.IsSelectTextMode)
                    {
                        return;
                    }

                    e.Handled = true;
                    SelectAnnotation(host.PageIndex, capturedAnnotation.Id);
                    if (capturedAnnotation.Kind == AnnotationKind.Text)
                    {
                        await EditTextAnnotationAsync(host, capturedAnnotation);
                    }
                    else if (capturedAnnotation.Kind == AnnotationKind.Watermark)
                    {
                        await EditWatermarkAnnotationAsync(host, capturedAnnotation);
                    }
                    else if (capturedAnnotation.Kind == AnnotationKind.Image)
                    {
                        await ReplaceImageAnnotationAsync(host, capturedAnnotation);
                    }
                };
            }

            // 右鍵選單（編輯文字／更換圖片／刪除標註）
            element.RightTapped += (_, e) =>
            {
                if (_viewModel.IsSelectTextMode)
                {
                    return;
                }

                e.Handled = true;
                ShowAnnotationContextMenu(host, capturedAnnotation, capturedElement, e.GetPosition(capturedElement));
            };

            canvas.Children.Add(element);

            // 若目前標註被選取，繪製選取外框與四角縮放控制點
            if (_selectedAnnotationPageIndex == host.PageIndex && _selectedAnnotationId == capturedAnnotation.Id)
            {
                AddSelectionAdorner(host, capturedAnnotation, capturedElement, left, top, width, height);
            }
        }
    }

    private static Grid WrapRotated(
        FrameworkElement content,
        double width,
        double height,
        double innerWidth,
        double innerHeight,
        int degrees)
    {
        content.RenderTransformOrigin = new Point(0.5, 0.5);
        content.RenderTransform = new RotateTransform { Angle = degrees };
        Canvas.SetLeft(content, (width - innerWidth) / 2.0);
        Canvas.SetTop(content, (height - innerHeight) / 2.0);
        return new Grid
        {
            Width = width,
            Height = height,
            Background = new SolidColorBrush(Colors.Transparent),
            Children = { new Canvas { Children = { content } } }
        };
    }

    private void AddSelectionAdorner(
        PageViewHost host,
        PageAnnotation annotation,
        FrameworkElement targetElement,
        double left,
        double top,
        double width,
        double height)
    {
        var canvas = host.OverlayCanvas;
        var accentBrush = (Brush)Application.Current.Resources["AppAccentBrush"];
        var handleFill = (Brush)Application.Current.Resources["AppPagePaperBrush"];
        _selectionHandles.Clear();

        var frame = new Rectangle
        {
            Width = width + 4,
            Height = height + 4,
            Stroke = accentBrush,
            StrokeThickness = 1.5,
            StrokeDashArray = [4, 2],
            IsHitTestVisible = false
        };
        Canvas.SetLeft(frame, left - 2);
        Canvas.SetTop(frame, top - 2);
        canvas.Children.Add(frame);
        _editSelectionFrame = frame;

        if (annotation.Kind == AnnotationKind.Watermark && annotation.IsTiled)
        {
            return;
        }

        var corners = new (AnnotationEditDragMode Mode, double X, double Y)[]
        {
            (AnnotationEditDragMode.ResizeTopLeft, left, top),
            (AnnotationEditDragMode.ResizeTopRight, left + width, top),
            (AnnotationEditDragMode.ResizeBottomLeft, left, top + height),
            (AnnotationEditDragMode.ResizeBottomRight, left + width, top + height)
        };

        foreach (var (mode, cx, cy) in corners)
        {
            var capturedMode = mode;
            var handle = new Border
            {
                Width = ResizeHandleSize,
                Height = ResizeHandleSize,
                Background = handleFill,
                BorderBrush = accentBrush,
                BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(2)
            };
            Canvas.SetLeft(handle, cx - (ResizeHandleSize / 2.0));
            Canvas.SetTop(handle, cy - (ResizeHandleSize / 2.0));
            handle.PointerPressed += (_, e) =>
            {
                var pt = e.GetCurrentPoint(canvas);
                if (!pt.Properties.IsLeftButtonPressed)
                {
                    return;
                }

                e.Handled = true;
                BeginEditDrag(host, annotation, targetElement, capturedMode, pt.Position, e.Pointer);
            };
            canvas.Children.Add(handle);
            _selectionHandles.Add((mode, handle));
        }
    }

    private void UpdateSelectionAdornerBounds(double left, double top, double width, double height)
    {
        if (_editSelectionFrame is not null)
        {
            Canvas.SetLeft(_editSelectionFrame, left - 2);
            Canvas.SetTop(_editSelectionFrame, top - 2);
            _editSelectionFrame.Width = width + 4;
            _editSelectionFrame.Height = height + 4;
        }

        foreach (var (mode, handle) in _selectionHandles)
        {
            var (cx, cy) = mode switch
            {
                AnnotationEditDragMode.ResizeTopLeft => (left, top),
                AnnotationEditDragMode.ResizeTopRight => (left + width, top),
                AnnotationEditDragMode.ResizeBottomLeft => (left, top + height),
                AnnotationEditDragMode.ResizeBottomRight => (left + width, top + height),
                _ => (left, top)
            };

            Canvas.SetLeft(handle, cx - (ResizeHandleSize / 2.0));
            Canvas.SetTop(handle, cy - (ResizeHandleSize / 2.0));
        }
    }

    private void ShowAnnotationContextMenu(
        PageViewHost host,
        PageAnnotation annotation,
        FrameworkElement anchorElement,
        Point position)
    {
        var flyout = new MenuFlyout();

        if (annotation.Kind == AnnotationKind.Text)
        {
            var editItem = new MenuFlyoutItem
            {
                Text = _resourceService.GetString("AnnotationMenuEditText"),
                Icon = new SymbolIcon(Symbol.Edit)
            };
            editItem.Click += async (_, _) => await EditTextAnnotationAsync(host, annotation);
            flyout.Items.Add(editItem);
        }
        else if (annotation.Kind == AnnotationKind.Watermark)
        {
            var editWatermarkItem = new MenuFlyoutItem
            {
                Text = _resourceService.GetString("AnnotationMenuEditWatermark"),
                Icon = new SymbolIcon(Symbol.Edit)
            };
            editWatermarkItem.Click += async (_, _) => await EditWatermarkAnnotationAsync(host, annotation);
            flyout.Items.Add(editWatermarkItem);

            if (annotation.GroupId is { } groupId
                && (_viewModel.ActiveDocument?.CountWatermarksInGroup(groupId) ?? 0) > 1)
            {
                var deleteGroupItem = new MenuFlyoutItem
                {
                    Text = _resourceService.GetString("AnnotationMenuDeleteWatermarkGroup"),
                    Icon = new SymbolIcon(Symbol.Delete)
                };
                deleteGroupItem.Click += async (_, _) =>
                {
                    if (_viewModel.ActiveDocument?.RemoveWatermarkGroup(groupId) == true)
                    {
                        ClearAnnotationSelection(renderPrevious: false);
                        _viewModel.ShowInfo(_resourceService.GetString("StatusWatermarkGroupDeleted"));
                        await RenderVisiblePagesAsync(forceRefreshOverlays: true);
                    }
                };
                flyout.Items.Add(deleteGroupItem);
            }
        }
        else if (annotation.Kind == AnnotationKind.Image)
        {
            var replaceItem = new MenuFlyoutItem
            {
                Text = _resourceService.GetString("AnnotationMenuReplaceImage"),
                Icon = new SymbolIcon(Symbol.Pictures)
            };
            replaceItem.Click += async (_, _) => await ReplaceImageAnnotationAsync(host, annotation);
            flyout.Items.Add(replaceItem);
        }

        var deleteItem = new MenuFlyoutItem
        {
            Text = _resourceService.GetString("AnnotationMenuDelete"),
            Icon = new SymbolIcon(Symbol.Delete)
        };
        deleteItem.Click += async (_, _) =>
        {
            _annotationImageCache.Remove(annotation.Id);
            if (_viewModel.ActiveDocument?.RemoveAnnotationFromPage(host.PageIndex, annotation.Id) == true)
            {
                if (_selectedAnnotationId == annotation.Id)
                {
                    ClearAnnotationSelection(renderPrevious: false);
                }

                await RenderAnnotationOverlayAsync(host);
            }
        };
        flyout.Items.Add(deleteItem);

        flyout.ShowAt(anchorElement, new Microsoft.UI.Xaml.Controls.Primitives.FlyoutShowOptions
        {
            Position = position
        });
    }

    private (PageViewHost Host, PageAnnotation Annotation)? GetSelectedAnnotation()
    {
        if (_selectedAnnotationId is null || _selectedAnnotationPageIndex < 0 || _selectedAnnotationPageIndex >= _pageHosts.Count)
        {
            return null;
        }

        var host = _pageHosts[_selectedAnnotationPageIndex];
        var annotation = host.Model.Annotations.FirstOrDefault(a => a.Id == _selectedAnnotationId.Value);
        if (annotation is null)
        {
            return null;
        }

        return (host, annotation);
    }

    private void SelectAnnotation(int pageIndex, Guid annotationId, bool renderOverlays = true)
    {
        var prevPageIndex = _selectedAnnotationPageIndex;
        var changed = _selectedAnnotationPageIndex != pageIndex || _selectedAnnotationId != annotationId;

        _selectedAnnotationPageIndex = pageIndex;
        _selectedAnnotationId = annotationId;

        if (_viewModel.ActiveDocument is not null && pageIndex >= 0 && pageIndex < _viewModel.ActiveDocument.PageCount)
        {
            _isUpdatingSelectionFromScroll = true;
            try
            {
                _viewModel.ActiveDocument.SelectedPageIndex = pageIndex;
            }
            finally
            {
                _isUpdatingSelectionFromScroll = false;
            }
        }

        SyncStyleBarFromSelectedAnnotation();
        UpdateToolToggleState();

        if (!renderOverlays)
        {
            return;
        }

        if (changed && prevPageIndex >= 0 && prevPageIndex < _pageHosts.Count && prevPageIndex != pageIndex)
        {
            _ = RenderAnnotationOverlayAsync(_pageHosts[prevPageIndex]);
        }

        if (pageIndex >= 0 && pageIndex < _pageHosts.Count)
        {
            _ = RenderAnnotationOverlayAsync(_pageHosts[pageIndex]);
        }
    }

    private void ClearAnnotationSelection(bool renderPrevious = true)
    {
        var prevPageIndex = _selectedAnnotationPageIndex;
        var hadSelection = _selectedAnnotationId.HasValue;

        _selectedAnnotationPageIndex = -1;
        _selectedAnnotationId = null;
        _editSelectionFrame = null;

        if (hadSelection)
        {
            UpdateToolToggleState();
            if (renderPrevious && prevPageIndex >= 0 && prevPageIndex < _pageHosts.Count)
            {
                _ = RenderAnnotationOverlayAsync(_pageHosts[prevPageIndex]);
            }
        }
    }

    private void SyncStyleBarFromSelectedAnnotation()
    {
        var selected = GetSelectedAnnotation();
        if (selected is null)
        {
            return;
        }

        var annotation = selected.Value.Annotation;
        var features = AnnotationStyleResolver.GetFeatures(annotation.Kind);
        _isInitializingStyleBar = true;
        try
        {
            if (features.HasFlag(AnnotationStyleFeatures.Color))
            {
                _viewModel.SelectedColorHex = annotation.ColorHex;
                UpdateColorPickerVisual();
            }

            if (features.HasFlag(AnnotationStyleFeatures.Font) || features.HasFlag(AnnotationStyleFeatures.Bold))
            {
                var fontOptions = FontSizeOptions.ToList();
                var displayFontSize = Math.Round(annotation.FontSize, 1);
                if (!fontOptions.Any(f => Math.Abs(f - displayFontSize) < 0.05))
                {
                    fontOptions.Add(displayFontSize);
                    fontOptions.Sort();
                }

                FontSizeComboBox.ItemsSource = fontOptions;
                FontSizeComboBox.SelectedItem = fontOptions.First(f => Math.Abs(f - displayFontSize) < 0.05);
                BoldToggleButton.IsChecked = annotation.IsBold;
            }

            if (features.HasFlag(AnnotationStyleFeatures.Stroke))
            {
                var closestStroke = StrokeThicknessOptions.OrderBy(s => Math.Abs(s - annotation.StrokeThickness)).First();
                StrokeThicknessComboBox.SelectedItem = closestStroke;
            }

            if (features.HasFlag(AnnotationStyleFeatures.MosaicIntensity))
            {
                _viewModel.SelectedMosaicBlockSize = MosaicHelper.ClampBlockSizePoints(annotation.MosaicBlockSize);
                MosaicBlockSizeComboBox.SelectedItem = FindClosestMosaicOption(_viewModel.SelectedMosaicBlockSize);
            }
        }
        finally
        {
            _isInitializingStyleBar = false;
        }
    }

    private async Task ApplyStyleChangeToSelectedAnnotationAsync(Action<PageAnnotation> updateAction)
    {
        var selected = GetSelectedAnnotation();
        if (selected is null || _viewModel.ActiveDocument is null)
        {
            return;
        }

        var (host, annotation) = selected.Value;
        if (_viewModel.ActiveDocument.UpdateAnnotationOnPage(host.PageIndex, annotation.Id, updateAction))
        {
            await RenderAnnotationOverlayAsync(host);
        }
    }

    private async Task EditTextAnnotationAsync(PageViewHost host, PageAnnotation annotation)
    {
        var updatedText = await PromptTextAnnotationAsync(annotation.Text, isEdit: true);
        if (string.IsNullOrWhiteSpace(updatedText) || _viewModel.ActiveDocument is null)
        {
            return;
        }

        var doc = _viewModel.ActiveDocument;
        var scale = doc.ZoomFactor * PageDisplayScale;
        var boxWidth = Math.Max(MinEditableWidth, annotation.NormalizedWidth * host.DisplayWidth);
        var boxHeight = Math.Max(MinEditableHeight, annotation.NormalizedHeight * host.DisplayHeight);
        if (annotation.ContentRotation is 90 or 270)
        {
            (boxWidth, boxHeight) = (boxHeight, boxWidth);
        }

        var fittedDisplayFont = AnnotationLayoutHelper.CalculateFontSizeToFitBounds(
            updatedText,
            boxWidth,
            boxHeight,
            AnnotationLayoutHelper.MinFontSize * scale,
            AnnotationLayoutHelper.MaxFontSize * scale,
            annotation.IsBold);
        var fittedFontSize = Math.Clamp(
            fittedDisplayFont / scale,
            AnnotationLayoutHelper.MinFontSize,
            AnnotationLayoutHelper.MaxFontSize);

        if (doc.UpdateAnnotationOnPage(host.PageIndex, annotation.Id, a =>
        {
            a.Text = updatedText;
            a.FontSize = fittedFontSize;
        }))
        {
            SyncStyleBarFromSelectedAnnotation();
            await RenderAnnotationOverlayAsync(host);
        }
    }

    private async Task ReplaceImageAnnotationAsync(PageViewHost host, PageAnnotation annotation)
    {
        var imageBytes = await PickImageBytesAsync();
        if (imageBytes is null || imageBytes.Length == 0 || _viewModel.ActiveDocument is null)
        {
            return;
        }

        _annotationImageCache.Remove(annotation.Id);
        if (_viewModel.ActiveDocument.UpdateAnnotationOnPage(host.PageIndex, annotation.Id, a => a.ImageBytes = imageBytes))
        {
            await RenderAnnotationOverlayAsync(host);
        }
    }

    private void BeginEditDrag(
        PageViewHost host,
        PageAnnotation annotation,
        FrameworkElement element,
        AnnotationEditDragMode mode,
        Point pointerPosition,
        Microsoft.UI.Xaml.Input.Pointer pointer)
    {
        _editDragMode = mode;
        _editDragHost = host;
        _editDragAnnotation = annotation;
        _editDragElement = element;
        _editDragStartPointer = pointerPosition;
        _editDragMoved = false;

        _editOrigLeft = annotation.NormalizedX * host.DisplayWidth;
        _editOrigTop = annotation.NormalizedY * host.DisplayHeight;
        _editOrigWidth = Math.Max(MinEditableWidth, annotation.NormalizedWidth * host.DisplayWidth);
        _editOrigHeight = Math.Max(MinEditableHeight, annotation.NormalizedHeight * host.DisplayHeight);
        _editOrigFontSize = annotation.FontSize;
        _editDragTextElement = annotation.Kind == AnnotationKind.Text && element is Border { Child: TextBlock textBlock }
            ? textBlock
            : null;

        _editCurrentLeft = _editOrigLeft;
        _editCurrentTop = _editOrigTop;
        _editCurrentWidth = _editOrigWidth;
        _editCurrentHeight = _editOrigHeight;
        _editCurrentFontSize = _editOrigFontSize;
        _editDragHadAdorner = _editSelectionFrame is not null && _selectionHandles.Count > 0;

        host.OverlayCanvas.CapturePointer(pointer);
    }

    // ─── 畫布指標互動（選取拖曳／縮放 + 點擊放置 + 拖曳繪製） ───

    private async void PageOverlayCanvas_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (sender is not Canvas { Tag: PageViewHost host } canvas
            || _viewModel.ActiveDocument is null
            || _isMosaicGenerating
            || _interactionState.IsRunningOcr)
        {
            return;
        }

        var point = e.GetCurrentPoint(canvas);
        if (!point.Properties.IsLeftButtonPressed)
        {
            return;
        }

        // 選取文字模式：直接拖曳選取或雙擊選字
        if (_viewModel.IsSelectTextMode)
        {
            e.Handled = true;
            await BeginDirectTextSelectionAsync(host, canvas, point.Position, e.Pointer);
            return;
        }

        // 瀏覽模式：Shift + 左鍵拖曳框選文字複製，否則點擊空白處取消選取
        if (_viewModel.IsBrowseMode)
        {
            var shiftDown = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift)
                .HasFlag(CoreVirtualKeyStates.Down);
            if (shiftDown && !host.Model.IsBlankPage && host.DisplayWidth > 0 && host.DisplayHeight > 0)
            {
                ClearAnnotationSelection();
                _isSelectingText = true;
                _textSelectionHost = host;
                _textSelectionStartPoint = point.Position;
                _textSelectionRectElement = new Rectangle
                {
                    Fill = new SolidColorBrush(Windows.UI.Color.FromArgb(64, 0, 120, 215)),
                    Stroke = new SolidColorBrush(Windows.UI.Color.FromArgb(200, 0, 120, 215)),
                    StrokeThickness = 1,
                    IsHitTestVisible = false
                };
                Canvas.SetLeft(_textSelectionRectElement, point.Position.X);
                Canvas.SetTop(_textSelectionRectElement, point.Position.Y);
                canvas.Children.Add(_textSelectionRectElement);
                canvas.CapturePointer(e.Pointer);
                e.Handled = true;
                return;
            }

            ClearAnnotationSelection();
            return;
        }

        if (_selectedAnnotationId.HasValue)
        {
            ClearAnnotationSelection(renderPrevious: false);
            await RenderAnnotationOverlayAsync(host);
        }

        // 更新目前頁索引為使用者點擊的頁面
        if (_viewModel.ActiveDocument.SelectedPageIndex != host.PageIndex)
        {
            _isUpdatingSelectionFromScroll = true;
            try
            {
                _viewModel.ActiveDocument.SelectedPageIndex = host.PageIndex;
            }
            finally
            {
                _isUpdatingSelectionFromScroll = false;
            }
        }

        var canvasWidth = host.DisplayWidth;
        var canvasHeight = host.DisplayHeight;
        if (canvasWidth <= 0 || canvasHeight <= 0)
        {
            return;
        }

        var pos = point.Position;
        var normX = Math.Clamp(pos.X / canvasWidth, 0.0, 0.96);
        var normY = Math.Clamp(pos.Y / canvasHeight, 0.0, 0.96);

        // 拖曳型工具：畫筆、矩形、橢圓、螢光筆、白色遮罩、馬賽克、區域 OCR
        if (_viewModel.SelectedToolMode is EditorToolMode.Ink
            or EditorToolMode.Rectangle
            or EditorToolMode.Ellipse
            or EditorToolMode.Highlight
            or EditorToolMode.Whiteout
            or EditorToolMode.Mosaic
            or EditorToolMode.Ocr)
        {
            _isDrawing = true;
            _drawingHost = host;
            _dragStartPoint = pos;
            canvas.CapturePointer(e.Pointer);

            var mode = _viewModel.SelectedToolMode;
            var previewBrush = new SolidColorBrush(ColorHexHelper.ToUiColor(_viewModel.SelectedColorHex));
            var previewThickness = Math.Max(1.0, _viewModel.SelectedStrokeThickness * _viewModel.ActiveDocument.ZoomFactor);

            if (mode == EditorToolMode.Ink)
            {
                _activeInkPoints.Clear();
                _activeInkPoints.Add(new NormalizedPoint(normX, normY));
                _activeInkPreview = new Polyline
                {
                    Stroke = previewBrush,
                    StrokeThickness = previewThickness,
                    StrokeLineJoin = PenLineJoin.Round,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round
                };
                _activeInkPreview.Points.Add(pos);
                canvas.Children.Add(_activeInkPreview);
            }
            else
            {
                _activeShapePreview = mode switch
                {
                    EditorToolMode.Rectangle => new Rectangle
                    {
                        Stroke = previewBrush,
                        StrokeThickness = previewThickness,
                        Fill = new SolidColorBrush(Colors.Transparent)
                    },
                    EditorToolMode.Ellipse => new Ellipse
                    {
                        Stroke = previewBrush,
                        StrokeThickness = previewThickness,
                        Fill = new SolidColorBrush(Colors.Transparent)
                    },
                    EditorToolMode.Highlight => new Rectangle
                    {
                        Fill = new SolidColorBrush(ColorHexHelper.ToUiColor(_viewModel.SelectedColorHex, 0.42)),
                        Stroke = new SolidColorBrush(ColorHexHelper.ToUiColor(_viewModel.SelectedColorHex, 0.85)),
                        StrokeThickness = 1.5
                    },
                    EditorToolMode.Whiteout => new Rectangle
                    {
                        Fill = (Brush)Application.Current.Resources["AppWhiteoutBrush"],
                        Stroke = (Brush)Application.Current.Resources["AppBorderBrush"],
                        StrokeThickness = 1.0
                    },
                    _ => new Rectangle
                    {
                        Fill = (Brush)Application.Current.Resources["AppAccentSoftBrush"],
                        Stroke = (Brush)Application.Current.Resources["AppAccentBrush"],
                        StrokeThickness = 1.5,
                        StrokeDashArray = [4, 2]
                    }
                };
                Canvas.SetLeft(_activeShapePreview, pos.X);
                Canvas.SetTop(_activeShapePreview, pos.Y);
                canvas.Children.Add(_activeShapePreview);
            }

            return;
        }

        // 點擊型工具：文字
        if (_viewModel.SelectedToolMode == EditorToolMode.Text)
        {
            var text = await PromptTextAnnotationAsync(initialText: null, isEdit: false);
            if (string.IsNullOrWhiteSpace(text) || _viewModel.ActiveDocument is null)
            {
                return;
            }

            var textScale = _viewModel.ActiveDocument.ZoomFactor * PageDisplayScale;
            const double defaultTextWidthFraction = 0.28;
            var textBoxWidth = Math.Max(MinEditableWidth, defaultTextWidthFraction * host.DisplayWidth);
            var textBoxHeight = AnnotationLayoutHelper.CalculateRequiredHeight(
                text,
                textBoxWidth,
                _viewModel.SelectedFontSize * textScale,
                _viewModel.SelectedIsBold);
            var normalizedTextHeight = Math.Clamp(textBoxHeight / Math.Max(1.0, host.DisplayHeight), 0.015, 1.0 - normY);

            var newAnnotation = new PageAnnotation
            {
                Kind = AnnotationKind.Text,
                NormalizedX = normX,
                NormalizedY = normY,
                NormalizedWidth = defaultTextWidthFraction,
                NormalizedHeight = normalizedTextHeight,
                Text = text,
                FontSize = _viewModel.SelectedFontSize,
                IsBold = _viewModel.SelectedIsBold,
                ColorHex = _viewModel.SelectedColorHex
            };

            if (_viewModel.ActiveDocument is not null)
            {
                _viewModel.ActiveDocument.AddAnnotationToPage(host.PageIndex, newAnnotation);
                await RenderAnnotationOverlayAsync(host);
            }
        }
    }

    private void PageOverlayCanvas_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (sender is not Canvas { Tag: PageViewHost host } canvas)
        {
            return;
        }

        // 處理直接選取文字拖曳
        if (_isDraggingDirectTextSelection && ReferenceEquals(_directTextSelectionHost, host))
        {
            UpdateDirectTextSelectionMove(host, e.GetCurrentPoint(canvas).Position);
            e.Handled = true;
            return;
        }

        // 處理瀏覽模式文字框選拖曳
        if (_isSelectingText && _textSelectionHost == host && _textSelectionRectElement is not null)
        {
            var pos = e.GetCurrentPoint(canvas).Position;
            var left = Math.Clamp(Math.Min(_textSelectionStartPoint.X, pos.X), 0.0, host.DisplayWidth);
            var top = Math.Clamp(Math.Min(_textSelectionStartPoint.Y, pos.Y), 0.0, host.DisplayHeight);
            var right = Math.Clamp(Math.Max(_textSelectionStartPoint.X, pos.X), 0.0, host.DisplayWidth);
            var bottom = Math.Clamp(Math.Max(_textSelectionStartPoint.Y, pos.Y), 0.0, host.DisplayHeight);
            Canvas.SetLeft(_textSelectionRectElement, left);
            Canvas.SetTop(_textSelectionRectElement, top);
            _textSelectionRectElement.Width = Math.Max(1.0, right - left);
            _textSelectionRectElement.Height = Math.Max(1.0, bottom - top);
            e.Handled = true;
            return;
        }

        // 處理既有標註的移動或縮放拖曳
        if (_editDragMode != AnnotationEditDragMode.None && _editDragHost == host && _editDragElement is not null)
        {
            var pos = e.GetCurrentPoint(canvas).Position;
            var dx = pos.X - _editDragStartPointer.X;
            var dy = pos.Y - _editDragStartPointer.Y;

            if (!_editDragMoved && Math.Abs(dx) < 3.0 && Math.Abs(dy) < 3.0)
            {
                return;
            }

            _editDragMoved = true;

            var maxW = host.DisplayWidth;
            var maxH = host.DisplayHeight;

            if (_editDragMode == AnnotationEditDragMode.Move)
            {
                _editCurrentLeft = Math.Clamp(_editOrigLeft + dx, 0.0, Math.Max(0.0, maxW - _editOrigWidth));
                _editCurrentTop = Math.Clamp(_editOrigTop + dy, 0.0, Math.Max(0.0, maxH - _editOrigHeight));
                _editCurrentWidth = _editOrigWidth;
                _editCurrentHeight = _editOrigHeight;
            }
            else
            {
                var left = _editOrigLeft;
                var top = _editOrigTop;
                var right = _editOrigLeft + _editOrigWidth;
                var bottom = _editOrigTop + _editOrigHeight;

                switch (_editDragMode)
                {
                    case AnnotationEditDragMode.ResizeTopLeft:
                        left = Math.Clamp(_editOrigLeft + dx, 0.0, right - MinEditableWidth);
                        top = Math.Clamp(_editOrigTop + dy, 0.0, bottom - MinEditableHeight);
                        break;
                    case AnnotationEditDragMode.ResizeTopRight:
                        right = Math.Clamp(right + dx, left + MinEditableWidth, maxW);
                        top = Math.Clamp(_editOrigTop + dy, 0.0, bottom - MinEditableHeight);
                        break;
                    case AnnotationEditDragMode.ResizeBottomLeft:
                        left = Math.Clamp(_editOrigLeft + dx, 0.0, right - MinEditableWidth);
                        bottom = Math.Clamp(bottom + dy, top + MinEditableHeight, maxH);
                        break;
                    case AnnotationEditDragMode.ResizeBottomRight:
                        right = Math.Clamp(right + dx, left + MinEditableWidth, maxW);
                        bottom = Math.Clamp(bottom + dy, top + MinEditableHeight, maxH);
                        break;
                }

                _editCurrentLeft = left;
                _editCurrentTop = top;
                _editCurrentWidth = Math.Max(MinEditableWidth, right - left);
                _editCurrentHeight = Math.Max(MinEditableHeight, bottom - top);
            }

            Canvas.SetLeft(_editDragElement, _editCurrentLeft);
            Canvas.SetTop(_editDragElement, _editCurrentTop);
            _editDragElement.Width = _editCurrentWidth;
            _editDragElement.Height = _editCurrentHeight;

            if (_editDragAnnotation?.Kind == AnnotationKind.Text
                && _editDragMode != AnnotationEditDragMode.Move)
            {
                var scale = (_viewModel.ActiveDocument?.ZoomFactor ?? 1.0) * PageDisplayScale;
                var sideways = _editDragAnnotation.ContentRotation is 90 or 270;
                var fittedDisplayFont = AnnotationLayoutHelper.CalculateFontSizeToFitBounds(
                    _editDragAnnotation.Text,
                    sideways ? _editCurrentHeight : _editCurrentWidth,
                    sideways ? _editCurrentWidth : _editCurrentHeight,
                    AnnotationLayoutHelper.MinFontSize * scale,
                    AnnotationLayoutHelper.MaxFontSize * scale,
                    _editDragAnnotation.IsBold);
                _editCurrentFontSize = Math.Clamp(
                    fittedDisplayFont / scale,
                    AnnotationLayoutHelper.MinFontSize,
                    AnnotationLayoutHelper.MaxFontSize);

                if (_editDragTextElement is not null)
                {
                    var textDisplayFont = Math.Max(4.0, _editCurrentFontSize * scale);
                    _editDragTextElement.FontSize = textDisplayFont;
                    _editDragTextElement.LineHeight = textDisplayFont * AnnotationLayoutHelper.TextLineHeightFactor;
                }
            }

            UpdateSelectionAdornerBounds(_editCurrentLeft, _editCurrentTop, _editCurrentWidth, _editCurrentHeight);

            return;
        }

        // 處理新標註的拖曳繪製
        if (!_isDrawing || _drawingHost != host)
        {
            return;
        }

        var canvasWidth = host.DisplayWidth;
        var canvasHeight = host.DisplayHeight;
        if (canvasWidth <= 0 || canvasHeight <= 0)
        {
            return;
        }

        var drawPos = e.GetCurrentPoint(canvas).Position;
        var clampedX = Math.Clamp(drawPos.X, 0, canvasWidth);
        var clampedY = Math.Clamp(drawPos.Y, 0, canvasHeight);

        if (_activeInkPreview is not null)
        {
            _activeInkPreview.Points.Add(new Point(clampedX, clampedY));
            _activeInkPoints.Add(new NormalizedPoint(clampedX / canvasWidth, clampedY / canvasHeight));
        }
        else if (_activeShapePreview is not null)
        {
            var left = Math.Min(_dragStartPoint.X, clampedX);
            var top = Math.Min(_dragStartPoint.Y, clampedY);
            var width = Math.Abs(clampedX - _dragStartPoint.X);
            var height = Math.Abs(clampedY - _dragStartPoint.Y);
            Canvas.SetLeft(_activeShapePreview, left);
            Canvas.SetTop(_activeShapePreview, top);
            _activeShapePreview.Width = width;
            _activeShapePreview.Height = height;
        }
    }

    private async void PageOverlayCanvas_PointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (sender is not Canvas { Tag: PageViewHost host } canvas)
        {
            return;
        }

        // 完成直接選取文字拖曳
        if (_isDraggingDirectTextSelection && ReferenceEquals(_directTextSelectionHost, host))
        {
            EndDirectTextSelection(host, canvas, e.Pointer);
            e.Handled = true;
            return;
        }

        // 完成瀏覽模式文字框選並複製
        if (_isSelectingText && _textSelectionHost == host)
        {
            var endPos = e.GetCurrentPoint(canvas).Position;
            var startPos = _textSelectionStartPoint;
            var marquee = _textSelectionRectElement;
            _isSelectingText = false;
            _textSelectionHost = null;
            _textSelectionRectElement = null;
            canvas.ReleasePointerCapture(e.Pointer);
            if (marquee is not null)
            {
                canvas.Children.Remove(marquee);
            }

            if (host.DisplayWidth > 0 && host.DisplayHeight > 0)
            {
                var left = Math.Clamp(Math.Min(startPos.X, endPos.X), 0.0, host.DisplayWidth);
                var top = Math.Clamp(Math.Min(startPos.Y, endPos.Y), 0.0, host.DisplayHeight);
                var right = Math.Clamp(Math.Max(startPos.X, endPos.X), 0.0, host.DisplayWidth);
                var bottom = Math.Clamp(Math.Max(startPos.Y, endPos.Y), 0.0, host.DisplayHeight);
                if (right - left >= 4.0 && bottom - top >= 4.0)
                {
                    var visualRegion = new NormalizedRect(
                        left / host.DisplayWidth,
                        top / host.DisplayHeight,
                        (right - left) / host.DisplayWidth,
                        (bottom - top) / host.DisplayHeight);
                    await CopySelectedRegionTextAsync(host.Model, visualRegion);
                }
            }

            e.Handled = true;
            return;
        }

        // 完成既有標註的移動或縮放
        if (_editDragMode != AnnotationEditDragMode.None && _editDragHost == host)
        {
            var annotation = _editDragAnnotation;
            var moved = _editDragMoved;
            var newLeft = _editCurrentLeft;
            var newTop = _editCurrentTop;
            var newWidth = _editCurrentWidth;
            var newHeight = _editCurrentHeight;
            var newFontSize = _editCurrentFontSize;
            var hadAdorner = _editDragHadAdorner;

            _editDragMode = AnnotationEditDragMode.None;
            _editDragHost = null;
            _editDragAnnotation = null;
            _editDragElement = null;
            _editDragTextElement = null;
            _editDragMoved = false;
            _editDragHadAdorner = false;
            canvas.ReleasePointerCapture(e.Pointer);

            var mosaicRegenerated = false;
            var editDoc = _viewModel.ActiveDocument;
            if (moved && annotation is not null && editDoc is not null && host.DisplayWidth > 0 && host.DisplayHeight > 0)
            {
                var normalizedX = Math.Clamp(newLeft / host.DisplayWidth, 0.0, 1.0);
                var normalizedY = Math.Clamp(newTop / host.DisplayHeight, 0.0, 1.0);
                var normalizedWidth = Math.Clamp(newWidth / host.DisplayWidth, 0.01, 1.0);
                var normalizedHeight = Math.Clamp(newHeight / host.DisplayHeight, 0.01, 1.0);

                if (annotation.Kind == AnnotationKind.Mosaic)
                {
                    byte[]? patch = null;
                    _isMosaicGenerating = true;
                    try
                    {
                        patch = await _pageMosaicService.CreateMosaicPatchAsync(
                            host.Model,
                            normalizedX,
                            normalizedY,
                            normalizedWidth,
                            normalizedHeight,
                            annotation.MosaicBlockSize);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "重新產生馬賽克標註失敗。");
                        _viewModel.ShowError(_resourceService.Format("ErrorMosaicFailed", ex.Message));
                    }
                    finally
                    {
                        _isMosaicGenerating = false;
                    }

                    if (patch is not null && ReferenceEquals(_viewModel.ActiveDocument, editDoc))
                    {
                        _annotationImageCache.Remove(annotation.Id);
                        editDoc.UpdateAnnotationOnPage(host.PageIndex, annotation.Id, a =>
                        {
                            a.NormalizedX = normalizedX;
                            a.NormalizedY = normalizedY;
                            a.NormalizedWidth = normalizedWidth;
                            a.NormalizedHeight = normalizedHeight;
                            a.ImageBytes = patch;
                            a.ContentRotation = 0;
                        });
                        mosaicRegenerated = true;
                    }
                }
                else
                {
                    editDoc.UpdateAnnotationOnPage(host.PageIndex, annotation.Id, a =>
                    {
                        a.NormalizedX = normalizedX;
                        a.NormalizedY = normalizedY;
                        a.NormalizedWidth = normalizedWidth;
                        a.NormalizedHeight = normalizedHeight;
                        if (a.Kind == AnnotationKind.Text)
                        {
                            a.FontSize = newFontSize;
                        }
                    });
                }

                SyncStyleBarFromSelectedAnnotation();
            }

            if (!moved
                || !hadAdorner
                || mosaicRegenerated
                || annotation?.Kind == AnnotationKind.Mosaic
                || annotation is { ContentRotation: not 0 })
            {
                await RenderAnnotationOverlayAsync(host);
            }

            return;
        }

        if (!_isDrawing || _drawingHost != host)
        {
            return;
        }

        _isDrawing = false;
        _drawingHost = null;
        canvas.ReleasePointerCapture(e.Pointer);

        var canvasWidth = host.DisplayWidth;
        var canvasHeight = host.DisplayHeight;
        var doc = _viewModel.ActiveDocument;

        if (doc is not null && canvasWidth > 0 && canvasHeight > 0)
        {
            PageAnnotation? pendingMosaic = null;
            if (_activeInkPreview is not null && _activeInkPoints.Count >= 2)
            {
                var inkAnnotation = new PageAnnotation
                {
                    Kind = AnnotationKind.Ink,
                    ColorHex = _viewModel.SelectedColorHex,
                    StrokeThickness = _viewModel.SelectedStrokeThickness,
                    StrokePoints = [.. _activeInkPoints]
                };
                doc.AddAnnotationToPage(host.PageIndex, inkAnnotation);
            }
            else if (_activeShapePreview is not null
                && _activeShapePreview.Width >= 8
                && _activeShapePreview.Height >= 8)
            {
                var left = Canvas.GetLeft(_activeShapePreview);
                var top = Canvas.GetTop(_activeShapePreview);
                var mode = _viewModel.SelectedToolMode;
                var boundsX = Math.Clamp(left / canvasWidth, 0.0, 1.0);
                var boundsY = Math.Clamp(top / canvasHeight, 0.0, 1.0);
                var normalizedWidth = Math.Clamp(_activeShapePreview.Width / canvasWidth, 0.01, 1.0);
                var normalizedHeight = Math.Clamp(_activeShapePreview.Height / canvasHeight, 0.01, 1.0);

                if (mode == EditorToolMode.Ocr)
                {
                    var ocrRegion = new NormalizedRect(boundsX, boundsY, normalizedWidth, normalizedHeight);
                    _activeInkPreview = null;
                    _activeShapePreview = null;
                    _activeInkPoints.Clear();
                    await RenderAnnotationOverlayAsync(host);
                    if (ReferenceEquals(_viewModel.ActiveDocument, doc))
                    {
                        await RunRegionOcrAsync(doc, host, ocrRegion);
                    }

                    return;
                }

                if (mode == EditorToolMode.Mosaic)
                {
                    pendingMosaic = new PageAnnotation
                    {
                        Kind = AnnotationKind.Mosaic,
                        NormalizedX = boundsX,
                        NormalizedY = boundsY,
                        NormalizedWidth = normalizedWidth,
                        NormalizedHeight = normalizedHeight,
                        MosaicBlockSize = _viewModel.SelectedMosaicBlockSize
                    };
                }
                else
                {
                    var kind = mode switch
                    {
                        EditorToolMode.Highlight => AnnotationKind.Highlight,
                        EditorToolMode.Whiteout => AnnotationKind.Whiteout,
                        EditorToolMode.Ellipse => AnnotationKind.Ellipse,
                        _ => AnnotationKind.Rectangle
                    };
                    var shapeAnnotation = new PageAnnotation
                    {
                        Kind = kind,
                        NormalizedX = boundsX,
                        NormalizedY = boundsY,
                        NormalizedWidth = normalizedWidth,
                        NormalizedHeight = normalizedHeight,
                        ColorHex = kind == AnnotationKind.Whiteout ? "#FFFFFFFF" : _viewModel.SelectedColorHex,
                        StrokeThickness = kind is AnnotationKind.Rectangle or AnnotationKind.Ellipse
                            ? _viewModel.SelectedStrokeThickness
                            : 1.5
                    };
                    doc.AddAnnotationToPage(host.PageIndex, shapeAnnotation);
                }
            }

            _activeInkPreview = null;
            _activeShapePreview = null;
            _activeInkPoints.Clear();

            if (pendingMosaic is not null && ReferenceEquals(_viewModel.ActiveDocument, doc))
            {
                await AddMosaicAnnotationAsync(doc, host, pendingMosaic);
            }
            else
            {
                await RenderAnnotationOverlayAsync(host);
            }
        }
        else
        {
            _activeInkPreview = null;
            _activeShapePreview = null;
            _activeInkPoints.Clear();
        }
    }

    private async Task AddMosaicAnnotationAsync(DocumentTabViewModel doc, PageViewHost host, PageAnnotation annotation)
    {
        if (host.Model.IsBlankPage)
        {
            _viewModel.ShowInfo(_resourceService.GetString("InfoMosaicBlankPage"));
            await RenderAnnotationOverlayAsync(host);
            return;
        }

        _isMosaicGenerating = true;
        byte[]? patch = null;
        var failed = false;
        try
        {
            patch = await _pageMosaicService.CreateMosaicPatchAsync(
                host.Model,
                annotation.NormalizedX,
                annotation.NormalizedY,
                annotation.NormalizedWidth,
                annotation.NormalizedHeight,
                annotation.MosaicBlockSize);
        }
        catch (Exception ex)
        {
            failed = true;
            _logger.LogError(ex, "產生馬賽克標註失敗。");
            _viewModel.ShowError(_resourceService.Format("ErrorMosaicFailed", ex.Message));
        }
        finally
        {
            _isMosaicGenerating = false;
        }

        if (patch is not null
            && ReferenceEquals(_viewModel.ActiveDocument, doc)
            && host.PageIndex >= 0
            && host.PageIndex < doc.Pages.Count
            && ReferenceEquals(doc.Pages[host.PageIndex].Model, host.Model))
        {
            annotation.ImageBytes = patch;
            doc.AddAnnotationToPage(host.PageIndex, annotation);
        }
        else if (!failed && patch is null)
        {
            _viewModel.ShowError(_resourceService.GetString("ErrorMosaicInvalidRegion"));
        }

        if (host.PageIndex >= 0 && host.PageIndex < _pageHosts.Count && ReferenceEquals(_pageHosts[host.PageIndex], host))
        {
            await RenderAnnotationOverlayAsync(host);
        }
    }

    private async Task<byte[]?> PickImageBytesAsync()
    {
        var hwnd = WindowNative.GetWindowHandle(this);
        var title = _resourceService.GetString("DialogPickImageTitle");
        var filePath = NativeFileDialogHelper.PickImageFile(hwnd, title);
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            return null;
        }

        return await File.ReadAllBytesAsync(filePath);
    }

    private async Task InsertImageFromPickerAsync()
    {
        if (_viewModel.IsPageBrowserMode)
        {
            _viewModel.ViewMode = DocumentViewMode.Standard;
        }

        var doc = _viewModel.ActiveDocument;
        if (doc is null || doc.SelectedPageIndex < 0 || doc.SelectedPageIndex >= doc.Pages.Count)
        {
            return;
        }

        var imageBytes = await PickImageBytesAsync();
        if (imageBytes is null || imageBytes.Length == 0)
        {
            return;
        }

        var pageIndex = doc.SelectedPageIndex;
        if (pageIndex < 0 || pageIndex >= _pageHosts.Count)
        {
            return;
        }

        var host = _pageHosts[pageIndex];
        var pageModel = doc.Pages[pageIndex].Model;
        (uint Width, uint Height)? pixelSize;
        try
        {
            pixelSize = await BitmapHelper.GetPixelSizeAsync(imageBytes);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "讀取圖片檔案失敗。");
            _viewModel.ShowError(_resourceService.GetString("ErrorInvalidImage"));
            return;
        }

        if (pixelSize is null)
        {
            _viewModel.ShowError(_resourceService.GetString("ErrorInvalidImage"));
            return;
        }

        var bounds = AnnotationLayoutHelper.CalculateCenteredImageBounds(
            pixelSize.Value.Width,
            pixelSize.Value.Height,
            pageModel.EffectiveWidthPoints,
            pageModel.EffectiveHeightPoints);

        var annotation = new PageAnnotation
        {
            Kind = AnnotationKind.Image,
            NormalizedX = bounds.X,
            NormalizedY = bounds.Y,
            NormalizedWidth = bounds.Width,
            NormalizedHeight = bounds.Height,
            ImageBytes = imageBytes
        };

        _viewModel.SelectedToolMode = EditorToolMode.Browse;
        doc.AddAnnotationToPage(pageIndex, annotation);
        SelectAnnotation(pageIndex, annotation.Id, renderOverlays: false);
        await RenderAnnotationOverlayAsync(host);
    }

    private async Task<string?> PromptTextAnnotationAsync(string? initialText, bool isEdit)
    {
        var inputBox = new TextBox
        {
            PlaceholderText = _resourceService.GetString("DialogAddTextPlaceholder"),
            Text = initialText ?? string.Empty,
            AcceptsReturn = false,
            MinWidth = 320
        };
        inputBox.SelectionStart = inputBox.Text.Length;

        var dialog = new ContentDialog
        {
            Title = _resourceService.GetString(isEdit ? "DialogEditTextTitle" : "DialogAddTextTitle"),
            Content = inputBox,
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

        var result = await dialog.ShowAsync();
        return result == ContentDialogResult.Primary ? inputBox.Text.Trim() : null;
    }

    private async Task<bool> ConfirmUnsavedChangesAsync(DocumentTabViewModel document)
    {
        var dialog = new ContentDialog
        {
            Title = _resourceService.GetString("DialogUnsavedTitle"),
            Content = _resourceService.Format("DialogUnsavedMessage", document.FileName),
            PrimaryButtonText = _resourceService.GetString("DialogSave"),
            SecondaryButtonText = _resourceService.GetString("DialogDiscard"),
            CloseButtonText = _resourceService.GetString("DialogCancel"),
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = RootGrid.XamlRoot
        };

        var result = await dialog.ShowAsync();
        if (result == ContentDialogResult.Primary)
        {
            return await _viewModel.SaveDocumentAsync(document);
        }

        return result == ContentDialogResult.Secondary;
    }

    private FileOpenPicker CreatePdfOpenPicker()
    {
        var picker = new FileOpenPicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary
        };
        picker.FileTypeFilter.Add(".pdf");
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
        return picker;
    }

    private FileSavePicker CreatePdfSavePicker(string suggestedFileName)
    {
        var picker = new FileSavePicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            SuggestedFileName = System.IO.Path.GetFileNameWithoutExtension(suggestedFileName)
        };
        picker.FileTypeChoices.Add("PDF 文件", [".pdf"]);
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
        return picker;
    }
}
