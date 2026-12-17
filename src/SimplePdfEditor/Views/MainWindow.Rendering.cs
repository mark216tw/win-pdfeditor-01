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
    // ─── 連續多頁容器建立、捲動同步與延遲渲染 ──────────────────

    private async Task RebuildPageHostsAsync(
        bool scrollToSelectedPage = false,
        bool renderThumbnailsAfter = false,
        bool restoreReadingPosition = false)
    {
        CancelPageRender();
        if (renderThumbnailsAfter)
        {
            CancelThumbnailRender();
        }

        var doc = _viewModel.ActiveDocument;
        if (restoreReadingPosition && doc is not null)
        {
            BeginRestoreReadingPosition(doc, disableAnimation: true);
        }
        else
        {
            CancelPendingReadingPositionRestore();
        }

        _pageHosts.Clear();
        PagesStackPanel.Children.Clear();
        _annotationImageCache.Clear();
        ClearDirectTextSelection();
        _pendingScrollTargetOffset = null;
        _isPendingScrollTargetQueued = false;

        if (doc is null)
        {
            return;
        }

        _pageRenderCts = new CancellationTokenSource();
        var token = _pageRenderCts.Token;

        var paperBrush = (Brush)Application.Current.Resources["AppPagePaperBrush"];

        for (var i = 0; i < doc.Pages.Count; i++)
        {
            var pageModel = doc.Pages[i].Model;
            var displayWidth = Math.Max(120.0, pageModel.EffectiveWidthPoints * PageDisplayScale * doc.ZoomFactor);
            var displayHeight = Math.Max(120.0, pageModel.EffectiveHeightPoints * PageDisplayScale * doc.ZoomFactor);

            // 只建立輕量占位 Border；實際的 Image／Canvas 等到頁面接近可視範圍才建立（視覺虛擬化）
            var container = new Border
            {
                Background = paperBrush,
                BorderThickness = new Thickness(0),
                Margin = new Thickness(0),
                Padding = new Thickness(0),
                Width = displayWidth,
                Height = displayHeight
            };

            var host = new PageViewHost
            {
                PageIndex = i,
                Model = pageModel,
                Container = container,
                DisplayWidth = displayWidth,
                DisplayHeight = displayHeight,
                RenderedRasterWidth = 0,
                RenderedRotation = pageModel.RotationDegrees
            };

            _pageHosts.Add(host);
            PagesStackPanel.Children.Add(container);
        }

        if (scrollToSelectedPage && !restoreReadingPosition && doc.SelectedPageIndex >= 0)
        {
            if (doc.SelectedPageIndex > 0 || PageScrollViewer.VerticalOffset > 0)
            {
                DispatcherQueue.TryEnqueue(() =>
                {
                    if (!token.IsCancellationRequested)
                    {
                        ScrollToPage(doc.SelectedPageIndex, disableAnimation: true);
                    }
                });
            }
        }

        await RenderVisiblePagesAsync();

        if (renderThumbnailsAfter && !token.IsCancellationRequested && _viewModel.ActiveDocument == doc)
        {
            _ = RenderAllThumbnailsAsync();
        }
    }

    private async Task UpdatePageHostSizesForZoomAsync()
    {
        var doc = _viewModel.ActiveDocument;
        if (doc is null || _pageHosts.Count != doc.Pages.Count)
        {
            _pendingFitWidthPageIndex = -1;
            ClearZoomAnchor();
            await RebuildPageHostsAsync(scrollToSelectedPage: true);
            return;
        }

        var oldScrollableHeight = PageScrollViewer.ScrollableHeight;
        var scrollRatio = oldScrollableHeight > 0
            ? PageScrollViewer.VerticalOffset / oldScrollableHeight
            : 0.0;

        CancelPageRender();
        _pageRenderCts = new CancellationTokenSource();
        var token = _pageRenderCts.Token;

        for (var i = 0; i < _pageHosts.Count; i++)
        {
            var host = _pageHosts[i];
            host.Model = doc.Pages[i].Model;
            var displayWidth = Math.Max(120.0, host.Model.EffectiveWidthPoints * PageDisplayScale * doc.ZoomFactor);
            var displayHeight = Math.Max(120.0, host.Model.EffectiveHeightPoints * PageDisplayScale * doc.ZoomFactor);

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

        var viewportWidth = PageScrollViewer.ViewportWidth > 0
            ? PageScrollViewer.ViewportWidth
            : PageViewportHost.ActualWidth;
        var viewportHeight = PageScrollViewer.ViewportHeight > 0
            ? PageScrollViewer.ViewportHeight
            : PageViewportHost.ActualHeight;
        double? targetViewTop = null;

        if (_pendingFitWidthPageIndex >= 0)
        {
            var fitPageIndex = Math.Clamp(_pendingFitWidthPageIndex, 0, _pageHosts.Count - 1);
            _pendingFitWidthPageIndex = -1;
            ClearZoomAnchor();
            var pageHeights = _pageHosts.Select(h => h.DisplayHeight).ToList();
            var targetY = ViewportZoomAnchorCalculator.CalculatePageTop(pageHeights, PageSpacing, fitPageIndex);
            var currentH = _pendingScrollTargetOffset?.Horizontal ?? PageScrollViewer.HorizontalOffset;
            _pendingScrollTargetOffset = (currentH, targetY);
            _isPendingScrollTargetQueued = true;
            targetViewTop = targetY;

            var activeDoc = doc;
            DispatcherQueue.TryEnqueue(() =>
            {
                if (token.IsCancellationRequested || !ReferenceEquals(_viewModel.ActiveDocument, activeDoc))
                {
                    return;
                }

                _isPendingScrollTargetQueued = false;
                PageScrollViewer.UpdateLayout();
                var changed = PageScrollViewer.ChangeView(null, targetY, null, disableAnimation: true);
                if (!changed || Math.Abs(PageScrollViewer.VerticalOffset - targetY) < 1.0)
                {
                    _pendingScrollTargetOffset = null;
                }

                ScheduleVisiblePagesRender();
            });
        }
        else if (_pendingZoomAnchor is { } anchor && anchor.PageIndex >= 0 && anchor.PageIndex < _pageHosts.Count)
        {
            ClearZoomAnchor();
            var pageSizes = _pageHosts.Select(h => (h.DisplayWidth, h.DisplayHeight)).ToList();
            var (targetH, targetV) = ViewportZoomAnchorCalculator.CalculateTargetOffsets(
                anchor,
                pageSizes,
                PageSpacing,
                viewportWidth,
                viewportHeight);
            _pendingScrollTargetOffset = (targetH, targetV);
            _isPendingScrollTargetQueued = true;
            targetViewTop = targetV;

            DispatcherQueue.TryEnqueue(() =>
            {
                if (token.IsCancellationRequested)
                {
                    return;
                }

                _isPendingScrollTargetQueued = false;
                PageScrollViewer.UpdateLayout();
                var changed = PageScrollViewer.ChangeView(targetH, targetV, null, disableAnimation: true);
                if (!changed
                    || (Math.Abs(PageScrollViewer.VerticalOffset - targetV) < 1.0
                        && Math.Abs(PageScrollViewer.HorizontalOffset - targetH) < 1.0))
                {
                    _pendingScrollTargetOffset = null;
                }

                ScheduleVisiblePagesRender();
            });
        }
        else if (scrollRatio > 0)
        {
            var totalContentHeight = _pageHosts.Sum(h => h.DisplayHeight)
                + (PageSpacing * Math.Max(0, _pageHosts.Count - 1));
            var estimatedScrollableHeight = Math.Max(0.0, totalContentHeight - (viewportHeight > 0 ? viewportHeight : 900.0));
            var estimatedTargetV = scrollRatio * estimatedScrollableHeight;
            var currentH = _pendingScrollTargetOffset?.Horizontal ?? PageScrollViewer.HorizontalOffset;
            _pendingScrollTargetOffset = (currentH, estimatedTargetV);
            _isPendingScrollTargetQueued = true;
            targetViewTop = estimatedTargetV;

            DispatcherQueue.TryEnqueue(() =>
            {
                if (token.IsCancellationRequested)
                {
                    return;
                }

                _isPendingScrollTargetQueued = false;
                PageScrollViewer.UpdateLayout();
                if (PageScrollViewer.ScrollableHeight > 0)
                {
                    var actualTargetV = scrollRatio * PageScrollViewer.ScrollableHeight;
                    var changed = PageScrollViewer.ChangeView(null, actualTargetV, null, disableAnimation: true);
                    if (!changed || Math.Abs(PageScrollViewer.VerticalOffset - actualTargetV) < 1.0)
                    {
                        _pendingScrollTargetOffset = null;
                    }
                }
                else
                {
                    _pendingScrollTargetOffset = null;
                }

                ScheduleVisiblePagesRender();
            });
        }
        else
        {
            _pendingScrollTargetOffset = null;
            _isPendingScrollTargetQueued = false;
        }

        await RenderVisiblePagesAsync(overrideViewTop: targetViewTop);
    }

    private void ClearZoomAnchor()
    {
        _pendingZoomAnchor = null;
    }

    private void CancelPageRender()
    {
        _pageRenderCts?.Cancel();
        _pageRenderCts?.Dispose();
        _pageRenderCts = null;
    }

    private void CancelThumbnailRender()
    {
        _thumbnailRenderCts?.Cancel();
        _thumbnailRenderCts?.Dispose();
        _thumbnailRenderCts = null;
    }

    private async Task RenderVisiblePagesAsync(bool forceRefreshOverlays = false, double? overrideViewTop = null)
    {
        var doc = _viewModel.ActiveDocument;
        if (doc is null || _pageHosts.Count == 0)
        {
            return;
        }

        // 不取消仍在進行中的有效可視頁面渲染，避免初始載入時因 SizeChanged/ViewChanged 連續觸發造成首頁被取消而空白
        if (_pageRenderCts is null || _pageRenderCts.IsCancellationRequested)
        {
            _pageRenderCts = new CancellationTokenSource();
        }

        var token = _pageRenderCts.Token;

        var viewportHeight = PageScrollViewer.ViewportHeight > 0 ? PageScrollViewer.ViewportHeight : 900.0;
        var viewTop = overrideViewTop ?? _pendingScrollTargetOffset?.Vertical ?? PageScrollViewer.VerticalOffset;
        var viewBottom = viewTop + viewportHeight;
        var buffer = viewportHeight * 1.0;

        var primaryHosts = new List<PageViewHost>();
        var bufferHosts = new List<PageViewHost>();
        double currentY = 0;

        for (var i = 0; i < _pageHosts.Count; i++)
        {
            var host = _pageHosts[i];
            var pageTop = currentY;
            var pageBottom = pageTop + host.DisplayHeight;
            currentY = pageBottom + PageSpacing;

            if (pageBottom >= viewTop && pageTop <= viewBottom)
            {
                primaryHosts.Add(host);
            }
            else if (pageBottom >= viewTop - buffer && pageTop <= viewBottom + buffer)
            {
                bufferHosts.Add(host);
            }
        }

        // 若版面尚未測量完成，優先渲染目前頁與下一頁
        if (primaryHosts.Count == 0)
        {
            var center = Math.Clamp(doc.SelectedPageIndex, 0, _pageHosts.Count - 1);
            primaryHosts.Add(_pageHosts[center]);
            if (center + 1 < _pageHosts.Count)
            {
                bufferHosts.Add(_pageHosts[center + 1]);
            }

            if (center - 1 >= 0)
            {
                bufferHosts.Add(_pageHosts[center - 1]);
            }
        }

        // 只為可視頁與緩衝頁建立完整 UI 視覺樹，其餘頁面維持輕量占位
        foreach (var host in primaryHosts)
        {
            MaterializeHost(host);
        }

        foreach (var host in bufferHosts)
        {
            MaterializeHost(host);
        }

        // 先受控並行渲染目前可視範圍內頁面（讓畫面立刻顯示），再預載上下緩衝頁
        await RenderHostBatchAsync(primaryHosts, token, forceRefreshOverlays);
        if (token.IsCancellationRequested)
        {
            return;
        }

        await RenderHostBatchAsync(bufferHosts, token, forceRefreshOverlays);

        if (!token.IsCancellationRequested)
        {
            var latestViewportHeight = PageScrollViewer.ViewportHeight > 0 ? PageScrollViewer.ViewportHeight : viewportHeight;
            TrimMaterializedPages(PageScrollViewer.VerticalOffset, _pendingScrollTargetOffset?.Vertical, latestViewportHeight);
        }
    }

    private async Task RenderHostBatchAsync(
        IReadOnlyList<PageViewHost> hosts,
        CancellationToken token,
        bool forceRefreshOverlays)
    {
        if (hosts.Count == 0)
        {
            return;
        }

        if (hosts.Count == 1)
        {
            await RenderPageHostAsync(hosts[0], token, forceRefreshOverlays);
            return;
        }

        var tasks = new List<Task>(hosts.Count);
        foreach (var host in hosts)
        {
            if (token.IsCancellationRequested)
            {
                break;
            }

            tasks.Add(RenderPageHostWithLimitAsync(host, token, forceRefreshOverlays));
        }

        await Task.WhenAll(tasks);
    }

    private async Task RenderPageHostWithLimitAsync(
        PageViewHost host,
        CancellationToken token,
        bool forceRefreshOverlays)
    {
        try
        {
            await _renderConcurrencySemaphore.WaitAsync(token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        try
        {
            if (!token.IsCancellationRequested)
            {
                await RenderPageHostAsync(host, token, forceRefreshOverlays);
            }
        }
        finally
        {
            _renderConcurrencySemaphore.Release();
        }
    }

    private void ScheduleVisiblePagesRender()
    {
        if (_visibleRenderTimer is null)
        {
            _visibleRenderTimer = DispatcherQueue.CreateTimer();
            _visibleRenderTimer.Interval = TimeSpan.FromMilliseconds(24);
            _visibleRenderTimer.IsRepeating = false;
            _visibleRenderTimer.Tick += (_, _) => _ = RenderVisiblePagesAsync();
        }

        _visibleRenderTimer.Stop();
        _visibleRenderTimer.Start();
    }

    private void MaterializeHost(PageViewHost host)
    {
        if (IsHostMaterialized(host))
        {
            return;
        }

        var pageImage = new Image
        {
            Stretch = Stretch.Fill
        };

        var overlayCanvas = new Canvas
        {
            Background = new SolidColorBrush(Colors.Transparent),
            Width = host.DisplayWidth,
            Height = host.DisplayHeight
        };

        var surfaceGrid = new Grid
        {
            Width = host.DisplayWidth,
            Height = host.DisplayHeight
        };
        surfaceGrid.Children.Add(pageImage);
        surfaceGrid.Children.Add(overlayCanvas);

        overlayCanvas.Tag = host;
        overlayCanvas.PointerPressed += PageOverlayCanvas_PointerPressed;
        overlayCanvas.PointerMoved += PageOverlayCanvas_PointerMoved;
        overlayCanvas.PointerReleased += PageOverlayCanvas_PointerReleased;
        overlayCanvas.RightTapped += PageOverlayCanvas_RightTapped;

        host.SurfaceGrid = surfaceGrid;
        host.PageImage = pageImage;
        host.OverlayCanvas = overlayCanvas;
        host.RenderedRasterWidth = 0;
        host.RenderingRasterWidth = 0;
        host.RenderedRotation = host.Model.RotationDegrees;
        host.IsOverlayRendered = false;
        host.Container.Child = surfaceGrid;
    }

    private void DematerializeHost(PageViewHost host)
    {
        if (!IsHostMaterialized(host))
        {
            return;
        }

        foreach (var annotation in host.Model.Annotations)
        {
            _annotationImageCache.Remove(annotation.Id);
        }

        host.OverlayCanvas.PointerPressed -= PageOverlayCanvas_PointerPressed;
        host.OverlayCanvas.PointerMoved -= PageOverlayCanvas_PointerMoved;
        host.OverlayCanvas.PointerReleased -= PageOverlayCanvas_PointerReleased;
        host.OverlayCanvas.RightTapped -= PageOverlayCanvas_RightTapped;
        host.OverlayCanvas.Tag = null;
        host.PageImage.Source = null;

        host.Container.Child = null;
        host.SurfaceGrid = null!;
        host.PageImage = null!;
        host.OverlayCanvas = null!;
        host.RenderGeneration++;
        host.RenderedRasterWidth = 0;
        host.RenderingRasterWidth = 0;
        host.RenderingRotation = 0;
        host.IsRendering = false;
        host.IsOverlayRendered = false;
    }

    private void TrimMaterializedPages(double currentViewTop, double? pendingViewTop, double viewportHeight)
    {
        double currentY = 0;

        for (var i = 0; i < _pageHosts.Count; i++)
        {
            var host = _pageHosts[i];
            var pageTop = currentY;
            var pageBottom = pageTop + host.DisplayHeight;
            currentY = pageBottom + PageSpacing;

            if (ViewportZoomAnchorCalculator.ShouldKeepMaterialized(
                    pageTop,
                    pageBottom,
                    currentViewTop,
                    pendingViewTop,
                    viewportHeight))
            {
                continue;
            }

            if (!IsHostMaterialized(host) || host.IsRendering)
            {
                continue;
            }

            if (host.PageIndex == _selectedAnnotationPageIndex || ReferenceEquals(_editDragHost, host)
                || (_isDrawing && ReferenceEquals(_drawingHost, host))
                || host.PageIndex == _directTextSelectionPageIndex
                || ReferenceEquals(_directTextSelectionHost, host))
            {
                continue;
            }

            DematerializeHost(host);
        }
    }

    private async Task RenderPageHostAsync(PageViewHost host, CancellationToken token, bool forceRefreshOverlays = false)
    {
        MaterializeHost(host);
        var pageModel = host.Model;

        if (pageModel.IsBlankPage)
        {
            host.PageImage.Source = null;
            host.PageImage.RenderTransform = null;
            if (forceRefreshOverlays || !host.IsOverlayRendered)
            {
                await RenderAnnotationOverlayAsync(host);
            }

            return;
        }

        var rasterScale = Content?.XamlRoot?.RasterizationScale ?? 1.0;
        var targetRasterWidth = RenderScaleHelper.CalculateTargetRasterWidth(host.DisplayWidth, rasterScale);
        var needsImageRender = host.PageImage.Source is null
            || host.RenderedRasterWidth != targetRasterWidth
            || host.RenderedRotation != pageModel.RotationDegrees;

        var isAlreadyRenderingTarget = host.IsRendering
            && host.RenderingRasterWidth == targetRasterWidth
            && host.RenderingRotation == pageModel.RotationDegrees;

        if (needsImageRender && !isAlreadyRenderingTarget)
        {
            var renderGeneration = ++host.RenderGeneration;
            host.IsRendering = true;
            host.RenderingRasterWidth = targetRasterWidth;
            host.RenderingRotation = pageModel.RotationDegrees;
            try
            {
                ImageSource? renderedSource = null;
                var bgra = await _renderService.RenderPageBgraAsync(
                    pageModel.SourceFilePath!,
                    pageModel.SourcePageIndex,
                    targetRasterWidth,
                    token);

                if (token.IsCancellationRequested || host.RenderGeneration != renderGeneration || !IsHostMaterialized(host))
                {
                    return;
                }

                if (bgra is not null)
                {
                    renderedSource = BitmapHelper.FromBgraPixels(bgra.BgraPixels, bgra.Width, bgra.Height);
                }
                else
                {
                    var bytes = await _renderService.RenderPageAsync(
                        pageModel.SourceFilePath!,
                        pageModel.SourcePageIndex,
                        targetRasterWidth,
                        token);

                    if (token.IsCancellationRequested || host.RenderGeneration != renderGeneration || !IsHostMaterialized(host))
                    {
                        return;
                    }

                    renderedSource = await BitmapHelper.FromBytesAsync(bytes);
                }

                if (token.IsCancellationRequested || host.RenderGeneration != renderGeneration || !IsHostMaterialized(host))
                {
                    return;
                }

                host.PageImage.Source = renderedSource;
                host.PageImage.RenderTransformOrigin = new Point(0.5, 0.5);
                host.PageImage.RenderTransform = pageModel.RotationDegrees == 0
                    ? null
                    : new RotateTransform { Angle = pageModel.RotationDegrees };
                host.RenderedRasterWidth = targetRasterWidth;
                host.RenderedRotation = pageModel.RotationDegrees;
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "顯示第 {PageNumber} 頁失敗。", host.PageIndex + 1);
            }
            finally
            {
                if (host.RenderGeneration == renderGeneration)
                {
                    host.IsRendering = false;
                    host.RenderingRasterWidth = 0;
                }
            }
        }

        if (!token.IsCancellationRequested && IsHostMaterialized(host) && (forceRefreshOverlays || !host.IsOverlayRendered))
        {
            await RenderAnnotationOverlayAsync(host);
        }
    }

    private void ScrollToPage(int pageIndex, bool disableAnimation)
    {
        if (pageIndex < 0 || pageIndex >= _pageHosts.Count)
        {
            return;
        }

        var pageHeights = _pageHosts.Select(h => h.DisplayHeight).ToList();
        var targetY = ViewportZoomAnchorCalculator.CalculatePageTop(pageHeights, PageSpacing, pageIndex);
        PageScrollViewer.ChangeView(null, targetY, null, disableAnimation);
    }

    private void BeginRestoreReadingPosition(DocumentTabViewModel doc, bool disableAnimation)
    {
        _pendingReadingPositionDisableAnimation = disableAnimation;
        _pendingReadingPositionDoc = doc;
        _isRestoringReadingPosition = true;
        var version = ++_pendingReadingPositionVersion;
        DispatcherQueue.TryEnqueue(() => TryApplyPendingReadingPosition(version, finalPass: false));
    }

    private void CancelPendingReadingPositionRestore()
    {
        _pendingReadingPositionVersion++;
        _pendingReadingPositionDoc = null;
        _isRestoringReadingPosition = false;
    }

    private void TryApplyPendingReadingPosition(int version, bool finalPass)
    {
        if (version != _pendingReadingPositionVersion)
        {
            return;
        }

        var doc = _pendingReadingPositionDoc;
        if (doc is null || !ReferenceEquals(_viewModel.ActiveDocument, doc))
        {
            return;
        }

        if (_pageHosts.Count == 0 || _pageHosts.Count != doc.Pages.Count)
        {
            return;
        }

        PageScrollViewer.UpdateLayout();
        var viewportWidth = PageScrollViewer.ViewportWidth > 0
            ? PageScrollViewer.ViewportWidth
            : PageViewportHost.ActualWidth;
        var viewportHeight = PageScrollViewer.ViewportHeight > 0
            ? PageScrollViewer.ViewportHeight
            : PageViewportHost.ActualHeight;
        if (viewportWidth <= 0 || viewportHeight <= 0)
        {
            return;
        }

        ApplyReadingPosition(doc, _pendingReadingPositionDisableAnimation, viewportWidth, viewportHeight);

        if (!finalPass)
        {
            DispatcherQueue.TryEnqueue(() => TryApplyPendingReadingPosition(version, finalPass: true));
            return;
        }

        _pendingReadingPositionDoc = null;
        _isRestoringReadingPosition = false;
        CaptureActiveReadingPosition();
    }

    private void ApplyReadingPosition(
        DocumentTabViewModel doc,
        bool disableAnimation,
        double viewportWidth,
        double viewportHeight)
    {
        if (_pageHosts.Count == 0 || _pageHosts.Count != doc.Pages.Count)
        {
            return;
        }

        var pageSizes = _pageHosts.Select(h => (Width: h.DisplayWidth, Height: h.DisplayHeight)).ToList();
        double targetH;
        double targetV;
        if (doc.ScrollAnchorPageIndex >= 0 && doc.ScrollAnchorPageIndex < pageSizes.Count)
        {
            var anchor = new ReadingPosition(
                doc.ScrollAnchorPageIndex,
                Math.Clamp(doc.ScrollAnchorNormalizedX, 0.0, 1.0),
                Math.Clamp(doc.ScrollAnchorNormalizedY, 0.0, 1.0));
            (targetH, targetV) = ViewportZoomAnchorCalculator.CalculateReadingPositionOffsets(
                anchor,
                pageSizes,
                PageSpacing,
                viewportWidth,
                viewportHeight);
        }
        else
        {
            var pageIndex = Math.Clamp(doc.SelectedPageIndex, 0, pageSizes.Count - 1);
            var pageHeights = pageSizes.Select(p => p.Height).ToList();
            targetH = 0;
            targetV = ViewportZoomAnchorCalculator.CalculatePageTop(pageHeights, PageSpacing, pageIndex);
        }

        _pendingScrollTargetOffset = (targetH, targetV);
        _isPendingScrollTargetQueued = true;
        var changed = PageScrollViewer.ChangeView(targetH, targetV, null, disableAnimation);
        if (!changed
            || (Math.Abs(PageScrollViewer.HorizontalOffset - targetH) < 1.0
                && Math.Abs(PageScrollViewer.VerticalOffset - targetV) < 1.0))
        {
            _pendingScrollTargetOffset = null;
        }

        _isPendingScrollTargetQueued = false;
        ScheduleVisiblePagesRender();
    }

    private void CaptureActiveReadingPosition()
    {
        var doc = _viewModel.ActiveDocument;
        if (doc is null
            || _viewModel.IsPageBrowserMode
            || _pageHosts.Count == 0
            || _pageHosts.Count != doc.Pages.Count)
        {
            return;
        }

        var viewportWidth = PageScrollViewer.ViewportWidth > 0
            ? PageScrollViewer.ViewportWidth
            : PageViewportHost.ActualWidth;
        if (viewportWidth <= 0)
        {
            return;
        }

        var pageSizes = _pageHosts.Select(h => (Width: h.DisplayWidth, Height: h.DisplayHeight)).ToList();
        var position = ViewportZoomAnchorCalculator.CaptureReadingPosition(
            pageSizes,
            PageSpacing,
            PageScrollViewer.HorizontalOffset,
            PageScrollViewer.VerticalOffset,
            viewportWidth);
        if (position is { } captured)
        {
            doc.ScrollAnchorPageIndex = captured.PageIndex;
            doc.ScrollAnchorNormalizedX = captured.NormalizedX;
            doc.ScrollAnchorNormalizedY = captured.NormalizedY;
        }
    }

    private void UpdateSelectedPageFromScrollPosition()
    {
        var doc = _viewModel.ActiveDocument;
        if (doc is null || _pageHosts.Count == 0)
        {
            return;
        }

        var pageHeights = _pageHosts.Select(h => h.DisplayHeight).ToList();
        var bestIndex = ViewportZoomAnchorCalculator.FindFocusPageIndex(
            pageHeights,
            PageSpacing,
            PageScrollViewer.VerticalOffset,
            PageScrollViewer.ViewportHeight);

        if (bestIndex >= 0 && doc.SelectedPageIndex != bestIndex)
        {
            _isUpdatingSelectionFromScroll = true;
            try
            {
                doc.SelectedPageIndex = bestIndex;
            }
            finally
            {
                _isUpdatingSelectionFromScroll = false;
            }
        }
    }

    private void PageScrollViewer_ViewChanged(object sender, ScrollViewerViewChangedEventArgs e)
    {
        if (!_isPendingScrollTargetQueued)
        {
            _pendingScrollTargetOffset = null;
        }

        if (!_isRestoringReadingPosition)
        {
            CaptureActiveReadingPosition();
        }

        UpdateSelectedPageFromScrollPosition();
        ScheduleVisiblePagesRender();
    }

    private void PageScrollViewer_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        ScheduleVisiblePagesRender();
        if (_pendingReadingPositionDoc is not null)
        {
            var version = _pendingReadingPositionVersion;
            DispatcherQueue.TryEnqueue(() => TryApplyPendingReadingPosition(version, finalPass: false));
        }
    }

    private void PageViewportHost_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (!_viewModel.IsBrowseMode
            || _viewModel.ActiveDocument is null
            || _editDragMode != AnnotationEditDragMode.None
            || _isDrawing)
        {
            return;
        }

        var point = e.GetCurrentPoint(PageScrollViewer);
        if (!point.Properties.IsLeftButtonPressed)
        {
            return;
        }

        if (!_interactionState.TryEnter(InteractionMode.Panning))
        {
            return;
        }

        _isPanning = true;
        _panStartPoint = point.Position;
        _panStartHorizontalOffset = PageScrollViewer.HorizontalOffset;
        _panStartVerticalOffset = PageScrollViewer.VerticalOffset;
        PageViewportHost.Cursor = NativeCursorHelper.GetPanningCursor();
        PageViewportHost.CapturePointer(e.Pointer);
        e.Handled = true;
    }

    private void PageViewportHost_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_isPanning)
        {
            return;
        }

        var point = e.GetCurrentPoint(PageScrollViewer);
        if (!point.Properties.IsLeftButtonPressed)
        {
            EndPanning(e.Pointer);
            return;
        }

        var dx = point.Position.X - _panStartPoint.X;
        var dy = point.Position.Y - _panStartPoint.Y;
        var targetH = Math.Clamp(_panStartHorizontalOffset - dx, 0.0, PageScrollViewer.ScrollableWidth);
        var targetV = Math.Clamp(_panStartVerticalOffset - dy, 0.0, PageScrollViewer.ScrollableHeight);

        PageScrollViewer.ChangeView(targetH, targetV, null, disableAnimation: true);
        e.Handled = true;
    }

    private void PageViewportHost_PointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (!_isPanning)
        {
            return;
        }

        EndPanning(e.Pointer);
        e.Handled = true;
    }

    private void PageViewportHost_PointerCaptureLost(object sender, PointerRoutedEventArgs e)
    {
        EndPanning();
    }

    private void EndPanning(Microsoft.UI.Xaml.Input.Pointer? pointer = null)
    {
        _isPanning = false;
        _interactionState.Exit(InteractionMode.Panning);
        UpdateViewportCursor();
        if (pointer is not null)
        {
            PageViewportHost.ReleasePointerCapture(pointer);
        }
    }

    private void PageViewportHost_PointerWheelChanged(object sender, PointerRoutedEventArgs e)
    {
        if (_viewModel.ActiveDocument is null)
        {
            return;
        }

        var ctrlState = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control);
        if (!ctrlState.HasFlag(CoreVirtualKeyStates.Down))
        {
            return;
        }

        var point = e.GetCurrentPoint(PageScrollViewer);
        var delta = point.Properties.MouseWheelDelta;
        if (delta == 0)
        {
            return;
        }

        var doc = _viewModel.ActiveDocument;
        var beforeZoom = doc.ZoomFactor;
        _ = TryCaptureZoomAnchor(point.Position);

        if (delta > 0)
        {
            _viewModel.ZoomIn();
        }
        else
        {
            _viewModel.ZoomOut();
        }

        if (Math.Abs(doc.ZoomFactor - beforeZoom) < 0.0001)
        {
            ClearZoomAnchor();
        }

        e.Handled = true;
    }

    private bool TryCaptureZoomAnchor(Point viewportPoint)
    {
        var doc = _viewModel.ActiveDocument;
        if (doc is null || _pageHosts.Count == 0 || _pageHosts.Count != doc.Pages.Count)
        {
            ClearZoomAnchor();
            return false;
        }

        var pageSizes = _pageHosts.Select(h => (h.DisplayWidth, h.DisplayHeight)).ToList();
        var viewportWidth = Math.Max(PageViewportHost.ActualWidth, PageScrollViewer.ViewportWidth);
        var currentH = _pendingScrollTargetOffset?.Horizontal ?? PageScrollViewer.HorizontalOffset;
        var currentV = _pendingScrollTargetOffset?.Vertical ?? PageScrollViewer.VerticalOffset;
        _pendingZoomAnchor = ViewportZoomAnchorCalculator.CaptureAnchor(
            pageSizes,
            PageSpacing,
            doc.SelectedPageIndex,
            currentH,
            currentV,
            viewportWidth,
            viewportPoint.X,
            viewportPoint.Y);
        return _pendingZoomAnchor.HasValue;
    }

    private void PageBrowserItemsWrapGrid_Loaded(object sender, RoutedEventArgs e)
    {
        ApplyPageBrowserZoom(scheduleThumbnailRefresh: false);
    }

    private void PageBrowserPanel_PointerWheelChanged(object sender, PointerRoutedEventArgs e)
    {
        if (!_viewModel.IsPageBrowserMode || _viewModel.ActiveDocument is null)
        {
            return;
        }

        var ctrlState = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control);
        if (!ctrlState.HasFlag(CoreVirtualKeyStates.Down))
        {
            return;
        }

        var point = e.GetCurrentPoint(PageBrowserPanel);
        if (point.Timestamp == _lastPageBrowserWheelTimestamp)
        {
            e.Handled = true;
            return;
        }

        var delta = point.Properties.MouseWheelDelta;
        if (delta == 0)
        {
            return;
        }

        _lastPageBrowserWheelTimestamp = point.Timestamp;
        if (delta > 0)
        {
            _viewModel.ZoomIn();
        }
        else
        {
            _viewModel.ZoomOut();
        }

        e.Handled = true;
    }

    private void ApplyPageBrowserZoom(bool scheduleThumbnailRefresh)
    {
        if (PageBrowserGridView.ItemsPanelRoot is ItemsWrapGrid itemsWrapGrid)
        {
            var (itemWidth, itemHeight) = PageBrowserZoomHelper.CalculateItemSize(_viewModel.PageBrowserZoomFactor);
            itemsWrapGrid.ItemWidth = itemWidth;
            itemsWrapGrid.ItemHeight = itemHeight;
        }

        if (scheduleThumbnailRefresh && _viewModel.IsPageBrowserMode && _viewModel.ActiveDocument is not null)
        {
            ScheduleZoomedThumbnailRender();
        }
    }

    private void ScheduleZoomedThumbnailRender()
    {
        if (_thumbnailZoomRenderTimer is null)
        {
            _thumbnailZoomRenderTimer = DispatcherQueue.CreateTimer();
            _thumbnailZoomRenderTimer.Interval = TimeSpan.FromMilliseconds(120);
            _thumbnailZoomRenderTimer.IsRepeating = false;
            _thumbnailZoomRenderTimer.Tick += (_, _) => _ = RenderAllThumbnailsAsync();
        }

        _thumbnailZoomRenderTimer.Stop();
        _thumbnailZoomRenderTimer.Start();
    }

    private async Task RenderAllThumbnailsAsync()
    {
        _thumbnailRenderCts?.Cancel();
        _thumbnailRenderCts?.Dispose();
        _thumbnailRenderCts = new CancellationTokenSource();
        var token = _thumbnailRenderCts.Token;

        var doc = _viewModel.ActiveDocument;
        if (doc is null || (!_viewModel.IsSidebarOpen && !_viewModel.IsPageBrowserMode))
        {
            return;
        }

        var rasterScale = Content?.XamlRoot?.RasterizationScale ?? 1.0;
        var targetThumbnailWidth = _viewModel.IsPageBrowserMode
            ? PageBrowserZoomHelper.CalculateThumbnailRasterWidth(_viewModel.PageBrowserZoomFactor, rasterScale)
            : PageBrowserZoomHelper.MinThumbnailRasterWidth;

        var pagesSnapshot = doc.Pages.ToList();
        var renderOrder = RenderScaleHelper.BuildOutwardPageOrder(pagesSnapshot.Count, doc.SelectedPageIndex);
        foreach (var index in renderOrder)
        {
            var pageVm = pagesSnapshot[index];
            if (token.IsCancellationRequested)
            {
                return;
            }

            if (pageVm.Model.IsBlankPage
                || (pageVm.ThumbnailImage is not null && pageVm.RenderedThumbnailWidth >= targetThumbnailWidth))
            {
                continue;
            }

            try
            {
                ImageSource? thumbSource = null;
                var bgra = await _renderService.RenderPageBgraAsync(
                    pageVm.Model.SourceFilePath!,
                    pageVm.Model.SourcePageIndex,
                    targetThumbnailWidth,
                    token);

                if (token.IsCancellationRequested)
                {
                    return;
                }

                if (bgra is not null)
                {
                    thumbSource = BitmapHelper.FromBgraPixels(bgra.BgraPixels, bgra.Width, bgra.Height);
                }
                else
                {
                    var bytes = await _renderService.RenderPageAsync(
                        pageVm.Model.SourceFilePath!,
                        pageVm.Model.SourcePageIndex,
                        targetThumbnailWidth,
                        token);

                    if (token.IsCancellationRequested)
                    {
                        return;
                    }

                    thumbSource = await BitmapHelper.FromBytesAsync(bytes);
                }

                pageVm.ThumbnailImage = thumbSource;
                pageVm.RenderedThumbnailWidth = targetThumbnailWidth;
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "渲染縮圖失敗。");
            }
        }
    }
}
