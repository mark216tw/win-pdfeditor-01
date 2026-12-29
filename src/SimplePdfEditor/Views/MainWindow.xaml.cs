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
    private static readonly TimeSpan InfoBarAutoHideDelay = TimeSpan.FromSeconds(3.5);
    private static readonly TimeSpan InfoBarErrorAutoHideDelay = TimeSpan.FromSeconds(6.0);

    private static readonly double[] FontSizeOptions = [10, 12, 14, 18, 24, 32, 48, 64, 72];
    private static readonly double[] StrokeThicknessOptions = [1.5, 2.5, 4.0, 6.0, 8.0, 10.0];

    private sealed record MosaicIntensityOption(double BlockSizePoints, string Label)
    {
        public override string ToString() => Label;
    }

    private readonly List<MosaicIntensityOption> _mosaicIntensityOptions = [];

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
        public int RenderGeneration { get; set; }
        public bool IsOverlayRendered { get; set; }
    }

    private readonly MainViewModel _viewModel;
    private readonly IPdfRenderService _renderService;
    private readonly IPageMosaicService _pageMosaicService;
    private readonly IPdfOcrService _pdfOcrService;
    private readonly IPdfTextService _pdfTextService;
    private readonly IResourceService _resourceService;
    private readonly IDialogService _dialogService;
    private readonly IPdfPasswordStore _passwordStore;
    private readonly ILogger<MainWindow> _logger;
    private readonly InteractionStateMachine _interactionState = new();
    private readonly AppWindow _appWindow;
    private readonly List<string> _queuedStartupFiles = [];
    private readonly List<PageViewHost> _pageHosts = [];
    private List<string> _pageJumpItems = [];
    private bool _isPreparingPageJump;

    private CancellationTokenSource? _pageRenderCts;
    private CancellationTokenSource? _thumbnailRenderCts;
    private CancellationTokenSource? _searchCts;
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _visibleRenderTimer;
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _thumbnailZoomRenderTimer;
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _infoBarAutoHideTimer;
    private bool _isPointerOverInfoBar;
    private ulong _lastPageBrowserWheelTimestamp;
    private readonly SemaphoreSlim _renderConcurrencySemaphore = new(3, 3);
    private WinUiPrintHelper? _printHelper;
    private DocumentTabViewModel? _subscribedDocument;
    private bool _isUpdatingTabSelection;
    private bool _isUpdatingThumbnailSelection;
    private bool _isUpdatingPageBrowserSelection;
    private bool _isUpdatingSelectionFromScroll;
    private bool _isUpdatingSelectionFromThumbnail;
    private bool _isInitializingStyleBar;
    private bool _allowCloseWithoutPrompt;
    private bool _isClosingInProgress;
    private int _pendingReadingPositionVersion;
    private DocumentTabViewModel? _pendingReadingPositionDoc;
    private bool _pendingReadingPositionDisableAnimation;
    private bool _isRestoringReadingPosition;

    // 搜尋狀態
    private List<PdfSearchMatch> _searchMatches = [];
    private int _activeSearchMatchIndex = -1;
    private HashSet<int> _highlightedSearchPages = [];
    private bool _isUpdatingSearchText;

    // 縮圖拖曳排序狀態
    private List<PdfPageModel>? _dragReorderPreviousPages;
    private int _dragReorderPreviousSelectedIndex = -1;
    private Guid? _dragReorderSelectedModelId;

    // 標註剪貼簿與瀏覽模式文字框選狀態
    private PageAnnotation? _copiedAnnotation;
    private bool _isSelectingText;
    private PageViewHost? _textSelectionHost;
    private Point _textSelectionStartPoint;
    private Rectangle? _textSelectionRectElement;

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
    private ZoomAnchor? _pendingZoomAnchor;
    private (double Horizontal, double Vertical)? _pendingScrollTargetOffset;
    private bool _isPendingScrollTargetQueued;

    public MainWindow(
        MainViewModel viewModel,
        IPdfRenderService renderService,
        IPageMosaicService pageMosaicService,
        IPdfOcrService pdfOcrService,
        IPdfTextService pdfTextService,
        IResourceService resourceService,
        IDialogService dialogService,
        IPdfPasswordStore passwordStore,
        ILogger<MainWindow> logger)
    {
        InitializeComponent();

        _viewModel = viewModel;
        _renderService = renderService;
        _pageMosaicService = pageMosaicService;
        _pdfOcrService = pdfOcrService;
        _pdfTextService = pdfTextService;
        _resourceService = resourceService;
        _dialogService = dialogService;
        _passwordStore = passwordStore;
        _logger = logger;

        Title = _resourceService.GetString("AppTitle");
        _appWindow = WindowStateHelper.GetAppWindow(this);
        WindowStateHelper.ConfigureWindowIcon(_appWindow);
        _appWindow.Closing += AppWindow_Closing;
        var hwnd = WindowNative.GetWindowHandle(this);
        _dialogService.Initialize(hwnd, () => Content?.XamlRoot);

        _viewModel.PropertyChanged += ViewModel_PropertyChanged;
        _viewModel.Documents.CollectionChanged += (_, _) => SyncDocumentTabs();
        _viewModel.RecentFiles.CollectionChanged += (_, _) => RefreshRecentFilesUi();
        PageBrowserPanel.AddHandler(
            UIElement.PointerWheelChangedEvent,
            new PointerEventHandler(PageBrowserPanel_PointerWheelChanged),
            handledEventsToo: true);
        Activated += (_, args) =>
        {
            if (args.WindowActivationState == WindowActivationState.Deactivated)
            {
                EndPanning();
            }
        };

        if (Content is FrameworkElement root)
        {
            // 移到不同 DPI 的螢幕或變更顯示縮放時，需依新比例重新渲染頁面
            root.Loaded += (_, _) => root.XamlRoot.Changed += (_, _) => ScheduleVisiblePagesRender();
        }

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
                await OpenDocumentWithPasswordPromptAsync(filePath);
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
            or AnnotationKind.Highlight
            or AnnotationKind.Underline
            or AnnotationKind.Strikethrough
            or AnnotationKind.Watermark;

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

            _mosaicIntensityOptions.Clear();
            var mosaicPresetLabels = new (double Size, string Key)[]
            {
                (4.0, "MosaicIntensityFine"),
                (6.0, "MosaicIntensitySmall"),
                (8.0, "MosaicIntensityMedium"),
                (12.0, "MosaicIntensityLarge"),
                (16.0, "MosaicIntensityCoarse"),
                (22.0, "MosaicIntensityExtraCoarse")
            };
            foreach (var (size, key) in mosaicPresetLabels)
            {
                var label = $"{_resourceService.GetString(key)} ({size:0})";
                _mosaicIntensityOptions.Add(new MosaicIntensityOption(size, label));
            }

            MosaicBlockSizeComboBox.ItemsSource = _mosaicIntensityOptions;
            MosaicBlockSizeComboBox.SelectedItem = FindClosestMosaicOption(_viewModel.SelectedMosaicBlockSize);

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
            await RestoreAfterCrashAsync();
            if (_viewModel.Settings.RememberBrowsingState)
            {
                await _viewModel.RestoreBrowsingSessionAsync();
            }

            _viewModel.CleanupStaleHistoryBackups();
            StartRecoveryAutoSave();
            RefreshRecentFilesUi();
            UpdateUiState();

            // 啟動檔案在建構函式返回後才排入；等視窗載入完成再讀取，避免初始化較快時漏開
            await WaitForXamlRootAsync();
            if (_queuedStartupFiles.Count > 0)
            {
                var filesToOpen = _queuedStartupFiles.ToList();
                _queuedStartupFiles.Clear();
                foreach (var filePath in filesToOpen)
                {
                    await OpenDocumentWithPasswordPromptAsync(filePath);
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

        args.Cancel = true;

        // 連按關閉時只處理第一次，避免同時開啟兩個對話框
        // 復原詢問尚未完成前關閉會清掉復原檔，因此一併忽略
        if (_isClosingInProgress || _isRecoveryPending)
        {
            return;
        }

        if (_viewModel.IsBusy)
        {
            _viewModel.ShowInfo(_resourceService.GetString("InfoBusyCannotClose"));
            return;
        }

        _isClosingInProgress = true;
        try
        {
            WindowStateHelper.CaptureWindowState(_appWindow, _viewModel.Settings);

            var sessionSaved = false;
            if (_viewModel.Settings.RememberBrowsingState)
            {
                CaptureActiveReadingPosition();
                sessionSaved = await _viewModel.SaveBrowsingSessionAsync();
                if (!sessionSaved && _viewModel.HasAnyUnsavedDocuments)
                {
                    _viewModel.ShowError(_resourceService.GetString("ErrorSessionSaveFailed"));
                }
            }

            if (!sessionSaved)
            {
                foreach (var doc in _viewModel.Documents.Where(d => d.IsDirty).ToList())
                {
                    if (!await ConfirmUnsavedChangesAsync(doc))
                    {
                        return;
                    }
                }

                // 舊的瀏覽狀態已過時，避免下次啟動還原成較早的內容
                _viewModel.ClearBrowsingSession();
            }

            await _viewModel.SaveSettingsAsync();
            _recoveryTimer?.Stop();
            await _viewModel.DiscardRecoveryAsync();
            _viewModel.CleanupHistoryBackups();
            _infoBarAutoHideTimer?.Stop();
            _printHelper?.Dispose();
            _printHelper = null;
            _allowCloseWithoutPrompt = true;
            Close();
        }
        catch (Exception ex)
        {
            // 任何一步失敗都保留視窗，避免遺失尚未儲存的內容
            _logger.LogError(ex, "關閉視窗時發生錯誤。");
        }
        finally
        {
            _isClosingInProgress = false;
        }
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(MainViewModel.ActiveDocument):
                EndPanning();
                ResetSearchState();
                ClearAnnotationSelection(renderPrevious: false);
                ClearDirectTextSelection();
                AttachActiveDocument(_viewModel.ActiveDocument);
                SyncDocumentTabs();
                UpdateUiState();
                _ = RebuildPageHostsAsync(
                    scrollToSelectedPage: true,
                    renderThumbnailsAfter: true,
                    restoreReadingPosition: true);
                ApplyDocumentViewMode();
                break;

            case nameof(MainViewModel.IsSidebarOpen):
                ApplySidebarVisibility();
                break;

            case nameof(MainViewModel.ViewMode):
                if (_viewModel.IsPageBrowserMode)
                {
                    ClearDirectTextSelection();
                }

                ApplyDocumentViewMode();
                UpdateViewportCursor();
                break;

            case nameof(MainViewModel.PageBrowserZoomFactor):
                UpdateUiState();
                ApplyPageBrowserZoom(scheduleThumbnailRefresh: true);
                break;

            case nameof(MainViewModel.IsBusy):
                LoadingOverlay.Visibility = _viewModel.IsBusy ? Visibility.Visible : Visibility.Collapsed;
                UpdateBusyOverlay();
                break;

            case nameof(MainViewModel.IsOperationRunning):
            case nameof(MainViewModel.BusyMessage):
            case nameof(MainViewModel.BusyProgress):
            case nameof(MainViewModel.IsBusyProgressIndeterminate):
            case nameof(MainViewModel.CanCancelOperation):
                UpdateBusyOverlay();
                break;

            case nameof(MainViewModel.StatusMessage):
                StatusMessageText.Text = _viewModel.StatusMessage;
                break;

            case nameof(MainViewModel.SelectedToolMode):
                EndPanning();
                if (!_viewModel.IsBrowseMode)
                {
                    ClearAnnotationSelection();
                }

                if (!_viewModel.IsSelectTextMode)
                {
                    ClearDirectTextSelection();
                }

                UpdateToolToggleState();
                UpdateViewportCursor();
                break;

            case nameof(MainViewModel.IsInfoBarOpen):
            case nameof(MainViewModel.InfoBarMessage):
            case nameof(MainViewModel.IsInfoBarError):
            case nameof(MainViewModel.InfoBarSequence):
                UpdateStatusInfoBar();
                break;
        }
    }

    private void UpdateBusyOverlay()
    {
        var running = _viewModel.IsOperationRunning;
        BusyMessageText.Text = running ? _viewModel.BusyMessage : _resourceService.GetString("BusyDefault");
        BusyProgressBar.Visibility = ToVisibility(running && !_viewModel.IsBusyProgressIndeterminate);
        BusyProgressBar.Value = _viewModel.BusyProgress;
        BusyCancelButton.Visibility = ToVisibility(running && _viewModel.CanCancelOperation);

        // 作業期間停用選單與工具列（含快速鍵），避免同時變更文件
        MainMenuBar.IsEnabled = !running;
        MainCommandBar.IsEnabled = !running;
        DocumentTabView.IsEnabled = !running;
    }

    private void BusyCancel_Click(object sender, RoutedEventArgs e) => _viewModel.CancelOperation();

    private void UpdateStatusInfoBar()
    {
        StatusInfoBar.Message = _viewModel.InfoBarMessage ?? string.Empty;
        StatusInfoBar.Severity = _viewModel.IsInfoBarError
            ? InfoBarSeverity.Error
            : InfoBarSeverity.Success;
        StatusInfoBar.IsOpen = _viewModel.IsInfoBarOpen;

        if (_viewModel.IsInfoBarOpen)
        {
            if (!_isPointerOverInfoBar)
            {
                ScheduleInfoBarAutoHide();
            }
        }
        else
        {
            _infoBarAutoHideTimer?.Stop();
            _isPointerOverInfoBar = false;
        }
    }

    private void ScheduleInfoBarAutoHide()
    {
        if (_infoBarAutoHideTimer is null)
        {
            _infoBarAutoHideTimer = DispatcherQueue.CreateTimer();
            _infoBarAutoHideTimer.IsRepeating = false;
            _infoBarAutoHideTimer.Tick += (_, _) => _viewModel.CloseNotification();
        }

        _infoBarAutoHideTimer.Stop();
        _infoBarAutoHideTimer.Interval = _viewModel.IsInfoBarError
            ? InfoBarErrorAutoHideDelay
            : InfoBarAutoHideDelay;
        _infoBarAutoHideTimer.Start();
    }

    private void AttachActiveDocument(DocumentTabViewModel? document)
    {
        if (_subscribedDocument is not null)
        {
            _subscribedDocument.PropertyChanged -= ActiveDocument_PropertyChanged;

            // 背景分頁不保留縮圖，切回時再渲染
            if (!ReferenceEquals(_subscribedDocument, document))
            {
                foreach (var page in _subscribedDocument.Pages)
                {
                    page.ThumbnailImage = null;
                }
            }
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
            CancelPendingReadingPositionRestore();
            ThumbnailListView.ItemsSource = null;
            PageBrowserGridView.ItemsSource = null;
            _pageHosts.Clear();
            PagesStackPanel.Children.Clear();
        }

        _annotationImageCache.Clear();
        _outlineSourcePath = null;
        OutlineTreeView.RootNodes.Clear();
        _ = RefreshOutlineAsync();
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
                ToolTipService.SetToolTip(item, GetTabToolTip(doc));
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
                ToolTipService.SetToolTip(tabItem, GetTabToolTip(document));
                break;
            }
        }
    }

    private static string? GetTabToolTip(DocumentTabViewModel document) =>
        string.IsNullOrWhiteSpace(document.FilePath) ? null : document.FilePath;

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
        MenuToolsSelectTextItem.IsEnabled = hasDoc;
        MenuToolsTextItem.IsEnabled = hasDoc;
        MenuToolsHighlightItem.IsEnabled = hasDoc;
        MenuToolsWhiteoutItem.IsEnabled = hasDoc;
        MenuToolsInkItem.IsEnabled = hasDoc;
        MenuToolsRectangleItem.IsEnabled = hasDoc;
        MenuToolsEllipseItem.IsEnabled = hasDoc;
        MenuToolsMosaicItem.IsEnabled = hasDoc;
        MenuToolsOcrRegionItem.IsEnabled = hasDoc;
        MenuToolsOcrPageItem.IsEnabled = hasDoc;
        MenuToolsOcrDocumentItem.IsEnabled = hasDoc;
        MenuWatermarkItem.IsEnabled = hasDoc;
        MenuPageNumbersItem.IsEnabled = hasDoc;
        MenuImageItem.IsEnabled = hasDoc;
        MenuExportFlattenedItem.IsEnabled = hasDoc;
        MenuExportImage.IsEnabled = hasDoc;
        MenuExportTextItem.IsEnabled = hasDoc;
        MenuPrint.IsEnabled = hasDoc;
        MenuPrintCurrentItem.IsEnabled = hasDoc;
        MenuPrintAllItem.IsEnabled = hasDoc;
        MenuFindItem.IsEnabled = hasDoc;
        MenuExportRedactedItem.IsEnabled = hasDoc;
        MenuFitWidthItem.IsEnabled = hasDoc;
        MenuFitPageItem.IsEnabled = hasDoc;
        MenuGoToPageItem.IsEnabled = hasDoc;
        FitWidthButton.IsEnabled = hasDoc;
        PageJumpButton.IsEnabled = hasDoc;
        MenuCopyPageTextItem.IsEnabled = hasDoc;
        UpdateTextSelectionMenuState();
        CopyPageTextButton.IsEnabled = hasDoc;
        MenuCopyAnnotationItem.IsEnabled = hasDoc && _selectedAnnotationId.HasValue;
        MenuPasteAnnotationItem.IsEnabled = hasDoc && _copiedAnnotation is not null;

        ToolbarSaveButton.IsEnabled = hasDoc;
        ToolbarBrowseToggle.IsEnabled = hasDoc;
        ToolbarSelectTextToggle.IsEnabled = hasDoc;
        ToolbarTextToggle.IsEnabled = hasDoc;
        ToolbarHighlightToggle.IsEnabled = hasDoc;
        ToolbarInkToggle.IsEnabled = hasDoc;
        ToolbarRectangleToggle.IsEnabled = hasDoc;
        ToolbarEllipseToggle.IsEnabled = hasDoc;
        ToolbarMosaicToggle.IsEnabled = hasDoc;
        ToolbarWhiteoutToggle.IsEnabled = hasDoc;
        ToolbarOcrToggle.IsEnabled = hasDoc;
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
        ZoomPercentButton.IsEnabled = hasDoc;

        PageIndicatorText.Text = doc is not null ? $"{doc.CurrentPageNumber} / {doc.PageCount}" : "0 / 0";
        ZoomPercentText.Text = isPageBrowser
            ? _viewModel.PageBrowserZoomPercentText
            : doc?.ZoomPercentText ?? "100%";
        var zoomResetLabel = _resourceService.GetString("ZoomResetLabel");
        AutomationProperties.SetName(ZoomPercentButton, zoomResetLabel);
        ToolTipService.SetToolTip(ZoomPercentButton, zoomResetLabel);
        StatusMessageText.Text = _viewModel.StatusMessage;
        UpdateViewModeToggleVisual();

        UpdateToolToggleState();
        UpdateViewportCursor();
    }

    private void UpdateToolToggleState()
    {
        ToolbarBrowseToggle.IsChecked = _viewModel.IsBrowseMode;
        ToolbarSelectTextToggle.IsChecked = _viewModel.IsSelectTextMode;
        ToolbarTextToggle.IsChecked = _viewModel.IsTextMode;
        ToolbarHighlightToggle.IsChecked = _viewModel.IsHighlightMode;
        ToolbarWhiteoutToggle.IsChecked = _viewModel.IsWhiteoutMode;
        ToolbarInkToggle.IsChecked = _viewModel.IsInkMode;
        ToolbarRectangleToggle.IsChecked = _viewModel.IsRectangleMode;
        ToolbarEllipseToggle.IsChecked = _viewModel.IsEllipseMode;
        ToolbarMosaicToggle.IsChecked = _viewModel.IsMosaicMode;
        ToolbarOcrToggle.IsChecked = _viewModel.IsOcrMode;

        var isPageBrowser = _viewModel.IsPageBrowserMode && _viewModel.HasActiveDocument;
        var selectedInfo = GetSelectedAnnotation();
        var hasSelectedAnnotation = selectedInfo is not null;
        var features = AnnotationStyleResolver.Resolve(_viewModel.SelectedToolMode, selectedInfo?.Annotation.Kind);
        var showColor = !isPageBrowser && features.HasFlag(AnnotationStyleFeatures.Color);
        var showFont = !isPageBrowser && (features.HasFlag(AnnotationStyleFeatures.Font) || features.HasFlag(AnnotationStyleFeatures.Bold));
        var showStroke = !isPageBrowser && features.HasFlag(AnnotationStyleFeatures.Stroke);
        var showMosaicIntensity = !isPageBrowser && features.HasFlag(AnnotationStyleFeatures.MosaicIntensity);
        var showEditText = !isPageBrowser && selectedInfo?.Annotation.Kind == AnnotationKind.Text;
        var showEditWatermark = !isPageBrowser && selectedInfo?.Annotation.Kind == AnnotationKind.Watermark;
        var showReplaceImage = !isPageBrowser && selectedInfo?.Annotation.Kind == AnnotationKind.Image;
        var hasAnnotationActions = showEditText || showEditWatermark || showReplaceImage;

        ColorStyleContainer.Visibility = ToVisibility(showColor);
        FontStyleContainer.Visibility = ToVisibility(showFont);
        StrokeStyleContainer.Visibility = ToVisibility(showStroke);
        MosaicStyleContainer.Visibility = ToVisibility(showMosaicIntensity);
        AnnotationActionsContainer.Visibility = ToVisibility(hasAnnotationActions);

        ColorStyleSeparator.Visibility = ToVisibility(showColor);
        FontStyleSeparator.Visibility = ToVisibility(showFont);
        StrokeStyleSeparator.Visibility = ToVisibility(showStroke);
        MosaicStyleSeparator.Visibility = ToVisibility(showMosaicIntensity);
        AnnotationActionsSeparator.Visibility = ToVisibility(hasAnnotationActions);

        ToolbarDeleteAnnotationButton.IsEnabled = hasSelectedAnnotation && !isPageBrowser;
        EditSelectedTextButton.Visibility = ToVisibility(showEditText);
        EditSelectedWatermarkButton.Visibility = ToVisibility(showEditWatermark);
        ReplaceSelectedImageButton.Visibility = ToVisibility(showReplaceImage);
    }

    private MosaicIntensityOption FindClosestMosaicOption(double blockSizePoints)
    {
        return _mosaicIntensityOptions
            .OrderBy(o => Math.Abs(o.BlockSizePoints - blockSizePoints))
            .First();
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
        if (showSidebar)
        {
            _ = RenderAllThumbnailsAsync();
        }
        else if (!_viewModel.IsPageBrowserMode)
        {
            CancelThumbnailRender();
        }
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
            ApplyPageBrowserZoom(scheduleThumbnailRefresh: false);
            SyncPageBrowserSelection(scrollIntoView: true);
            _ = RenderAllThumbnailsAsync();
            return;
        }

        var pageIndex = doc.SelectedPageIndex;
        if (pageIndex < 0)
        {
            return;
        }

        BeginRestoreReadingPosition(doc, disableAnimation: true);
        _ = RenderVisiblePagesAsync();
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
}
