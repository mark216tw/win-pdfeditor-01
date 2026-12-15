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
    private const double PageSpacing = 4.0;
    private const double PageDisplayScale = 1.25;
    private const double MinEditableWidth = 18.0;
    private const double MinEditableHeight = 16.0;
    private const double ResizeHandleSize = 9.0;

    private static readonly double[] FontSizeOptions = [10, 12, 14, 18, 24, 32, 48, 64, 72];
    private static readonly double[] StrokeThicknessOptions = [1.5, 2.5, 4.0, 6.0, 8.0, 10.0];

    private enum AnnotationEditDragMode
    {
        None,
        Move,
        ResizeTopLeft,
        ResizeTopRight,
        ResizeBottomLeft,
        ResizeBottomRight
    }

    private sealed class PageViewHost
    {
        public required int PageIndex { get; set; }
        public required PdfPageModel Model { get; set; }
        public required Border Container { get; init; }
        public Grid SurfaceGrid { get; set; } = null!;
        public Image PageImage { get; set; } = null!;
        public Canvas OverlayCanvas { get; set; } = null!;
        public double DisplayWidth { get; set; }
        public double DisplayHeight { get; set; }
        public uint RenderedRasterWidth { get; set; }
        public int RenderedRotation { get; set; }
        public uint RenderingRasterWidth { get; set; }
        public int RenderingRotation { get; set; }
        public bool IsRendering { get; set; }
        public bool IsOverlayRendered { get; set; }
    }

    private readonly MainViewModel _viewModel;
    private readonly IPdfRenderService _renderService;
    private readonly IPageMosaicService _pageMosaicService;
    private readonly IPdfTextService _pdfTextService;
    private readonly IResourceService _resourceService;
    private readonly ILogger<MainWindow> _logger;
    private readonly AppWindow _appWindow;
    private readonly List<string> _queuedStartupFiles = [];
    private readonly List<PageViewHost> _pageHosts = [];
    private List<string> _pageJumpItems = [];

    private CancellationTokenSource? _pageRenderCts;
    private CancellationTokenSource? _thumbnailRenderCts;
    private CancellationTokenSource? _searchCts;
    private DocumentTabViewModel? _subscribedDocument;
    private bool _isUpdatingTabSelection;
    private bool _isUpdatingThumbnailSelection;
    private bool _isUpdatingPageBrowserSelection;
    private bool _isUpdatingSelectionFromScroll;
    private bool _isUpdatingSelectionFromThumbnail;
    private bool _isInitializingStyleBar;
    private bool _allowCloseWithoutPrompt;

    // 搜尋狀態
    private List<PdfSearchMatch> _searchMatches = [];
    private int _activeSearchMatchIndex = -1;
    private HashSet<int> _highlightedSearchPages = [];
    private bool _isUpdatingSearchText;

    // 縮圖拖曳排序狀態
    private List<PdfPageModel>? _dragReorderPreviousPages;
    private int _dragReorderPreviousSelectedIndex = -1;
    private Guid? _dragReorderSelectedModelId;

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    // 拖曳繪製（畫筆／矩形／橢圓／螢光筆／白色遮罩／馬賽克）狀態
    private bool _isDrawing;
    private bool _isMosaicGenerating;
    private PageViewHost? _drawingHost;
    private Point _dragStartPoint;
    private Polyline? _activeInkPreview;
    private Shape? _activeShapePreview;
    private readonly List<NormalizedPoint> _activeInkPoints = [];

    // 瀏覽模式按住滑鼠左鍵拖曳平移狀態
    private bool _isPanning;
    private Point _panStartPoint;
    private double _panStartHorizontalOffset;
    private double _panStartVerticalOffset;

    // 標註選取與再編輯（移動／縮放）狀態
    private int _selectedAnnotationPageIndex = -1;
    private Guid? _selectedAnnotationId;
    private AnnotationEditDragMode _editDragMode = AnnotationEditDragMode.None;
    private PageViewHost? _editDragHost;
    private PageAnnotation? _editDragAnnotation;
    private FrameworkElement? _editDragElement;
    private TextBlock? _editDragTextElement;
    private Rectangle? _editSelectionFrame;
    private Point _editDragStartPointer;
    private double _editOrigLeft;
    private double _editOrigTop;
    private double _editOrigWidth;
    private double _editOrigHeight;
    private double _editOrigFontSize;
    private double _editCurrentLeft;
    private double _editCurrentTop;
    private double _editCurrentWidth;
    private double _editCurrentHeight;
    private double _editCurrentFontSize;
    private bool _editDragMoved;
    private bool _editDragHadAdorner;
    private readonly List<(AnnotationEditDragMode Mode, Border Handle)> _selectionHandles = [];
    private readonly Dictionary<Guid, BitmapImage> _annotationImageCache = [];

    // Ctrl+滾輪以指標為中心縮放狀態
    private bool _hasPendingZoomAnchor;
    private int _zoomAnchorPageIndex = -1;
    private double _zoomAnchorNormX = 0.5;
    private double _zoomAnchorNormY = 0.5;
    private Point _zoomAnchorViewportPoint;
    private int _pendingFitWidthPageIndex = -1;

    public MainWindow(
        MainViewModel viewModel,
        IPdfRenderService renderService,
        IPageMosaicService pageMosaicService,
        IPdfTextService pdfTextService,
        IResourceService resourceService,
        ILogger<MainWindow> logger)
    {
        InitializeComponent();

        _viewModel = viewModel;
        _renderService = renderService;
        _pageMosaicService = pageMosaicService;
        _pdfTextService = pdfTextService;
        _resourceService = resourceService;
        _logger = logger;

        Title = _resourceService.GetString("AppTitle");
        _appWindow = WindowStateHelper.GetAppWindow(this);
        WindowStateHelper.ConfigureWindowIcon(_appWindow);
        _appWindow.Closing += AppWindow_Closing;
        NativeCursorHelper.Attach(WindowNative.GetWindowHandle(this));

        _viewModel.PropertyChanged += ViewModel_PropertyChanged;
        _viewModel.Documents.CollectionChanged += (_, _) => SyncDocumentTabs();
        _viewModel.RecentFiles.CollectionChanged += (_, _) => RefreshRecentFilesUi();
        Activated += (_, args) =>
        {
            if (args.WindowActivationState == WindowActivationState.Deactivated)
            {
                _isPanning = false;
                NativeCursorHelper.Reset();
            }
            else
            {
                NativeCursorHelper.Attach(WindowNative.GetWindowHandle(this));
            }
        };

        InitializeAnnotationStyleBar();
        _ = InitializeWindowAsync();
    }

    public void QueueStartupFiles(IEnumerable<string> filePaths)
    {
        _queuedStartupFiles.AddRange(filePaths);
    }

    public void OpenExternalFiles(IReadOnlyList<string> filePaths)
    {
        BringToFront();
        _ = OpenExternalFilesAsync(filePaths);
    }

    public void BringToFront()
    {
        try
        {
            if (_appWindow.Presenter is OverlappedPresenter presenter
                && presenter.State == OverlappedPresenterState.Minimized)
            {
                presenter.Restore();
            }

            Activate();
            SetForegroundWindow(WindowNative.GetWindowHandle(this));
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "將主視窗帶到前景失敗。");
        }
    }

    private async Task OpenExternalFilesAsync(IReadOnlyList<string> filePaths)
    {
        foreach (var filePath in filePaths)
        {
            if (!string.IsNullOrWhiteSpace(filePath) && File.Exists(filePath))
            {
                await _viewModel.OpenDocumentAsync(filePath);
            }
        }

        if (filePaths.Count == 0 || _viewModel.ActiveDocument is null)
        {
            BringToFront();
        }
    }

    private static bool IsEditableAnnotation(AnnotationKind kind) =>
        kind is AnnotationKind.Text
            or AnnotationKind.Whiteout
            or AnnotationKind.Rectangle
            or AnnotationKind.Ellipse
            or AnnotationKind.Mosaic
            or AnnotationKind.Image
            or AnnotationKind.Highlight;

    private void InitializeAnnotationStyleBar()
    {
        _isInitializingStyleBar = true;
        try
        {
            ColorPaletteGrid.Children.Clear();
            ColorPaletteGrid.ColumnDefinitions.Clear();
            ColorPaletteGrid.RowDefinitions.Clear();
            const int colorColumns = 4;
            var colorRows = (ColorPalette.All.Count + colorColumns - 1) / colorColumns;
            for (var i = 0; i < colorColumns; i++)
            {
                ColorPaletteGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            }

            for (var i = 0; i < colorRows; i++)
            {
                ColorPaletteGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            }

            for (var i = 0; i < ColorPalette.All.Count; i++)
            {
                var paletteColor = ColorPalette.All[i];
                var capturedHex = paletteColor.Hex;
                var colorName = _resourceService.GetString(paletteColor.NameResourceKey);
                var swatch = new Button
                {
                    Style = (Style)Application.Current.Resources["ColorSwatchButtonStyle"],
                    Background = new SolidColorBrush(ColorHexHelper.ToUiColor(capturedHex)),
                    BorderThickness = new Thickness(1),
                    Tag = capturedHex
                };
                AutomationProperties.SetName(swatch, _resourceService.Format("ColorSwatchAutomationFormat", colorName));
                ToolTipService.SetToolTip(swatch, colorName);
                Grid.SetColumn(swatch, i % colorColumns);
                Grid.SetRow(swatch, i / colorColumns);
                swatch.Click += async (_, _) =>
                {
                    _viewModel.SelectedColorHex = capturedHex;
                    UpdateColorPickerVisual();
                    ColorPickerFlyout.Hide();
                    await ApplyStyleChangeToSelectedAnnotationAsync(a => a.ColorHex = capturedHex);
                };
                ColorPaletteGrid.Children.Add(swatch);
            }

            FontSizeComboBox.ItemsSource = FontSizeOptions;
            FontSizeComboBox.SelectedItem = _viewModel.SelectedFontSize;

            StrokeThicknessComboBox.ItemsSource = StrokeThicknessOptions;
            StrokeThicknessComboBox.SelectedItem = _viewModel.SelectedStrokeThickness;

            BoldToggleButton.IsChecked = _viewModel.SelectedIsBold;

            UpdateColorPickerVisual();
        }
        finally
        {
            _isInitializingStyleBar = false;
        }
    }

    private void UpdateColorPickerVisual()
    {
        CurrentColorSwatch.Background = new SolidColorBrush(ColorHexHelper.ToUiColor(_viewModel.SelectedColorHex));

        var paletteColor = ColorPalette.Find(_viewModel.SelectedColorHex);
        var colorName = paletteColor is null
            ? _viewModel.SelectedColorHex
            : _resourceService.GetString(paletteColor.NameResourceKey);
        var automationText = _resourceService.Format("ColorPickerAutomationFormat", colorName);
        AutomationProperties.SetName(ColorPickerButton, automationText);
        ToolTipService.SetToolTip(ColorPickerButton, automationText);

        var accentBrush = (Brush)Application.Current.Resources["AppTextPrimaryBrush"];
        var normalBorder = (Brush)Application.Current.Resources["AppBorderBrush"];
        foreach (var child in ColorPaletteGrid.Children.OfType<Button>())
        {
            var isSelected = string.Equals(child.Tag as string, _viewModel.SelectedColorHex, StringComparison.OrdinalIgnoreCase);
            child.BorderBrush = isSelected ? accentBrush : normalBorder;
            child.BorderThickness = isSelected ? new Thickness(3) : new Thickness(1);
        }
    }

    private async Task InitializeWindowAsync()
    {
        try
        {
            await _viewModel.InitializeAsync();
            WindowStateHelper.RestoreWindowState(_appWindow, _viewModel.Settings);
            ApplyAppearance(_viewModel.Settings.ColorTheme, _viewModel.Settings.ThemeMode);
            ApplySidebarVisibility();
            RefreshRecentFilesUi();
            UpdateUiState();

            if (_queuedStartupFiles.Count > 0)
            {
                var filesToOpen = _queuedStartupFiles.ToList();
                _queuedStartupFiles.Clear();
                foreach (var filePath in filesToOpen)
                {
                    await _viewModel.OpenDocumentAsync(filePath);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "初始化主視窗狀態失敗。");
        }
    }

    private async void AppWindow_Closing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (_allowCloseWithoutPrompt)
        {
            return;
        }

        WindowStateHelper.CaptureWindowState(_appWindow, _viewModel.Settings);

        if (!_viewModel.HasAnyUnsavedDocuments)
        {
            await _viewModel.SaveSettingsAsync();
            return;
        }

        args.Cancel = true;

        var dirtyDocs = _viewModel.Documents.Where(d => d.IsDirty).ToList();
        foreach (var doc in dirtyDocs)
        {
            var canProceed = await ConfirmUnsavedChangesAsync(doc);
            if (!canProceed)
            {
                return;
            }
        }

        await _viewModel.SaveSettingsAsync();
        _allowCloseWithoutPrompt = true;
        Close();
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(MainViewModel.ActiveDocument):
                _isPanning = false;
                NativeCursorHelper.Reset();
                ResetSearchState();
                ClearAnnotationSelection(renderPrevious: false);
                AttachActiveDocument(_viewModel.ActiveDocument);
                SyncDocumentTabs();
                UpdateUiState();
                _ = RebuildPageHostsAsync(scrollToSelectedPage: true, renderThumbnailsAfter: true);
                ApplyDocumentViewMode();
                break;

            case nameof(MainViewModel.IsSidebarOpen):
                ApplySidebarVisibility();
                break;

            case nameof(MainViewModel.ViewMode):
                ApplyDocumentViewMode();
                break;

            case nameof(MainViewModel.IsBusy):
                LoadingOverlay.Visibility = _viewModel.IsBusy ? Visibility.Visible : Visibility.Collapsed;
                break;

            case nameof(MainViewModel.StatusMessage):
                StatusMessageText.Text = _viewModel.StatusMessage;
                break;

            case nameof(MainViewModel.SelectedToolMode):
                _isPanning = false;
                NativeCursorHelper.Reset();
                if (!_viewModel.IsBrowseMode)
                {
                    ClearAnnotationSelection();
                }

                UpdateToolToggleState();
                break;

            case nameof(MainViewModel.IsInfoBarOpen):
            case nameof(MainViewModel.InfoBarMessage):
            case nameof(MainViewModel.IsInfoBarError):
                StatusInfoBar.Message = _viewModel.InfoBarMessage ?? string.Empty;
                StatusInfoBar.Severity = _viewModel.IsInfoBarError
                    ? InfoBarSeverity.Error
                    : InfoBarSeverity.Success;
                StatusInfoBar.IsOpen = _viewModel.IsInfoBarOpen;
                break;
        }
    }

    private void AttachActiveDocument(DocumentTabViewModel? document)
    {
        if (_subscribedDocument is not null)
        {
            _subscribedDocument.PropertyChanged -= ActiveDocument_PropertyChanged;
        }

        _subscribedDocument = document;

        if (_subscribedDocument is not null)
        {
            _subscribedDocument.PropertyChanged += ActiveDocument_PropertyChanged;
            _isUpdatingThumbnailSelection = true;
            ThumbnailListView.ItemsSource = _subscribedDocument.Pages;
            ThumbnailListView.SelectedIndex = _subscribedDocument.SelectedPageIndex;
            _isUpdatingThumbnailSelection = false;

            _isUpdatingPageBrowserSelection = true;
            PageBrowserGridView.ItemsSource = _subscribedDocument.Pages;
            PageBrowserGridView.SelectedIndex = _subscribedDocument.SelectedPageIndex;
            _isUpdatingPageBrowserSelection = false;
        }
        else
        {
            ThumbnailListView.ItemsSource = null;
            PageBrowserGridView.ItemsSource = null;
            _pageHosts.Clear();
            PagesStackPanel.Children.Clear();
        }

        _annotationImageCache.Clear();
    }

    private void ActiveDocument_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not DocumentTabViewModel doc || doc != _viewModel.ActiveDocument)
        {
            return;
        }

        switch (e.PropertyName)
        {
            case nameof(DocumentTabViewModel.DisplayTitle):
                UpdateTabHeader(doc);
                break;

            case nameof(DocumentTabViewModel.SelectedPageIndex):
                if (!_isUpdatingSelectionFromThumbnail)
                {
                    _isUpdatingThumbnailSelection = true;
                    ThumbnailListView.SelectedIndex = doc.SelectedPageIndex;
                    _isUpdatingThumbnailSelection = false;
                }

                UpdateUiState();
                SyncPageBrowserSelection(scrollIntoView: _viewModel.IsPageBrowserMode);
                if (!_isUpdatingSelectionFromScroll && !_viewModel.IsPageBrowserMode)
                {
                    ScrollToPage(doc.SelectedPageIndex, disableAnimation: false);
                }

                break;

            case nameof(DocumentTabViewModel.ZoomFactor):
                UpdateUiState();
                _ = UpdatePageHostSizesForZoomAsync();
                break;

            case nameof(DocumentTabViewModel.IsDirty):
            case nameof(DocumentTabViewModel.CanUndo):
            case nameof(DocumentTabViewModel.CanRedo):
            case nameof(DocumentTabViewModel.PageCount):
                UpdateTabHeader(doc);
                UpdateUiState();
                break;
        }
    }

    private void SyncDocumentTabs()
    {
        _isUpdatingTabSelection = true;
        try
        {
            DocumentTabView.TabItems.Clear();
            foreach (var doc in _viewModel.Documents)
            {
                var item = new TabViewItem
                {
                    Header = doc.DisplayTitle,
                    Tag = doc,
                    IconSource = new SymbolIconSource { Symbol = Symbol.Document }
                };
                DocumentTabView.TabItems.Add(item);
            }

            if (_viewModel.ActiveDocument is not null)
            {
                var activeIndex = _viewModel.Documents.IndexOf(_viewModel.ActiveDocument);
                if (activeIndex >= 0 && activeIndex < DocumentTabView.TabItems.Count)
                {
                    DocumentTabView.SelectedIndex = activeIndex;
                }
            }

            var hasDocs = _viewModel.Documents.Count > 0;
            DocumentTabView.Visibility = hasDocs ? Visibility.Visible : Visibility.Collapsed;
            EmptyStatePanel.Visibility = hasDocs ? Visibility.Collapsed : Visibility.Visible;
            WorkspaceGrid.Visibility = hasDocs ? Visibility.Visible : Visibility.Collapsed;
        }
        finally
        {
            _isUpdatingTabSelection = false;
        }
    }

    private void UpdateTabHeader(DocumentTabViewModel document)
    {
        foreach (var tabObj in DocumentTabView.TabItems)
        {
            if (tabObj is TabViewItem tabItem && ReferenceEquals(tabItem.Tag, document))
            {
                tabItem.Header = document.DisplayTitle;
                break;
            }
        }
    }

    private void UpdateUiState()
    {
        var doc = _viewModel.ActiveDocument;
        var hasDoc = doc is not null;
        var isPageBrowser = _viewModel.IsPageBrowserMode;

        MenuSaveItem.IsEnabled = hasDoc;
        MenuSaveAsItem.IsEnabled = hasDoc;
        MenuSplitItem.IsEnabled = hasDoc;
        MenuCloseTabItem.IsEnabled = hasDoc;
        MenuUndoItem.IsEnabled = doc?.CanUndo ?? false;
        MenuRedoItem.IsEnabled = doc?.CanRedo ?? false;
        MenuClearAnnotationsItem.IsEnabled = hasDoc;
        MenuZoomInItem.IsEnabled = hasDoc;
        MenuZoomOutItem.IsEnabled = hasDoc;
        MenuZoomActualItem.IsEnabled = hasDoc;
        MenuViewToggleSidebarItem.IsEnabled = hasDoc && !isPageBrowser;
        MenuRotateLeftItem.IsEnabled = hasDoc;
        MenuRotateRightItem.IsEnabled = hasDoc;
        MenuMoveUpItem.IsEnabled = doc?.CanMovePageUp ?? false;
        MenuMoveDownItem.IsEnabled = doc?.CanMovePageDown ?? false;
        MenuInsertBlankItem.IsEnabled = hasDoc;
        MenuDeletePageItem.IsEnabled = doc?.CanDeletePage ?? false;
        MenuToolsBrowseItem.IsEnabled = hasDoc;
        MenuToolsTextItem.IsEnabled = hasDoc;
        MenuToolsHighlightItem.IsEnabled = hasDoc;
        MenuToolsWhiteoutItem.IsEnabled = hasDoc;
        MenuToolsInkItem.IsEnabled = hasDoc;
        MenuToolsRectangleItem.IsEnabled = hasDoc;
        MenuToolsEllipseItem.IsEnabled = hasDoc;
        MenuToolsMosaicItem.IsEnabled = hasDoc;
        MenuWatermarkItem.IsEnabled = hasDoc;
        MenuPageNumbersItem.IsEnabled = hasDoc;
        MenuImageItem.IsEnabled = hasDoc;
        MenuExportFlattenedItem.IsEnabled = hasDoc;
        MenuExportImage.IsEnabled = hasDoc;
        MenuPrint.IsEnabled = hasDoc;
        MenuPrintCurrentItem.IsEnabled = hasDoc;
        MenuPrintAllItem.IsEnabled = hasDoc;
        MenuFindItem.IsEnabled = hasDoc;
        MenuCopyPageTextItem.IsEnabled = hasDoc;
        CopyPageTextButton.IsEnabled = hasDoc;

        ToolbarSaveButton.IsEnabled = hasDoc;
        ToolbarBrowseToggle.IsEnabled = hasDoc;
        ToolbarTextToggle.IsEnabled = hasDoc;
        ToolbarHighlightToggle.IsEnabled = hasDoc;
        ToolbarInkToggle.IsEnabled = hasDoc;
        ToolbarRectangleToggle.IsEnabled = hasDoc;
        ToolbarEllipseToggle.IsEnabled = hasDoc;
        ToolbarMosaicToggle.IsEnabled = hasDoc;
        ToolbarWhiteoutToggle.IsEnabled = hasDoc;
        ToolbarImageButton.IsEnabled = hasDoc;
        ToolbarUndoButton.IsEnabled = doc?.CanUndo ?? false;
        ToolbarRedoButton.IsEnabled = doc?.CanRedo ?? false;
        ToolbarRotateLeftButton.IsEnabled = hasDoc;
        ToolbarRotateRightButton.IsEnabled = hasDoc;
        ToolbarInsertBlankButton.IsEnabled = hasDoc;
        ToolbarDeletePageButton.IsEnabled = doc?.CanDeletePage ?? false;
        ToolbarMovePageUpButton.IsEnabled = doc?.CanMovePageUp ?? false;
        ToolbarMovePageDownButton.IsEnabled = doc?.CanMovePageDown ?? false;
        ToolbarExportPageButton.IsEnabled = hasDoc;
        ToolbarWatermarkButton.IsEnabled = hasDoc;
        ToolbarPageNumbersButton.IsEnabled = hasDoc;
        ToolbarClearAnnotationsButton.IsEnabled = hasDoc;
        ToolbarToggleSidebarButton.IsEnabled = hasDoc && !isPageBrowser;

        PrevPageButton.IsEnabled = doc?.CanGoPrevious ?? false;
        NextPageButton.IsEnabled = doc?.CanGoNext ?? false;
        ZoomInButton.IsEnabled = hasDoc;
        ZoomOutButton.IsEnabled = hasDoc;
        FitToWidthButton.IsEnabled = hasDoc;

        PageIndicatorText.Text = doc is not null ? $"{doc.CurrentPageNumber} / {doc.PageCount}" : "0 / 0";
        ZoomPercentText.Text = doc?.ZoomPercentText ?? "100%";
        StatusMessageText.Text = _viewModel.StatusMessage;
        UpdateViewModeToggleVisual();

        UpdateToolToggleState();
    }

    private void UpdateToolToggleState()
    {
        ToolbarBrowseToggle.IsChecked = _viewModel.IsBrowseMode;
        ToolbarTextToggle.IsChecked = _viewModel.IsTextMode;
        ToolbarHighlightToggle.IsChecked = _viewModel.IsHighlightMode;
        ToolbarWhiteoutToggle.IsChecked = _viewModel.IsWhiteoutMode;
        ToolbarInkToggle.IsChecked = _viewModel.IsInkMode;
        ToolbarRectangleToggle.IsChecked = _viewModel.IsRectangleMode;
        ToolbarEllipseToggle.IsChecked = _viewModel.IsEllipseMode;
        ToolbarMosaicToggle.IsChecked = _viewModel.IsMosaicMode;

        var isPageBrowser = _viewModel.IsPageBrowserMode && _viewModel.HasActiveDocument;
        var selectedInfo = GetSelectedAnnotation();
        var hasSelectedAnnotation = selectedInfo is not null;
        var features = AnnotationStyleResolver.Resolve(_viewModel.SelectedToolMode, selectedInfo?.Annotation.Kind);
        var showColor = !isPageBrowser && features.HasFlag(AnnotationStyleFeatures.Color);
        var showFont = !isPageBrowser && (features.HasFlag(AnnotationStyleFeatures.Font) || features.HasFlag(AnnotationStyleFeatures.Bold));
        var showStroke = !isPageBrowser && features.HasFlag(AnnotationStyleFeatures.Stroke);
        var showEditText = !isPageBrowser && selectedInfo?.Annotation.Kind == AnnotationKind.Text;
        var showReplaceImage = !isPageBrowser && selectedInfo?.Annotation.Kind == AnnotationKind.Image;
        var hasAnnotationActions = showEditText || showReplaceImage;

        ColorStyleContainer.Visibility = ToVisibility(showColor);
        FontStyleContainer.Visibility = ToVisibility(showFont);
        StrokeStyleContainer.Visibility = ToVisibility(showStroke);
        AnnotationActionsContainer.Visibility = ToVisibility(hasAnnotationActions);

        ColorStyleSeparator.Visibility = ToVisibility(showColor);
        FontStyleSeparator.Visibility = ToVisibility(showFont);
        StrokeStyleSeparator.Visibility = ToVisibility(showStroke);
        AnnotationActionsSeparator.Visibility = ToVisibility(hasAnnotationActions);

        ToolbarDeleteAnnotationButton.IsEnabled = hasSelectedAnnotation && !isPageBrowser;
        EditSelectedTextButton.Visibility = ToVisibility(showEditText);
        ReplaceSelectedImageButton.Visibility = ToVisibility(showReplaceImage);
    }

    private void UpdateViewModeToggleVisual()
    {
        var isPageBrowser = _viewModel.IsPageBrowserMode;
        ViewModeToggleButton.IsChecked = isPageBrowser;
        StandardViewModeIcon.Visibility = ToVisibility(!isPageBrowser);
        PageBrowserViewModeIcon.Visibility = ToVisibility(isPageBrowser);

        var text = _resourceService.GetString(isPageBrowser ? "ViewModeSwitchToStandard" : "ViewModeSwitchToPageBrowser");
        AutomationProperties.SetName(ViewModeToggleButton, text);
        ToolTipService.SetToolTip(ViewModeToggleButton, text);
    }

    private static Visibility ToVisibility(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    private void ApplySidebarVisibility()
    {
        var showSidebar = _viewModel.IsSidebarOpen && !_viewModel.IsPageBrowserMode && _viewModel.HasActiveDocument;
        SidebarPanel.Visibility = ToVisibility(showSidebar);
        SidebarColumn.Width = showSidebar ? new GridLength(216) : new GridLength(0);
    }

    private void ApplyDocumentViewMode()
    {
        var doc = _viewModel.ActiveDocument;
        var isPageBrowser = doc is not null && _viewModel.IsPageBrowserMode;

        PageScrollViewer.Visibility = ToVisibility(!isPageBrowser);
        PageBrowserPanel.Visibility = ToVisibility(isPageBrowser);
        ApplySidebarVisibility();
        UpdateUiState();

        if (doc is null)
        {
            return;
        }

        if (isPageBrowser)
        {
            SyncPageBrowserSelection(scrollIntoView: true);
            _ = RenderAllThumbnailsAsync();
            return;
        }

        var pageIndex = doc.SelectedPageIndex;
        DispatcherQueue.TryEnqueue(() =>
        {
            if (!ReferenceEquals(_viewModel.ActiveDocument, doc) || _viewModel.IsPageBrowserMode || pageIndex < 0)
            {
                return;
            }

            ScrollToPage(pageIndex, disableAnimation: true);
            _ = RenderVisiblePagesAsync();
        });
    }

    private void SyncPageBrowserSelection(bool scrollIntoView)
    {
        var doc = _viewModel.ActiveDocument;
        if (doc is null)
        {
            return;
        }

        _isUpdatingPageBrowserSelection = true;
        try
        {
            PageBrowserGridView.SelectedIndex = doc.SelectedPageIndex;
            if (scrollIntoView && doc.SelectedPageIndex >= 0 && doc.SelectedPageIndex < doc.Pages.Count)
            {
                PageBrowserGridView.ScrollIntoView(doc.Pages[doc.SelectedPageIndex]);
            }
        }
        finally
        {
            _isUpdatingPageBrowserSelection = false;
        }
    }

    private void ApplyAppearance(string colorTheme, string themeMode)
    {
        _viewModel.Settings.ColorTheme = colorTheme;
        _viewModel.Settings.ThemeMode = themeMode;
        ThemeManager.ApplyColorTheme(RootGrid, colorTheme, themeMode);
    }

    // ─── 連續多頁容器建立、捲動同步與延遲渲染 ──────────────────

    private async Task RebuildPageHostsAsync(bool scrollToSelectedPage = false, bool renderThumbnailsAfter = false)
    {
        CancelPageRender();
        if (renderThumbnailsAfter)
        {
            CancelThumbnailRender();
        }

        _pageHosts.Clear();
        PagesStackPanel.Children.Clear();
        _annotationImageCache.Clear();

        var doc = _viewModel.ActiveDocument;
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

        if (scrollToSelectedPage && doc.SelectedPageIndex >= 0)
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

        if (_pendingFitWidthPageIndex >= 0)
        {
            var fitPageIndex = Math.Clamp(_pendingFitWidthPageIndex, 0, _pageHosts.Count - 1);
            _pendingFitWidthPageIndex = -1;
            ClearZoomAnchor();
            var activeDoc = doc;
            DispatcherQueue.TryEnqueue(() =>
            {
                if (token.IsCancellationRequested || !ReferenceEquals(_viewModel.ActiveDocument, activeDoc))
                {
                    return;
                }

                PageScrollViewer.UpdateLayout();
                ScrollToPage(fitPageIndex, disableAnimation: true);
            });
        }
        else if (_hasPendingZoomAnchor && _zoomAnchorPageIndex >= 0 && _zoomAnchorPageIndex < _pageHosts.Count)
        {
            var anchorPageIndex = _zoomAnchorPageIndex;
            var anchorNormX = _zoomAnchorNormX;
            var anchorNormY = _zoomAnchorNormY;
            var anchorViewportPoint = _zoomAnchorViewportPoint;
            ClearZoomAnchor();

            double pageTop = 0;
            for (var i = 0; i < anchorPageIndex; i++)
            {
                pageTop += _pageHosts[i].DisplayHeight + PageSpacing;
            }

            var anchorHost = _pageHosts[anchorPageIndex];
            var viewportWidth = PageScrollViewer.ViewportWidth > 0
                ? PageScrollViewer.ViewportWidth
                : PageViewportHost.ActualWidth;
            var viewportHeight = PageScrollViewer.ViewportHeight > 0
                ? PageScrollViewer.ViewportHeight
                : PageViewportHost.ActualHeight;
            var maxPageWidth = _pageHosts.Max(h => h.DisplayWidth);
            var contentWidth = Math.Max(viewportWidth, maxPageWidth);
            var pageLeft = Math.Max(0.0, (contentWidth - anchorHost.DisplayWidth) / 2.0);
            var targetContentX = pageLeft + (anchorNormX * anchorHost.DisplayWidth);
            var targetContentY = pageTop + (anchorNormY * anchorHost.DisplayHeight);
            var totalContentHeight = _pageHosts.Sum(h => h.DisplayHeight) + (PageSpacing * Math.Max(0, _pageHosts.Count - 1));
            var targetH = Math.Clamp(targetContentX - anchorViewportPoint.X, 0.0, Math.Max(0.0, contentWidth - viewportWidth));
            var targetV = Math.Clamp(targetContentY - anchorViewportPoint.Y, 0.0, Math.Max(0.0, totalContentHeight - viewportHeight));

            DispatcherQueue.TryEnqueue(() =>
            {
                if (token.IsCancellationRequested)
                {
                    return;
                }

                PageScrollViewer.UpdateLayout();
                PageScrollViewer.ChangeView(targetH, targetV, null, disableAnimation: true);
            });
        }
        else if (scrollRatio > 0)
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                if (!token.IsCancellationRequested && PageScrollViewer.ScrollableHeight > 0)
                {
                    PageScrollViewer.ChangeView(null, scrollRatio * PageScrollViewer.ScrollableHeight, null, disableAnimation: true);
                }
            });
        }

        await RenderVisiblePagesAsync();
    }

    private void ClearZoomAnchor()
    {
        _hasPendingZoomAnchor = false;
        _zoomAnchorPageIndex = -1;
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

    private async Task RenderVisiblePagesAsync(bool forceRefreshOverlays = false)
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
        var viewTop = PageScrollViewer.VerticalOffset;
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

        // 先渲染目前可視範圍內頁面（讓畫面立刻顯示），再預載上下緩衝頁
        foreach (var host in primaryHosts)
        {
            if (token.IsCancellationRequested)
            {
                return;
            }

            await RenderPageHostAsync(host, token, forceRefreshOverlays);
        }

        foreach (var host in bufferHosts)
        {
            if (token.IsCancellationRequested)
            {
                return;
            }

            await RenderPageHostAsync(host, token, forceRefreshOverlays);
        }

        if (!token.IsCancellationRequested)
        {
            TrimMaterializedPages(viewTop, viewBottom, viewportHeight);
        }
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

        host.Container.Child = null;
        host.SurfaceGrid = null!;
        host.PageImage = null!;
        host.OverlayCanvas = null!;
        host.RenderedRasterWidth = 0;
        host.RenderingRasterWidth = 0;
        host.RenderingRotation = 0;
        host.IsRendering = false;
        host.IsOverlayRendered = false;
    }

    private void TrimMaterializedPages(double viewTop, double viewBottom, double viewportHeight)
    {
        var keepTop = viewTop - (viewportHeight * 2.5);
        var keepBottom = viewBottom + (viewportHeight * 2.5);
        double currentY = 0;

        for (var i = 0; i < _pageHosts.Count; i++)
        {
            var host = _pageHosts[i];
            var pageTop = currentY;
            var pageBottom = pageTop + host.DisplayHeight;
            currentY = pageBottom + PageSpacing;

            if (pageBottom >= keepTop && pageTop <= keepBottom)
            {
                continue;
            }

            if (!IsHostMaterialized(host) || host.IsRendering)
            {
                continue;
            }

            if (host.PageIndex == _selectedAnnotationPageIndex || ReferenceEquals(_editDragHost, host)
                || (_isDrawing && ReferenceEquals(_drawingHost, host)))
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

        var targetRasterWidth = (uint)Math.Clamp(Math.Round(host.DisplayWidth * 1.5), 240, 3200);
        var needsImageRender = host.PageImage.Source is null
            || host.RenderedRasterWidth != targetRasterWidth
            || host.RenderedRotation != pageModel.RotationDegrees;

        var isAlreadyRenderingTarget = host.IsRendering
            && host.RenderingRasterWidth == targetRasterWidth
            && host.RenderingRotation == pageModel.RotationDegrees;

        if (needsImageRender && !isAlreadyRenderingTarget)
        {
            host.IsRendering = true;
            host.RenderingRasterWidth = targetRasterWidth;
            host.RenderingRotation = pageModel.RotationDegrees;
            try
            {
                var bytes = await _renderService.RenderPageAsync(
                    pageModel.SourceFilePath!,
                    pageModel.SourcePageIndex,
                    targetRasterWidth,
                    token);

                if (token.IsCancellationRequested)
                {
                    return;
                }

                host.PageImage.Source = await BitmapHelper.FromBytesAsync(bytes);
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
                host.IsRendering = false;
                host.RenderingRasterWidth = 0;
            }
        }

        if (!token.IsCancellationRequested && (forceRefreshOverlays || !host.IsOverlayRendered))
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

        double targetY = 0;
        for (var i = 0; i < pageIndex; i++)
        {
            targetY += _pageHosts[i].DisplayHeight + PageSpacing;
        }

        PageScrollViewer.ChangeView(null, targetY, null, disableAnimation);
    }

    private void UpdateSelectedPageFromScrollPosition()
    {
        var doc = _viewModel.ActiveDocument;
        if (doc is null || _pageHosts.Count == 0)
        {
            return;
        }

        var viewportHeight = PageScrollViewer.ViewportHeight > 0 ? PageScrollViewer.ViewportHeight : 600.0;
        var focusY = PageScrollViewer.VerticalOffset + (viewportHeight * 0.35);

        double currentY = 0;
        var bestIndex = 0;

        for (var i = 0; i < _pageHosts.Count; i++)
        {
            var pageBottom = currentY + _pageHosts[i].DisplayHeight;
            if (focusY <= pageBottom + (PageSpacing * 0.5))
            {
                bestIndex = i;
                break;
            }

            currentY = pageBottom + PageSpacing;
            bestIndex = i;
        }

        if (doc.SelectedPageIndex != bestIndex)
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
        UpdateSelectedPageFromScrollPosition();
        _ = RenderVisiblePagesAsync();
    }

    private void PageScrollViewer_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        _ = RenderVisiblePagesAsync();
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

        _isPanning = true;
        _panStartPoint = point.Position;
        _panStartHorizontalOffset = PageScrollViewer.HorizontalOffset;
        _panStartVerticalOffset = PageScrollViewer.VerticalOffset;
        PageViewportHost.CapturePointer(e.Pointer);
        NativeCursorHelper.SetPanningCursor(true);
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
            _isPanning = false;
            NativeCursorHelper.Reset();
            PageViewportHost.ReleasePointerCapture(e.Pointer);
            return;
        }

        NativeCursorHelper.SetPanningCursor(true);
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

        _isPanning = false;
        NativeCursorHelper.Reset();
        PageViewportHost.ReleasePointerCapture(e.Pointer);
        e.Handled = true;
    }

    private void PageViewportHost_PointerCaptureLost(object sender, PointerRoutedEventArgs e)
    {
        _isPanning = false;
        NativeCursorHelper.Reset();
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

        var contentY = PageScrollViewer.VerticalOffset + viewportPoint.Y;
        double currentY = 0;
        var pageIndex = -1;
        var normalizedY = 0.5;

        for (var i = 0; i < _pageHosts.Count; i++)
        {
            var host = _pageHosts[i];
            var pageTop = currentY;
            var pageBottom = pageTop + host.DisplayHeight;
            if (contentY >= pageTop && contentY <= pageBottom)
            {
                pageIndex = i;
                normalizedY = host.DisplayHeight > 0
                    ? Math.Clamp((contentY - pageTop) / host.DisplayHeight, 0.0, 1.0)
                    : 0.5;
                break;
            }

            currentY = pageBottom + PageSpacing;
        }

        if (pageIndex < 0)
        {
            pageIndex = Math.Clamp(doc.SelectedPageIndex, 0, _pageHosts.Count - 1);
            double pageTop = 0;
            for (var i = 0; i < pageIndex; i++)
            {
                pageTop += _pageHosts[i].DisplayHeight + PageSpacing;
            }

            var host = _pageHosts[pageIndex];
            normalizedY = host.DisplayHeight > 0
                ? Math.Clamp((contentY - pageTop) / host.DisplayHeight, 0.0, 1.0)
                : 0.5;
        }

        var anchorHost = _pageHosts[pageIndex];
        var contentWidth = Math.Max(PageViewportHost.ActualWidth, PageScrollViewer.ViewportWidth);
        var pageLeft = Math.Max(0.0, (contentWidth - anchorHost.DisplayWidth) / 2.0);
        var contentX = PageScrollViewer.HorizontalOffset + viewportPoint.X;
        var normalizedX = anchorHost.DisplayWidth > 0
            ? Math.Clamp((contentX - pageLeft) / anchorHost.DisplayWidth, 0.0, 1.0)
            : 0.5;

        _hasPendingZoomAnchor = true;
        _zoomAnchorPageIndex = pageIndex;
        _zoomAnchorNormX = normalizedX;
        _zoomAnchorNormY = normalizedY;
        _zoomAnchorViewportPoint = viewportPoint;
        return true;
    }

    private async Task RenderAllThumbnailsAsync()
    {
        _thumbnailRenderCts?.Cancel();
        _thumbnailRenderCts?.Dispose();
        _thumbnailRenderCts = new CancellationTokenSource();
        var token = _thumbnailRenderCts.Token;

        var doc = _viewModel.ActiveDocument;
        if (doc is null)
        {
            return;
        }

        foreach (var pageVm in doc.Pages.ToList())
        {
            if (token.IsCancellationRequested)
            {
                return;
            }

            if (pageVm.Model.IsBlankPage || pageVm.ThumbnailImage is not null)
            {
                continue;
            }

            try
            {
                var bytes = await _renderService.RenderPageAsync(
                    pageVm.Model.SourceFilePath!,
                    pageVm.Model.SourcePageIndex,
                    220,
                    token);

                if (token.IsCancellationRequested)
                {
                    return;
                }

                pageVm.ThumbnailImage = await BitmapHelper.FromBytesAsync(bytes);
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
                            Width = width,
                            Height = height,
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
                            Width = width,
                            Height = height,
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
                    element = new TextBlock
                    {
                        Text = annotation.Text,
                        Width = width,
                        TextAlignment = TextAlignment.Center,
                        FontSize = Math.Max(16.0, annotation.FontSize * displayScale),
                        FontWeight = annotation.IsBold ? FontWeights.Bold : FontWeights.Normal,
                        Foreground = new SolidColorBrush(ColorHexHelper.ToUiColor(annotation.ColorHex, 0.28)),
                        RenderTransformOrigin = new Point(0.5, 0.5),
                        RenderTransform = new RotateTransform { Angle = -35.0 }
                    };
                    break;

                case AnnotationKind.Text:
                    var textDisplayFontSize = Math.Max(4.0, annotation.FontSize * displayScale);
                    element = new Border
                    {
                        Width = width,
                        Height = height,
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
                    var pt = e.GetCurrentPoint(canvas);
                    if (!pt.Properties.IsLeftButtonPressed)
                    {
                        return;
                    }

                    e.Handled = true;
                    SelectAnnotation(host.PageIndex, capturedAnnotation.Id, renderOverlays: false);
                    BeginEditDrag(host, capturedAnnotation, capturedElement, AnnotationEditDragMode.Move, pt.Position, e.Pointer);
                };

                element.DoubleTapped += async (_, e) =>
                {
                    e.Handled = true;
                    SelectAnnotation(host.PageIndex, capturedAnnotation.Id);
                    if (capturedAnnotation.Kind == AnnotationKind.Text)
                    {
                        await EditTextAnnotationAsync(host, capturedAnnotation);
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
            || _isMosaicGenerating)
        {
            return;
        }

        var point = e.GetCurrentPoint(canvas);
        if (!point.Properties.IsLeftButtonPressed)
        {
            return;
        }

        // 瀏覽模式點擊空白處時取消選取
        if (_viewModel.IsBrowseMode)
        {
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

        // 拖曳型工具：畫筆、矩形、橢圓、螢光筆、白色遮罩、馬賽克
        if (_viewModel.SelectedToolMode is EditorToolMode.Ink
            or EditorToolMode.Rectangle
            or EditorToolMode.Ellipse
            or EditorToolMode.Highlight
            or EditorToolMode.Whiteout
            or EditorToolMode.Mosaic)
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
                var fittedDisplayFont = AnnotationLayoutHelper.CalculateFontSizeToFitBounds(
                    _editDragAnnotation.Text,
                    _editCurrentWidth,
                    _editCurrentHeight,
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
                            normalizedHeight);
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

            if (!moved || !hadAdorner || mosaicRegenerated || annotation?.Kind == AnnotationKind.Mosaic)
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

                if (mode == EditorToolMode.Mosaic)
                {
                    pendingMosaic = new PageAnnotation
                    {
                        Kind = AnnotationKind.Mosaic,
                        NormalizedX = boundsX,
                        NormalizedY = boundsY,
                        NormalizedWidth = normalizedWidth,
                        NormalizedHeight = normalizedHeight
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
                annotation.NormalizedHeight);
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

    // ─── 最近開啟檔案 ──────────────────────────────────────────

    private void RefreshRecentFilesUi()
    {
        MenuRecentFiles.Items.Clear();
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

        await _viewModel.OpenDocumentAsync(filePath);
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
                await _viewModel.OpenDocumentAsync(item.Path);
            }
        }
    }

    private async void RootGrid_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        var ctrlDown = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control)
            .HasFlag(CoreVirtualKeyStates.Down);
        var altDown = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Menu)
            .HasFlag(CoreVirtualKeyStates.Down);

        if (ctrlDown && !altDown && e.Key == VirtualKey.F)
        {
            OpenSearchPanel();
            e.Handled = true;
            return;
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

            if (_selectedAnnotationId.HasValue)
            {
                ClearAnnotationSelection();
                e.Handled = true;
            }

            return;
        }

        var focused = FocusManager.GetFocusedElement(RootGrid.XamlRoot);
        if (focused is TextBox or PasswordBox or RichEditBox or AutoSuggestBox or ComboBox)
        {
            return;
        }

        if (e.Key == VirtualKey.Delete && _selectedAnnotationId.HasValue)
        {
            await DeleteSelectedAnnotationInternalAsync();
            e.Handled = true;
            return;
        }

        switch (e.Key)
        {
            case VirtualKey.V:
                _viewModel.SelectTool(EditorToolMode.Browse);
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

    private async void EditSelectedText_Click(object sender, RoutedEventArgs e)
    {
        var selected = GetSelectedAnnotation();
        if (selected is { Annotation.Kind: AnnotationKind.Text })
        {
            await EditTextAnnotationAsync(selected.Value.Host, selected.Value.Annotation);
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

    // ─── 事件處理：檔案選單與分頁 ────────────────────────────

    private async void OpenFile_Click(object sender, RoutedEventArgs e)
    {
        var picker = CreatePdfOpenPicker();
        var file = await picker.PickSingleFileAsync();
        if (file is not null)
        {
            await _viewModel.OpenDocumentAsync(file.Path);
        }
    }

    private async void DocumentTabView_AddTabButtonClick(TabView sender, object args)
    {
        var picker = CreatePdfOpenPicker();
        var file = await picker.PickSingleFileAsync();
        if (file is not null)
        {
            await _viewModel.OpenDocumentAsync(file.Path);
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

        var picker = CreatePdfSavePicker(_viewModel.ActiveDocument.FileName);
        var file = await picker.PickSaveFileAsync();
        if (file is not null && await _viewModel.SaveDocumentAsync(_viewModel.ActiveDocument, file.Path))
        {
            ClearAnnotationSelection(renderPrevious: false);
            _ = RebuildPageHostsAsync(scrollToSelectedPage: true, renderThumbnailsAfter: true);
        }
    }

    private async void MergeFiles_Click(object sender, RoutedEventArgs e)
    {
        var openPicker = CreatePdfOpenPicker();
        var files = await openPicker.PickMultipleFilesAsync();
        if (files is null || files.Count < 2)
        {
            return;
        }

        var savePicker = CreatePdfSavePicker("合併文件.pdf");
        var outputFile = await savePicker.PickSaveFileAsync();
        if (outputFile is null)
        {
            return;
        }

        await _viewModel.MergeDocumentsAsync(files.Select(f => f.Path).ToList(), outputFile.Path);
    }

    private async void ExportCurrentPage_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.ActiveDocument?.SelectedPage is null)
        {
            return;
        }

        var defaultName = $"{System.IO.Path.GetFileNameWithoutExtension(_viewModel.ActiveDocument.FileName)}_P{_viewModel.ActiveDocument.CurrentPageNumber}.pdf";
        var savePicker = CreatePdfSavePicker(defaultName);
        var outputFile = await savePicker.PickSaveFileAsync();
        if (outputFile is not null)
        {
            await _viewModel.ExportCurrentPageAsync(outputFile.Path);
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
        var savePicker = CreatePdfSavePicker($"{baseName}_flattened.pdf");
        var outputFile = await savePicker.PickSaveFileAsync();
        if (outputFile is not null)
        {
            await _viewModel.ExportFlattenedPdfAsync(outputFile.Path);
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

        var baseName = System.IO.Path.GetFileNameWithoutExtension(doc.FileName);
        var savePicker = new FileSavePicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            SuggestedFileName = $"{baseName}_P{doc.CurrentPageNumber}"
        };
        var extension = asJpeg ? ".jpg" : ".png";
        savePicker.FileTypeChoices.Add(
            _resourceService.GetString(asJpeg ? "FileTypeJpegImage" : "FileTypePngImage"),
            [extension]);
        InitializeWithWindow.Initialize(savePicker, WindowNative.GetWindowHandle(this));
        var outputFile = await savePicker.PickSaveFileAsync();
        if (outputFile is not null)
        {
            await _viewModel.ExportCurrentPageImageAsync(outputFile.Path, asJpeg);
        }
    }

    private async void PrintCurrentPage_Click(object sender, RoutedEventArgs e) =>
        await _viewModel.PrintAsync(allPages: false);

    private async void PrintAllPages_Click(object sender, RoutedEventArgs e) =>
        await _viewModel.PrintAsync(allPages: true);

    private void ExitApp_Click(object sender, RoutedEventArgs e) => Close();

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
        if (doc?.ClearCurrentPageAnnotations() == true)
        {
            ClearAnnotationSelection(renderPrevious: false);
            if (doc.SelectedPageIndex >= 0 && doc.SelectedPageIndex < _pageHosts.Count)
            {
                await RenderAnnotationOverlayAsync(_pageHosts[doc.SelectedPageIndex]);
            }
        }
    }

    private void RotateLeft_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.ActiveDocument?.RotateCurrentPage(-90);
        _ = RebuildPageHostsAsync(scrollToSelectedPage: true);
    }

    private void RotateRight_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.ActiveDocument?.RotateCurrentPage(90);
        _ = RebuildPageHostsAsync(scrollToSelectedPage: true);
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

        var inputBox = new TextBox
        {
            PlaceholderText = _resourceService.GetString("DialogWatermarkPlaceholder"),
            MinWidth = 340
        };
        var applyAllCheckBox = new CheckBox
        {
            Content = _resourceService.GetString("DialogWatermarkApplyAll"),
            IsChecked = true
        };

        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(inputBox);
        panel.Children.Add(applyAllCheckBox);

        var dialog = new ContentDialog
        {
            Title = _resourceService.GetString("DialogWatermarkTitle"),
            Content = panel,
            PrimaryButtonText = _resourceService.GetString("DialogOk"),
            CloseButtonText = _resourceService.GetString("DialogCancel"),
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = RootGrid.XamlRoot
        };

        if (await dialog.ShowAsync() == ContentDialogResult.Primary && !string.IsNullOrWhiteSpace(inputBox.Text))
        {
            doc.AddWatermark(inputBox.Text, _viewModel.SelectedColorHex, applyAllCheckBox.IsChecked == true);
            _viewModel.ShowInfo(_resourceService.GetString("StatusWatermarkAdded"));
            await RenderVisiblePagesAsync(forceRefreshOverlays: true);
        }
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

    private void FitToWindow_Click(object sender, RoutedEventArgs e)
    {
        var doc = _viewModel.ActiveDocument;
        if (doc is null || doc.Pages.Count == 0)
        {
            return;
        }

        if (_viewModel.IsPageBrowserMode)
        {
            _viewModel.ViewMode = DocumentViewMode.Standard;
        }

        var pageIndex = Math.Clamp(doc.SelectedPageIndex, 0, doc.Pages.Count - 1);
        var page = doc.Pages[pageIndex].Model;
        var viewportWidth = PageScrollViewer.ViewportWidth > 0
            ? PageScrollViewer.ViewportWidth
            : PageViewportHost.ActualWidth;
        var pageDisplayWidth = page.EffectiveWidthPoints * PageDisplayScale;
        var targetZoom = ZoomFitHelper.CalculateFitWidthZoom(
            viewportWidth,
            pageDisplayWidth,
            _viewModel.MinZoom,
            _viewModel.MaxZoom);

        if (Math.Abs(doc.ZoomFactor - targetZoom) < 0.0001)
        {
            ScrollToPage(pageIndex, disableAnimation: true);
            return;
        }

        _pendingFitWidthPageIndex = pageIndex;
        doc.ZoomFactor = targetZoom;
    }

    private void ToggleSidebar_Click(object sender, RoutedEventArgs e) =>
        _viewModel.IsSidebarOpen = !_viewModel.IsSidebarOpen;

    private void SelectBrowseTool_Click(object sender, RoutedEventArgs e) =>
        SelectToolFromToolbar(EditorToolMode.Browse);

    private void SelectTextTool_Click(object sender, RoutedEventArgs e) =>
        SelectToolFromToolbar(EditorToolMode.Text);

    private void SelectHighlightTool_Click(object sender, RoutedEventArgs e) =>
        SelectToolFromToolbar(EditorToolMode.Highlight);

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

    private void StatusInfoBar_Closed(InfoBar sender, InfoBarClosedEventArgs args) =>
        _viewModel.CloseNotification();

    private async void Settings_Click(object sender, RoutedEventArgs e)
    {
        var assocStatusText = new TextBlock
        {
            Style = (Style)Application.Current.Resources["AppBodyTextStyle"],
            TextWrapping = TextWrapping.Wrap
        };

        void RefreshAssocStatus()
        {
            assocStatusText.Text = _viewModel.IsPdfAssociated
                ? _resourceService.GetString("SettingsFileAssocStatusRegistered")
                : _resourceService.GetString("SettingsFileAssocStatusNotRegistered");
        }

        RefreshAssocStatus();

        var registerBtn = new Button
        {
            Content = _resourceService.GetString("SettingsRegisterAssocButton"),
            Style = (Style)Application.Current.Resources["AccentButtonStyle"]
        };
        registerBtn.Click += (_, _) =>
        {
            _viewModel.RegisterPdfAssociation();
            RefreshAssocStatus();
        };

        var unregisterBtn = new Button
        {
            Content = _resourceService.GetString("SettingsUnregisterAssocButton")
        };
        unregisterBtn.Click += (_, _) =>
        {
            _viewModel.UnregisterPdfAssociation();
            RefreshAssocStatus();
        };

        var defaultAppsBtn = new Button
        {
            Content = _resourceService.GetString("SettingsOpenDefaultAppsButton")
        };
        defaultAppsBtn.Click += (_, _) => _viewModel.OpenWindowsDefaultAppsSettings();

        var assocButtonsPanel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        assocButtonsPanel.Children.Add(registerBtn);
        assocButtonsPanel.Children.Add(unregisterBtn);

        var assocCardContent = new StackPanel { Spacing = 8 };
        assocCardContent.Children.Add(new TextBlock
        {
            Text = _resourceService.GetString("SettingsFileAssocHeader"),
            Style = (Style)Application.Current.Resources["AppSubtitleTextStyle"]
        });
        assocCardContent.Children.Add(assocStatusText);
        assocCardContent.Children.Add(new TextBlock
        {
            Text = _resourceService.GetString("SettingsFileAssocDescription"),
            Style = (Style)Application.Current.Resources["AppCaptionTextStyle"],
            TextWrapping = TextWrapping.Wrap
        });
        assocCardContent.Children.Add(assocButtonsPanel);
        assocCardContent.Children.Add(defaultAppsBtn);

        var assocCard = new Border
        {
            Style = (Style)Application.Current.Resources["AppCardBorderStyle"],
            Child = assocCardContent
        };

        // 顯示模式與十款主題色彩
        var modeItems = new List<(string Key, string Label)>
        {
            ("System", "跟隨系統"),
            ("Light", "淺色"),
            ("Dark", "深色")
        };
        var modeCombo = new ComboBox
        {
            MinWidth = 200,
            ItemsSource = modeItems.Select(m => m.Label).ToList(),
            SelectedIndex = Math.Max(0, modeItems.FindIndex(m => string.Equals(m.Key, _viewModel.Settings.ThemeMode, StringComparison.OrdinalIgnoreCase)))
        };

        var themeItems = ThemeManager.Palettes.ToList();
        var themeCombo = new ComboBox
        {
            MinWidth = 200,
            ItemsSource = themeItems.Select(t => t.DisplayName).ToList(),
            SelectedIndex = Math.Max(0, themeItems.FindIndex(t => string.Equals(t.Key, _viewModel.Settings.ColorTheme, StringComparison.OrdinalIgnoreCase)))
        };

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

        var appearanceContent = new StackPanel { Spacing = 8 };
        appearanceContent.Children.Add(new TextBlock
        {
            Text = _resourceService.GetString("SettingsAppearanceHeader"),
            Style = (Style)Application.Current.Resources["AppSubtitleTextStyle"]
        });
        appearanceContent.Children.Add(new TextBlock
        {
            Text = _resourceService.GetString("SettingsDisplayModeLabel"),
            Style = (Style)Application.Current.Resources["AppCaptionTextStyle"]
        });
        appearanceContent.Children.Add(modeCombo);
        appearanceContent.Children.Add(new TextBlock
        {
            Text = _resourceService.GetString("SettingsColorThemeLabel"),
            Style = (Style)Application.Current.Resources["AppCaptionTextStyle"]
        });
        appearanceContent.Children.Add(themeCombo);

        var appearanceCard = new Border
        {
            Style = (Style)Application.Current.Resources["AppCardBorderStyle"],
            Child = appearanceContent
        };

        var preserveToggle = new ToggleSwitch
        {
            Header = _resourceService.GetString("SettingsPreserveEditableLabel"),
            IsOn = _viewModel.Settings.PreserveEditableAnnotations
        };
        preserveToggle.Toggled += (_, _) =>
        {
            _viewModel.Settings.PreserveEditableAnnotations = preserveToggle.IsOn;
        };
        var savingContent = new StackPanel { Spacing = 8 };
        savingContent.Children.Add(preserveToggle);
        savingContent.Children.Add(new TextBlock
        {
            Text = _resourceService.GetString("SettingsPreserveEditableDescription"),
            Style = (Style)Application.Current.Resources["AppCaptionTextStyle"],
            TextWrapping = TextWrapping.Wrap
        });
        var savingCard = new Border
        {
            Style = (Style)Application.Current.Resources["AppCardBorderStyle"],
            Child = savingContent
        };

        var rootPanel = new StackPanel { Spacing = 12, MinWidth = 440 };
        rootPanel.Children.Add(assocCard);
        rootPanel.Children.Add(appearanceCard);
        rootPanel.Children.Add(savingCard);

        var dialog = new ContentDialog
        {
            Title = _resourceService.GetString("DialogSettingsTitle"),
            Content = rootPanel,
            CloseButtonText = _resourceService.GetString("DialogOk"),
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = RootGrid.XamlRoot
        };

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
