using Com.Mark.SimplePdfEditor.Helpers;
using Com.Mark.SimplePdfEditor.Models;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;

namespace Com.Mark.SimplePdfEditor.Views;

public sealed partial class MainWindow : Window
{
    private const long DoubleClickThresholdMs = 420;
    private const double DoubleClickMaxDistance = 6.0;

    private int _directTextSelectionPageIndex = -1;
    private int _directTextSelectionSourcePageIndex = -1;
    private int _directTextSelectionRotation;
    private PdfVisualTextLayout? _directTextSelectionLayout;
    private int _directTextSelectionAnchor = -1;
    private int _directTextSelectionFocus = -1;
    private IReadOnlyList<NormalizedRect> _directTextSelectionRects = [];
    private string _directSelectedText = string.Empty;
    private bool _isDraggingDirectTextSelection;
    private bool _directTextSelectionDragMoved;
    private Point _directTextSelectionDragStartPoint;
    private Point _directTextSelectionDragLatestPoint;
    private PageViewHost? _directTextSelectionHost;
    private readonly List<Rectangle> _directTextSelectionOverlayRects = [];
    private CancellationTokenSource? _directTextLoadCts;
    private long _lastTextClickTimestampMs;
    private int _lastTextClickPageIndex = -1;
    private Point _lastTextClickPoint;

    private bool HasDirectTextSelection =>
        !string.IsNullOrEmpty(_directSelectedText) && _directTextSelectionPageIndex >= 0;

    private void SelectSelectTextTool_Click(object sender, RoutedEventArgs e) =>
        SelectToolFromToolbar(EditorToolMode.SelectText);

    private void CopySelectedText_Click(object sender, RoutedEventArgs e) =>
        CopyDirectSelectedText();

    private void UpdateViewportCursor()
    {
        if (_isPanning)
        {
            PageViewportHost.Cursor = NativeCursorHelper.GetPanningCursor();
            return;
        }

        if (_viewModel.IsSelectTextMode
            && _viewModel.HasActiveDocument
            && !_viewModel.IsPageBrowserMode)
        {
            PageViewportHost.Cursor = NativeCursorHelper.GetIBeamCursor();
            return;
        }

        PageViewportHost.Cursor = null;
    }

    private void UpdateTextSelectionMenuState()
    {
        MenuCopySelectedTextItem.IsEnabled = _viewModel.HasActiveDocument && HasDirectTextSelection;
    }

    private async Task BeginDirectTextSelectionAsync(
        PageViewHost host,
        Canvas canvas,
        Point position,
        Microsoft.UI.Xaml.Input.Pointer pointer)
    {
        ClearAnnotationSelection();

        if (_viewModel.ActiveDocument is not null && _viewModel.ActiveDocument.SelectedPageIndex != host.PageIndex)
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

        if (host.Model.IsBlankPage || host.DisplayWidth <= 0 || host.DisplayHeight <= 0)
        {
            ClearDirectTextSelection();
            return;
        }

        var nowMs = Environment.TickCount64;
        var isDoubleClick = _lastTextClickPageIndex == host.PageIndex
            && (nowMs - _lastTextClickTimestampMs) <= DoubleClickThresholdMs
            && Math.Abs(position.X - _lastTextClickPoint.X) <= DoubleClickMaxDistance
            && Math.Abs(position.Y - _lastTextClickPoint.Y) <= DoubleClickMaxDistance;
        _lastTextClickTimestampMs = nowMs;
        _lastTextClickPageIndex = host.PageIndex;
        _lastTextClickPoint = position;

        if (!_interactionState.TryEnter(InteractionMode.SelectingText))
        {
            return;
        }

        if (_directTextSelectionPageIndex != host.PageIndex)
        {
            ClearDirectTextSelection();
        }
        else
        {
            RemoveDirectTextSelectionVisuals(host);
            _directTextSelectionRects = [];
            _directSelectedText = string.Empty;
            UpdateTextSelectionMenuState();
        }

        _isDraggingDirectTextSelection = true;
        _directTextSelectionDragMoved = false;
        _directTextSelectionDragStartPoint = position;
        _directTextSelectionDragLatestPoint = position;
        _directTextSelectionHost = host;
        _directTextSelectionAnchor = -1;
        _directTextSelectionFocus = -1;
        canvas.CapturePointer(pointer);

        var layout = await EnsureVisualTextLayoutLoadedAsync(host);
        if (layout is null || layout.CharacterCount == 0)
        {
            if (_isDraggingDirectTextSelection && ReferenceEquals(_directTextSelectionHost, host))
            {
                EndDirectTextSelection(host, canvas, pointer);
            }

            return;
        }

        var normX = Math.Clamp(position.X / host.DisplayWidth, 0.0, 1.0);
        var normY = Math.Clamp(position.Y / host.DisplayHeight, 0.0, 1.0);
        var hitIndex = PdfTextSelectionHelper.FindCharIndexAtPoint(
            layout,
            normX,
            normY,
            maxDistance: 0.06);

        if (isDoubleClick && hitIndex >= 0)
        {
            var (wordStart, wordEnd) = PdfTextSelectionHelper.ExpandToWordRange(layout, hitIndex);
            _isDraggingDirectTextSelection = false;
            _directTextSelectionHost = null;
            _interactionState.Exit(InteractionMode.SelectingText);
            canvas.ReleasePointerCapture(pointer);
            ApplyDirectTextSelectionRange(host, layout, wordStart, wordEnd);
            return;
        }

        if (!_isDraggingDirectTextSelection || !ReferenceEquals(_directTextSelectionHost, host))
        {
            return;
        }

        _directTextSelectionPageIndex = host.PageIndex;
        _directTextSelectionSourcePageIndex = host.Model.SourcePageIndex;
        _directTextSelectionRotation = host.Model.RotationDegrees;
        _directTextSelectionLayout = layout;
        _directTextSelectionAnchor = hitIndex;
        _directTextSelectionFocus = hitIndex;

        if (_directTextSelectionDragMoved)
        {
            UpdateDirectTextSelectionToPoint(host, _directTextSelectionDragLatestPoint);
        }
    }

    private void UpdateDirectTextSelectionMove(PageViewHost host, Point position)
    {
        if (!_isDraggingDirectTextSelection || !ReferenceEquals(_directTextSelectionHost, host))
        {
            return;
        }

        _directTextSelectionDragLatestPoint = position;
        if (!_directTextSelectionDragMoved
            && Math.Abs(position.X - _directTextSelectionDragStartPoint.X) < 3.0
            && Math.Abs(position.Y - _directTextSelectionDragStartPoint.Y) < 3.0)
        {
            return;
        }

        _directTextSelectionDragMoved = true;
        UpdateDirectTextSelectionToPoint(host, position);
    }

    private void UpdateDirectTextSelectionToPoint(PageViewHost host, Point position)
    {
        if (_directTextSelectionLayout is null
            || _directTextSelectionPageIndex != host.PageIndex
            || host.DisplayWidth <= 0
            || host.DisplayHeight <= 0)
        {
            return;
        }

        if (_directTextSelectionAnchor < 0)
        {
            var startNormX = Math.Clamp(_directTextSelectionDragStartPoint.X / host.DisplayWidth, 0.0, 1.0);
            var startNormY = Math.Clamp(_directTextSelectionDragStartPoint.Y / host.DisplayHeight, 0.0, 1.0);
            _directTextSelectionAnchor = PdfTextSelectionHelper.FindCharIndexAtPoint(
                _directTextSelectionLayout,
                startNormX,
                startNormY,
                maxDistance: double.MaxValue);
        }

        var normX = Math.Clamp(position.X / host.DisplayWidth, 0.0, 1.0);
        var normY = Math.Clamp(position.Y / host.DisplayHeight, 0.0, 1.0);
        var focusIndex = PdfTextSelectionHelper.FindCharIndexAtPoint(
            _directTextSelectionLayout,
            normX,
            normY,
            maxDistance: double.MaxValue);

        if (_directTextSelectionAnchor < 0 || focusIndex < 0)
        {
            return;
        }

        if (focusIndex == _directTextSelectionFocus && _directTextSelectionRects.Count > 0)
        {
            return;
        }

        _directTextSelectionFocus = focusIndex;
        _directTextSelectionRects = PdfTextSelectionHelper.BuildSelectionRects(
            _directTextSelectionLayout,
            _directTextSelectionAnchor,
            _directTextSelectionFocus);
        RefreshDirectTextSelectionVisuals(host);
    }

    private void EndDirectTextSelection(
        PageViewHost host,
        Canvas canvas,
        Microsoft.UI.Xaml.Input.Pointer? pointer)
    {
        var hadDrag = _directTextSelectionDragMoved;
        _isDraggingDirectTextSelection = false;
        _directTextSelectionDragMoved = false;
        _directTextSelectionHost = null;
        _interactionState.Exit(InteractionMode.SelectingText);
        if (pointer is not null)
        {
            canvas.ReleasePointerCapture(pointer);
        }

        if (hadDrag
            && _directTextSelectionLayout is not null
            && _directTextSelectionPageIndex == host.PageIndex
            && _directTextSelectionAnchor >= 0
            && _directTextSelectionFocus >= 0)
        {
            ApplyDirectTextSelectionRange(
                host,
                _directTextSelectionLayout,
                _directTextSelectionAnchor,
                _directTextSelectionFocus);
            return;
        }

        ClearDirectTextSelection();
    }

    private void ApplyDirectTextSelectionRange(
        PageViewHost host,
        PdfVisualTextLayout layout,
        int anchorIndex,
        int focusIndex)
    {
        if (anchorIndex < 0 || focusIndex < 0 || layout.CharacterCount == 0)
        {
            ClearDirectTextSelection();
            return;
        }

        var selectedText = PdfTextSelectionHelper.ExtractSelectedText(layout, anchorIndex, focusIndex);
        if (string.IsNullOrEmpty(selectedText))
        {
            ClearDirectTextSelection();
            return;
        }

        _directTextSelectionPageIndex = host.PageIndex;
        _directTextSelectionSourcePageIndex = host.Model.SourcePageIndex;
        _directTextSelectionRotation = host.Model.RotationDegrees;
        _directTextSelectionLayout = layout;
        _directTextSelectionAnchor = anchorIndex;
        _directTextSelectionFocus = focusIndex;
        _directSelectedText = selectedText;
        _directTextSelectionRects = PdfTextSelectionHelper.BuildSelectionRects(
            layout,
            anchorIndex,
            focusIndex);

        RefreshDirectTextSelectionVisuals(host);
        UpdateTextSelectionMenuState();
        _viewModel.StatusMessage = _resourceService.Format("StatusTextSelectedFormat", selectedText.Length);
    }

    private async Task SelectAllTextOnCurrentPageAsync()
    {
        var doc = _viewModel.ActiveDocument;
        if (doc is null || doc.SelectedPageIndex < 0 || doc.SelectedPageIndex >= _pageHosts.Count)
        {
            return;
        }

        var host = _pageHosts[doc.SelectedPageIndex];
        if (host.Model.IsBlankPage)
        {
            _viewModel.ShowInfo(_resourceService.GetString("InfoNoPageText"));
            return;
        }

        var layout = await EnsureVisualTextLayoutLoadedAsync(host);
        if (layout is null)
        {
            _viewModel.ShowInfo(_resourceService.GetString("InfoNoPageText"));
            return;
        }

        var fullRange = PdfTextSelectionHelper.GetFullPageRange(layout);
        if (fullRange is null)
        {
            _viewModel.ShowInfo(_resourceService.GetString("InfoNoPageText"));
            return;
        }

        ApplyDirectTextSelectionRange(host, layout, fullRange.Value.StartIndex, fullRange.Value.EndIndex);
    }

    private bool CopyDirectSelectedText()
    {
        if (!HasDirectTextSelection)
        {
            return false;
        }

        try
        {
            var dataPackage = new DataPackage();
            dataPackage.SetText(_directSelectedText);
            Clipboard.SetContent(dataPackage);
            _viewModel.ShowInfo(_resourceService.GetString("StatusCopiedSelectedText"));
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "複製選取文字失敗。");
            _viewModel.ShowError(_resourceService.GetString("ErrorCopyTextFailed"));
            return false;
        }
    }

    private void ClearDirectTextSelection()
    {
        _directTextLoadCts?.Cancel();
        _directTextLoadCts?.Dispose();
        _directTextLoadCts = null;

        var prevPageIndex = _directTextSelectionPageIndex;

        _isDraggingDirectTextSelection = false;
        _directTextSelectionDragMoved = false;
        _directTextSelectionHost = null;
        _interactionState.Exit(InteractionMode.SelectingText);

        _directTextSelectionPageIndex = -1;
        _directTextSelectionSourcePageIndex = -1;
        _directTextSelectionRotation = 0;
        _directTextSelectionLayout = null;
        _directTextSelectionAnchor = -1;
        _directTextSelectionFocus = -1;
        _directTextSelectionRects = [];
        _directSelectedText = string.Empty;

        if (prevPageIndex >= 0 && prevPageIndex < _pageHosts.Count)
        {
            RemoveDirectTextSelectionVisuals(_pageHosts[prevPageIndex]);
        }
        else
        {
            _directTextSelectionOverlayRects.Clear();
        }

        UpdateTextSelectionMenuState();
    }

    private void DrawDirectTextSelectionHighlights(
        Canvas canvas,
        int pageIndex,
        double canvasWidth,
        double canvasHeight)
    {
        if (pageIndex != _directTextSelectionPageIndex || _directTextSelectionRects.Count == 0)
        {
            return;
        }

        _directTextSelectionOverlayRects.Clear();
        var selectionBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(64, 0, 120, 215));
        foreach (var rect in _directTextSelectionRects)
        {
            var highlight = new Rectangle
            {
                Width = Math.Max(2.0, rect.Width * canvasWidth),
                Height = Math.Max(2.0, rect.Height * canvasHeight),
                Fill = selectionBrush,
                RadiusX = 1,
                RadiusY = 1,
                IsHitTestVisible = false
            };
            Canvas.SetLeft(highlight, rect.X * canvasWidth);
            Canvas.SetTop(highlight, rect.Y * canvasHeight);
            canvas.Children.Add(highlight);
            _directTextSelectionOverlayRects.Add(highlight);
        }
    }

    private void RefreshDirectTextSelectionVisuals(PageViewHost host)
    {
        if (!IsHostMaterialized(host))
        {
            return;
        }

        RemoveDirectTextSelectionVisuals(host);
        DrawDirectTextSelectionHighlights(host.OverlayCanvas, host.PageIndex, host.DisplayWidth, host.DisplayHeight);
    }

    private void RemoveDirectTextSelectionVisuals(PageViewHost host)
    {
        if (IsHostMaterialized(host))
        {
            foreach (var rect in _directTextSelectionOverlayRects)
            {
                host.OverlayCanvas.Children.Remove(rect);
            }
        }

        _directTextSelectionOverlayRects.Clear();
    }

    private async Task<PdfVisualTextLayout?> EnsureVisualTextLayoutLoadedAsync(PageViewHost host)
    {
        if (_directTextSelectionLayout is not null
            && _directTextSelectionPageIndex == host.PageIndex
            && _directTextSelectionSourcePageIndex == host.Model.SourcePageIndex
            && _directTextSelectionRotation == host.Model.RotationDegrees)
        {
            return _directTextSelectionLayout;
        }

        _directTextLoadCts?.Cancel();
        _directTextLoadCts?.Dispose();
        _directTextLoadCts = new CancellationTokenSource();
        var token = _directTextLoadCts.Token;
        var doc = _viewModel.ActiveDocument;

        try
        {
            var textPage = await _pdfTextService.GetTextPageAsync(host.Model, token);
            if (token.IsCancellationRequested || !ReferenceEquals(_viewModel.ActiveDocument, doc) || textPage is null)
            {
                return null;
            }

            return PdfTextSelectionHelper.BuildVisualLayout(textPage, host.Model.RotationDegrees);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "載入第 {PageNumber} 頁文字層失敗。", host.PageIndex + 1);
            return null;
        }
    }

    private void PageOverlayCanvas_RightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        if (sender is not Canvas { Tag: PageViewHost host } canvas)
        {
            return;
        }

        if (!_viewModel.IsSelectTextMode && !(HasDirectTextSelection && _directTextSelectionPageIndex == host.PageIndex))
        {
            return;
        }

        e.Handled = true;
        var flyout = new MenuFlyout();

        var copyItem = new MenuFlyoutItem
        {
            Text = _resourceService.GetString("TextSelectionMenuCopy"),
            Icon = new SymbolIcon(Symbol.Copy),
            IsEnabled = HasDirectTextSelection
        };
        copyItem.Click += (_, _) => CopyDirectSelectedText();
        flyout.Items.Add(copyItem);

        var selectAllItem = new MenuFlyoutItem
        {
            Text = _resourceService.GetString("TextSelectionMenuSelectAll"),
            Icon = new SymbolIcon(Symbol.SelectAll),
            IsEnabled = !host.Model.IsBlankPage
        };
        selectAllItem.Click += async (_, _) =>
        {
            if (_viewModel.ActiveDocument is not null)
            {
                _viewModel.ActiveDocument.SelectedPageIndex = host.PageIndex;
            }

            await SelectAllTextOnCurrentPageAsync();
        };
        flyout.Items.Add(selectAllItem);

        if (HasDirectTextSelection)
        {
            flyout.Items.Add(new MenuFlyoutSeparator());
            var clearItem = new MenuFlyoutItem
            {
                Text = _resourceService.GetString("TextSelectionMenuClear"),
                Icon = new SymbolIcon(Symbol.ClearSelection)
            };
            clearItem.Click += (_, _) => ClearDirectTextSelection();
            flyout.Items.Add(clearItem);
        }

        flyout.ShowAt(canvas, new FlyoutShowOptions
        {
            Position = e.GetPosition(canvas)
        });
    }
}
