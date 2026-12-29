using System.Collections.ObjectModel;
using Com.Mark.SimplePdfEditor.Helpers;
using Com.Mark.SimplePdfEditor.Models;
using Com.Mark.SimplePdfEditor.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Com.Mark.SimplePdfEditor.ViewModels;

public sealed partial class MainViewModel : ObservableObject
{
    private readonly IPdfEditService _pdfEditService;
    private readonly IPdfRenderService _pdfRenderService;
    private readonly ISettingsService _settingsService;
    private readonly IFileAssociationService _fileAssociationService;
    private readonly IResourceService _resourceService;
    private readonly IPdfTextService _pdfTextService;
    private readonly IAnnotationStore _annotationStore;
    private readonly IPageExportService _pageExportService;
    private readonly IDocumentTextExportService? _documentTextExportService;
    private readonly IPdfPasswordStore? _passwordStore;
    private readonly IBrowsingSessionService? _browsingSessionService;
    private readonly AppOptions _options;
    private readonly ILogger<MainViewModel> _logger;

    public MainViewModel(
        IPdfEditService pdfEditService,
        IPdfRenderService pdfRenderService,
        ISettingsService settingsService,
        IFileAssociationService fileAssociationService,
        IResourceService resourceService,
        IPdfTextService pdfTextService,
        IAnnotationStore annotationStore,
        IPageExportService pageExportService,
        IOptions<AppOptions> options,
        ILogger<MainViewModel> logger,
        IPdfPasswordStore? passwordStore = null,
        IBrowsingSessionService? browsingSessionService = null,
        IDocumentTextExportService? documentTextExportService = null,
        IRecoveryStore? recoveryStore = null)
    {
        _recoveryStore = recoveryStore;
        _pdfEditService = pdfEditService;
        _pdfRenderService = pdfRenderService;
        _settingsService = settingsService;
        _fileAssociationService = fileAssociationService;
        _resourceService = resourceService;
        _pdfTextService = pdfTextService;
        _annotationStore = annotationStore;
        _pageExportService = pageExportService;
        _documentTextExportService = documentTextExportService;
        _passwordStore = passwordStore;
        _browsingSessionService = browsingSessionService;
        _options = options.Value;
        _logger = logger;
        StatusMessage = _resourceService.GetString("StatusReady");
    }

    public ObservableCollection<DocumentTabViewModel> Documents { get; } = [];

    public ObservableCollection<RecentFileItem> RecentFiles { get; } = [];

    public UserSettings Settings { get; private set; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasActiveDocument))]
    [NotifyPropertyChangedFor(nameof(IsEmptyState))]
    public partial DocumentTabViewModel? ActiveDocument { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBrowseMode))]
    [NotifyPropertyChangedFor(nameof(IsSelectTextMode))]
    [NotifyPropertyChangedFor(nameof(IsTextMode))]
    [NotifyPropertyChangedFor(nameof(IsHighlightMode))]
    [NotifyPropertyChangedFor(nameof(IsWhiteoutMode))]
    [NotifyPropertyChangedFor(nameof(IsInkMode))]
    [NotifyPropertyChangedFor(nameof(IsRectangleMode))]
    [NotifyPropertyChangedFor(nameof(IsEllipseMode))]
    [NotifyPropertyChangedFor(nameof(IsMosaicMode))]
    [NotifyPropertyChangedFor(nameof(IsOcrMode))]
    [NotifyPropertyChangedFor(nameof(IsAnnotationToolActive))]
    public partial EditorToolMode SelectedToolMode { get; set; } = EditorToolMode.Browse;

    [ObservableProperty]
    public partial string SelectedColorHex { get; set; } = "#FFD32F2F";

    [ObservableProperty]
    public partial double SelectedFontSize { get; set; } = 14.0;

    [ObservableProperty]
    public partial bool SelectedIsBold { get; set; }

    [ObservableProperty]
    public partial double SelectedStrokeThickness { get; set; } = 2.5;

    [ObservableProperty]
    public partial double SelectedMosaicBlockSize { get; set; } = MosaicHelper.DefaultBlockSizePoints;

    [ObservableProperty]
    public partial bool IsSidebarOpen { get; set; } = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPageBrowserMode))]
    [NotifyPropertyChangedFor(nameof(IsStandardViewMode))]
    public partial DocumentViewMode ViewMode { get; set; } = DocumentViewMode.Standard;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageBrowserZoomPercentText))]
    public partial double PageBrowserZoomFactor { get; set; } = PageBrowserZoomHelper.DefaultZoom;

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial string StatusMessage { get; set; }

    [ObservableProperty]
    public partial string? InfoBarMessage { get; set; }

    [ObservableProperty]
    public partial bool IsInfoBarOpen { get; set; }

    [ObservableProperty]
    public partial bool IsInfoBarError { get; set; }

    [ObservableProperty]
    public partial int InfoBarSequence { get; set; }

    public bool HasActiveDocument => ActiveDocument is not null;

    public bool IsEmptyState => ActiveDocument is null;

    public bool IsPageBrowserMode => ViewMode == DocumentViewMode.PageBrowser;

    public bool IsStandardViewMode => ViewMode == DocumentViewMode.Standard;

    public string PageBrowserZoomPercentText => $"{Math.Round(PageBrowserZoomFactor * 100)}%";

    public bool IsBrowseMode => SelectedToolMode == EditorToolMode.Browse;

    public bool IsSelectTextMode => SelectedToolMode == EditorToolMode.SelectText;

    public bool IsTextMode => SelectedToolMode == EditorToolMode.Text;

    public bool IsHighlightMode => SelectedToolMode == EditorToolMode.Highlight;

    public bool IsWhiteoutMode => SelectedToolMode == EditorToolMode.Whiteout;

    public bool IsInkMode => SelectedToolMode == EditorToolMode.Ink;

    public bool IsRectangleMode => SelectedToolMode == EditorToolMode.Rectangle;

    public bool IsEllipseMode => SelectedToolMode == EditorToolMode.Ellipse;

    public bool IsMosaicMode => SelectedToolMode == EditorToolMode.Mosaic;

    public bool IsOcrMode => SelectedToolMode == EditorToolMode.Ocr;

    public double MinZoom => _options.MinZoom;

    public double MaxZoom => _options.MaxZoom;

    public bool IsAnnotationToolActive => SelectedToolMode is not (EditorToolMode.Browse or EditorToolMode.SelectText);

    public bool HasAnyUnsavedDocuments => Documents.Any(d => d.IsDirty);

    public bool IsPdfAssociated => _fileAssociationService.IsPdfAssociated();

    partial void OnSelectedToolModeChanged(EditorToolMode value)
    {
        if (value != EditorToolMode.Browse && ViewMode == DocumentViewMode.PageBrowser)
        {
            ViewMode = DocumentViewMode.Standard;
        }
    }

    partial void OnViewModeChanged(DocumentViewMode value)
    {
        if (value == DocumentViewMode.PageBrowser && SelectedToolMode != EditorToolMode.Browse)
        {
            SelectedToolMode = EditorToolMode.Browse;
        }
    }

    public void SelectTool(EditorToolMode mode)
    {
        if (ViewMode == DocumentViewMode.PageBrowser)
        {
            ViewMode = DocumentViewMode.Standard;
        }

        SelectedToolMode = mode;
    }

    public bool RegisterPdfAssociation()
    {
        try
        {
            _fileAssociationService.RegisterPdfAssociation();
            ShowInfo(_resourceService.GetString("StatusFileAssocRegistered"));
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "註冊檔案關聯失敗。");
            ShowError(_resourceService.Format("ErrorFileAssocFailed", ex.Message));
            return false;
        }
    }

    public bool UnregisterPdfAssociation()
    {
        try
        {
            _fileAssociationService.UnregisterPdfAssociation();
            ShowInfo(_resourceService.GetString("StatusFileAssocUnregistered"));
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "解除檔案關聯失敗。");
            ShowError(_resourceService.Format("ErrorFileAssocFailed", ex.Message));
            return false;
        }
    }

    public void OpenWindowsDefaultAppsSettings()
    {
        try
        {
            _fileAssociationService.OpenWindowsDefaultAppsSettings();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "開啟預設應用程式設定失敗。");
            ShowError(_resourceService.Format("ErrorFileAssocFailed", ex.Message));
        }
    }

    public async Task InitializeAsync()
    {
        Settings = await _settingsService.LoadAsync();
        IsSidebarOpen = Settings.IsSidebarOpen;
        RefreshRecentFiles();
    }

    public async Task SaveSettingsAsync()
    {
        Settings.IsSidebarOpen = IsSidebarOpen;
        await _settingsService.SaveAsync(Settings);
    }

    public async Task RestoreBrowsingSessionAsync(CancellationToken cancellationToken = default)
    {
        if (!Settings.RememberBrowsingState || _browsingSessionService is null)
        {
            return;
        }

        var session = await _browsingSessionService.LoadAsync(cancellationToken);
        HistoryBackupStore.DeleteUnreferenced(session?.Tabs
            .SelectMany(t => t.Pages ?? [])
            .Select(p => p.SourceFilePath)
            .OfType<string>()
            .Where(HistoryBackupStore.IsBackup)
            .Concat(Documents.SelectMany(d => d.GetBackupPaths()))
            .ToList() ?? Documents.SelectMany(d => d.GetBackupPaths()).ToList());
        if (session is null || session.Tabs.Count == 0)
        {
            return;
        }

        IsBusy = true;
        try
        {
            DocumentTabViewModel? activeTab = null;
            for (var i = 0; i < session.Tabs.Count; i++)
            {
                var tabState = session.Tabs[i];
                if (string.IsNullOrWhiteSpace(tabState.FilePath)
                    || !File.Exists(tabState.FilePath)
                    || tabState.Pages is null
                    || tabState.Pages.Count == 0
                    || Documents.Any(d => string.Equals(d.FilePath, tabState.FilePath, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                var tab = CreateRestoredTab(tabState);
                Documents.Add(tab);
                if (i == session.ActiveTabIndex)
                {
                    activeTab = tab;
                }
            }

            if (Documents.Count > 0)
            {
                ViewMode = session.ViewMode;
                PageBrowserZoomFactor = PageBrowserZoomHelper.ClampZoom(session.PageBrowserZoomFactor);
                ActiveDocument = activeTab ?? Documents[0];
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "還原瀏覽狀態失敗。");
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>依設定寫入瀏覽狀態；回傳 false 代表目前內容並未保存下來。</summary>
    public async Task<bool> SaveBrowsingSessionAsync(CancellationToken cancellationToken = default)
    {
        if (_browsingSessionService is null)
        {
            return false;
        }

        if (!Settings.RememberBrowsingState)
        {
            _browsingSessionService.Clear();
            return false;
        }

        var tabs = Documents.Select(CreateSessionTab).ToList();

        var session = new BrowsingSessionState
        {
            ActiveTabIndex = ActiveDocument is not null ? Documents.IndexOf(ActiveDocument) : -1,
            ViewMode = ViewMode,
            PageBrowserZoomFactor = PageBrowserZoomFactor,
            Tabs = tabs
        };

        return await _browsingSessionService.SaveAsync(session, cancellationToken);
    }

    public void ClearBrowsingSession() => _browsingSessionService?.Clear();

    private static BrowsingSessionTab CreateSessionTab(DocumentTabViewModel doc) => new()
    {
        FilePath = doc.FilePath,
        SelectedPageIndex = doc.SelectedPageIndex,
        ZoomFactor = doc.ZoomFactor,
        IsDirty = doc.IsDirty,
        ScrollAnchorPageIndex = doc.ScrollAnchorPageIndex,
        ScrollAnchorNormalizedX = doc.ScrollAnchorNormalizedX,
        ScrollAnchorNormalizedY = doc.ScrollAnchorNormalizedY,
        Pages = doc.GetPageModels().Select(page => page.Clone()).ToList()
    };

    private DocumentTabViewModel CreateRestoredTab(BrowsingSessionTab tabState)
    {
        var tab = new DocumentTabViewModel(tabState.FilePath, tabState.Pages, _options.DefaultZoom);
        tab.ZoomFactor = double.IsFinite(tabState.ZoomFactor)
            ? Math.Clamp(tabState.ZoomFactor, _options.MinZoom, _options.MaxZoom)
            : _options.DefaultZoom;
        tab.SelectedPageIndex = Math.Clamp(tabState.SelectedPageIndex, 0, tab.PageCount - 1);
        tab.ScrollAnchorPageIndex = tabState.ScrollAnchorPageIndex >= 0 && tabState.ScrollAnchorPageIndex < tab.PageCount
            ? tabState.ScrollAnchorPageIndex
            : -1;
        tab.ScrollAnchorNormalizedX = double.IsFinite(tabState.ScrollAnchorNormalizedX)
            ? Math.Clamp(tabState.ScrollAnchorNormalizedX, 0.0, 1.0)
            : 0.0;
        tab.ScrollAnchorNormalizedY = double.IsFinite(tabState.ScrollAnchorNormalizedY)
            ? Math.Clamp(tabState.ScrollAnchorNormalizedY, 0.0, 1.0)
            : 0.0;
        tab.IsDirty = tabState.IsDirty;
        return tab;
    }

    public Task<DocumentTabViewModel?> OpenDocumentAsync(string filePath, CancellationToken cancellationToken = default) =>
        OpenDocumentAsync(filePath, passwordPrompt: null, cancellationToken);

    public async Task<DocumentTabViewModel?> OpenDocumentAsync(
        string filePath,
        Func<string, bool, Task<string?>>? passwordPrompt,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            return null;
        }

        var existing = Documents.FirstOrDefault(
            d => string.Equals(d.FilePath, filePath, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            ActiveDocument = existing;
            return existing;
        }

        IsBusy = true;
        try
        {
            var pages = await LoadPagesWithPasswordAsync(filePath, passwordPrompt, cancellationToken);
            if (pages is null)
            {
                return null;
            }

            var restoredEditable = await _annotationStore.ApplyToPagesAsync(filePath, pages, cancellationToken);
            var tab = new DocumentTabViewModel(filePath, pages, _options.DefaultZoom);
            Documents.Add(tab);
            ActiveDocument = tab;
            AddRecentFile(filePath);
            StatusMessage = restoredEditable
                ? $"{tab.FileName}（共 {tab.PageCount} 頁，已還原可編輯標註）"
                : $"{tab.FileName}（共 {tab.PageCount} 頁）";
            CloseNotification();
            return tab;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "開啟 PDF 失敗：{FilePath}", filePath);
            ShowError(_resourceService.Format("ErrorOpenFailed", ex.Message));
            return null;
        }
        finally
        {
            IsBusy = IsOperationRunning;
        }
    }

    /// <summary>載入頁面，需要密碼時反覆詢問；使用者取消時回傳 null。</summary>
    private async Task<IReadOnlyList<PdfPageModel>?> LoadPagesWithPasswordAsync(
        string filePath,
        Func<string, bool, Task<string?>>? passwordPrompt,
        CancellationToken cancellationToken)
    {
        while (true)
        {
            try
            {
                return await _pdfEditService.LoadPagesAsync(filePath, cancellationToken);
            }
            catch (PdfPasswordRequiredException ex) when (passwordPrompt is not null && _passwordStore is not null)
            {
                IsBusy = false;
                var password = await passwordPrompt(filePath, ex.IsIncorrectPassword);
                if (password is null)
                {
                    _passwordStore.RemovePassword(filePath);
                    return null;
                }

                _passwordStore.SetPassword(filePath, password);
                _pdfRenderService.InvalidateFile(filePath);
                _pdfTextService.InvalidateFile(filePath);
                IsBusy = true;
            }
        }
    }

    public async Task<bool> SaveDocumentAsync(
        DocumentTabViewModel document,
        string? targetPath = null,
        CancellationToken cancellationToken = default,
        bool? flattenAnnotations = null,
        bool updateDocument = true)
    {
        var outputPath = string.IsNullOrWhiteSpace(targetPath) ? document.FilePath : targetPath;
        if (string.IsNullOrWhiteSpace(outputPath))
        {
            return false;
        }

        var flatten = flattenAnnotations ?? !Settings.PreserveEditableAnnotations;
        using var operation = BeginOperation("BusySaving", cancellationToken);
        string? backupPath = null;
        var saved = false;
        try
        {
            var pagesToSave = document.GetPageModels();

            // 即將覆寫復原紀錄仍在使用的檔案時，先備份
            if (updateDocument && File.Exists(outputPath) && document.HistoryReferences(outputPath))
            {
                backupPath = HistoryBackupStore.Create(outputPath);
                _passwordStore?.SetPassword(backupPath, _passwordStore.GetPassword(outputPath));
            }

            var result = await _pdfEditService.SaveDocumentAsync(pagesToSave, outputPath, operation.Token, flatten, operation.Progress);

            // 檔案已寫入，後續重新載入不可再取消
            CanCancelOperation = false;
            saved = true;
            _pdfRenderService.InvalidateFile(outputPath);
            _pdfTextService.InvalidateFile(outputPath);

            // 可編輯標註已直接內嵌於 PDF 檔案中，清理舊版旁檔避免重複與不同步
            _annotationStore.DeleteSidecar(outputPath);

            if (!updateDocument)
            {
                ShowInfo(_resourceService.GetString(flatten ? "StatusSavedFlattened" : "StatusSaved"));
                return true;
            }

            var reloadedPages = await _pdfEditService.LoadPagesAsync(outputPath, CancellationToken.None);
            if (!flatten)
            {
                for (var i = 0; i < reloadedPages.Count && i < pagesToSave.Count; i++)
                {
                    reloadedPages[i].Annotations.Clear();
                    reloadedPages[i].Annotations.AddRange(pagesToSave[i].Annotations.Select(a => a.Clone()));
                }
            }

            document.MarkSaved(outputPath, reloadedPages, outputPath, backupPath);
            backupPath = null;
            AddRecentFile(outputPath);
            var hasCover = pagesToSave.Any(p => p.Annotations.Any(
                a => a.Kind is AnnotationKind.Whiteout or AnnotationKind.Mosaic));
            var message = _resourceService.GetString(
                hasCover ? "StatusSavedCoverWarning" : flatten ? "StatusSavedFlattened" : "StatusSavedEditable");
            if (result.FormFieldsLost)
            {
                message = $"{message} {_resourceService.GetString("StatusSavedFormFieldsLost")}";
            }

            ShowInfo(message);
            StatusMessage = $"{document.FileName}（{_resourceService.GetString("StatusSaved")}）";
            return true;
        }
        catch (OperationCanceledException)
        {
            ShowCancelled();
            return false;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "儲存 PDF 失敗：{OutputPath}", outputPath);
            ShowError(_resourceService.Format("ErrorSaveFailed", ex.Message));
            return false;
        }
        finally
        {
            if (backupPath is not null && !saved)
            {
                HistoryBackupStore.Delete(backupPath);
            }

        }
    }

    public async Task<bool> ExportRedactedPdfAsync(
        string outputPath,
        CancellationToken cancellationToken = default)
    {
        var document = ActiveDocument;
        if (document is null || string.IsNullOrWhiteSpace(outputPath))
        {
            return false;
        }

        using var operation = BeginOperation("BusyExporting", cancellationToken);
        try
        {
            await _pageExportService.ExportRedactedPdfAsync(document.GetPageModels(), outputPath, operation.Token, operation.Progress);
            _pdfRenderService.InvalidateFile(outputPath);
            _pdfTextService.InvalidateFile(outputPath);
            _annotationStore.DeleteSidecar(outputPath);
            ShowInfo(_resourceService.GetString("StatusExportedRedacted"));
            return true;
        }
        catch (OperationCanceledException)
        {
            ShowCancelled();
            return false;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "安全塗黑匯出失敗：{OutputPath}", outputPath);
            ShowError(_resourceService.Format("ErrorSaveFailed", ex.Message));
            return false;
        }
    }

    public async Task<bool> ExportFlattenedPdfAsync(
        string outputPath,
        CancellationToken cancellationToken = default)
    {
        var document = ActiveDocument;
        if (document is null || string.IsNullOrWhiteSpace(outputPath))
        {
            return false;
        }

        using var operation = BeginOperation("BusyExporting", cancellationToken);
        try
        {
            await _pdfEditService.SaveDocumentAsync(
                document.GetPageModels(),
                outputPath,
                operation.Token,
                flattenAnnotations: true,
                operation.Progress);
            _pdfRenderService.InvalidateFile(outputPath);
            _pdfTextService.InvalidateFile(outputPath);
            _annotationStore.DeleteSidecar(outputPath);
            ShowInfo(_resourceService.GetString("StatusExportedFlattened"));
            return true;
        }
        catch (OperationCanceledException)
        {
            ShowCancelled();
            return false;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "匯出扁平化 PDF 失敗：{OutputPath}", outputPath);
            ShowError(_resourceService.Format("ErrorSaveFailed", ex.Message));
            return false;
        }
    }

    public async Task<bool> ExportSelectedPagesAsync(
        IReadOnlyList<PdfPageModel> pages,
        string outputPath,
        CancellationToken cancellationToken = default)
    {
        if (pages.Count == 0 || string.IsNullOrWhiteSpace(outputPath))
        {
            return false;
        }

        using var operation = BeginOperation("BusyExporting", cancellationToken);
        try
        {
            await _pdfEditService.SaveDocumentAsync(pages, outputPath, operation.Token, flattenAnnotations: true, operation.Progress);
            _pdfRenderService.InvalidateFile(outputPath);
            _pdfTextService.InvalidateFile(outputPath);
            _annotationStore.DeleteSidecar(outputPath);
            ShowInfo(_resourceService.GetString("StatusExported"));
            return true;
        }
        catch (OperationCanceledException)
        {
            ShowCancelled();
            return false;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "匯出選取頁面失敗：{OutputPath}", outputPath);
            ShowError(_resourceService.Format("ErrorSaveFailed", ex.Message));
            return false;
        }
    }

    public Task<bool> ExportCurrentPageImageAsync(
        string outputPath,
        bool asJpeg,
        CancellationToken cancellationToken = default)
    {
        var page = ActiveDocument?.SelectedPage?.Model;
        return page is null
            ? Task.FromResult(false)
            : ExportPageImageAsync(page, outputPath, asJpeg, cancellationToken);
    }

    public async Task<bool> ExportPageImageAsync(
        PdfPageModel page,
        string outputPath,
        bool asJpeg,
        CancellationToken cancellationToken = default)
    {
        if (page is null || string.IsNullOrWhiteSpace(outputPath))
        {
            return false;
        }

        using var operation = BeginOperation("BusyExporting", cancellationToken);
        try
        {
            await _pageExportService.ExportPageImageAsync(page, outputPath, asJpeg, cancellationToken: operation.Token);
            ShowInfo(_resourceService.GetString("StatusExportedImage"));
            return true;
        }
        catch (OperationCanceledException)
        {
            ShowCancelled();
            return false;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "匯出頁面圖片失敗：{OutputPath}", outputPath);
            ShowError(_resourceService.Format("ErrorExportImageFailed", ex.Message));
            return false;
        }
    }

    public async Task<bool> ExportDocumentTextAsync(
        TextExportFormat format,
        IReadOnlyList<int> pageIndices,
        Func<TextExportFormat, Task<string?>> pickOutputPathAsync,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pageIndices);
        ArgumentNullException.ThrowIfNull(pickOutputPathAsync);

        var document = ActiveDocument;
        if (document is null || _documentTextExportService is null || pageIndices.Count == 0)
        {
            return false;
        }

        OperationScope? operation = null;
        try
        {
            operation = BeginOperation("BusyExporting", cancellationToken);
            var prepared = await _documentTextExportService.PrepareAsync(
                document.GetPageModels(),
                pageIndices,
                Path.GetFileNameWithoutExtension(document.FileName),
                format,
                operation.Token,
                operation.Progress);
            if (!prepared.HasText)
            {
                ShowInfo(_resourceService.GetString("InfoExportTextEmpty"));
                return false;
            }

            operation.Dispose();
            var outputPath = await pickOutputPathAsync(format);
            if (string.IsNullOrWhiteSpace(outputPath))
            {
                return false;
            }

            operation = BeginOperation("BusyExporting", cancellationToken);
            CanCancelOperation = false;
            await _documentTextExportService.WriteAsync(prepared, outputPath, CancellationToken.None);
            ShowInfo(_resourceService.GetString("StatusExportedText"));
            return true;
        }
        catch (OperationCanceledException)
        {
            ShowCancelled();
            return false;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "匯出文字檔失敗：{Format}", format);
            ShowError(_resourceService.Format("ErrorExportTextFailed", ex.Message));
            return false;
        }
        finally
        {
            operation?.Dispose();
        }
    }

    public async Task<IReadOnlyList<byte[]>?> RenderPrintPagesAsync(
        bool allPages,
        CancellationToken cancellationToken = default)
    {
        var document = ActiveDocument;
        if (document is null)
        {
            return null;
        }

        var pages = allPages
            ? document.GetPageModels()
            : document.SelectedPage is not null ? [document.SelectedPage.Model] : [];
        return await RenderPrintPagesAsync(pages, cancellationToken);
    }

    public async Task<IReadOnlyList<byte[]>?> RenderPrintPagesAsync(
        IReadOnlyList<PdfPageModel> pages,
        CancellationToken cancellationToken = default)
    {
        if (pages.Count == 0)
        {
            return null;
        }

        using var operation = BeginOperation("BusyPrinting", cancellationToken);
        try
        {
            return await _pageExportService.RenderPrintPagesAsync(pages, cancellationToken: operation.Token, progress: operation.Progress);
        }
        catch (OperationCanceledException)
        {
            ShowCancelled();
            return null;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "準備列印頁面影像失敗。");
            ShowError(_resourceService.Format("ErrorPrintFailed", ex.Message));
            return null;
        }
    }

    public async Task<bool> PrintAsync(bool allPages, CancellationToken cancellationToken = default)
    {
        var document = ActiveDocument;
        if (document is null)
        {
            return false;
        }

        var pages = allPages
            ? document.GetPageModels()
            : document.SelectedPage is not null ? [document.SelectedPage.Model] : [];
        return await PrintAsync(pages, allPages, cancellationToken);
    }

    public async Task<bool> PrintAsync(
        IReadOnlyList<PdfPageModel> pages,
        bool allPages,
        CancellationToken cancellationToken = default)
    {
        if (pages.Count == 0)
        {
            return false;
        }

        using var operation = BeginOperation("BusyPrinting", cancellationToken);
        try
        {
            await _pageExportService.PrintAsync(pages, operation.Token, operation.Progress);
            ShowInfo(_resourceService.GetString(allPages ? "StatusPrintAllSent" : "StatusPrintCurrentSent"));
            return true;
        }
        catch (OperationCanceledException)
        {
            ShowCancelled();
            return false;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "列印 PDF 失敗。");
            ShowError(_resourceService.Format("ErrorPrintFailed", ex.Message));
            return false;
        }
    }

    public async Task<bool> MergeDocumentsAsync(
        IReadOnlyList<string> inputPaths,
        string outputPath,
        CancellationToken cancellationToken = default)
    {
        using var operation = BeginOperation("BusyMerging", cancellationToken);
        try
        {
            await _pdfEditService.MergeFilesAsync(inputPaths, outputPath, operation.Token, operation.Progress);
            operation.Dispose();
            _pdfRenderService.InvalidateFile(outputPath);
            await OpenDocumentAsync(outputPath, cancellationToken);
            ShowInfo(_resourceService.GetString("StatusMerged"));
            return true;
        }
        catch (OperationCanceledException)
        {
            ShowCancelled();
            return false;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "合併 PDF 失敗：{OutputPath}", outputPath);
            ShowError(_resourceService.Format("ErrorMergeFailed", ex.Message));
            return false;
        }
    }

    public async Task<bool> ExportCurrentPageAsync(string outputPath, CancellationToken cancellationToken = default)
    {
        var page = ActiveDocument?.SelectedPage?.Model;
        if (page is null)
        {
            return false;
        }

        return await ExportPageAsync(page, outputPath, cancellationToken);
    }

    public async Task<bool> ExportPageAsync(
        PdfPageModel page,
        string outputPath,
        CancellationToken cancellationToken = default)
    {
        if (page is null || string.IsNullOrWhiteSpace(outputPath))
        {
            return false;
        }

        using var operation = BeginOperation("BusyExporting", cancellationToken);
        try
        {
            await _pdfEditService.ExportSinglePageAsync(
                page,
                outputPath,
                operation.Token);
            ShowInfo(_resourceService.GetString("StatusExported"));
            return true;
        }
        catch (OperationCanceledException)
        {
            ShowCancelled();
            return false;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "匯出單頁 PDF 失敗：{OutputPath}", outputPath);
            ShowError(_resourceService.Format("ErrorSaveFailed", ex.Message));
            return false;
        }
    }

    public void CloseDocument(DocumentTabViewModel document)
    {
        var index = Documents.IndexOf(document);
        if (index < 0)
        {
            return;
        }

        Documents.RemoveAt(index);
        foreach (var backup in document.GetBackupPaths())
        {
            _passwordStore?.RemovePassword(backup);
            _pdfRenderService.InvalidateFile(backup);
            _pdfTextService.InvalidateFile(backup);
            HistoryBackupStore.Delete(backup);
        }

        if (!string.IsNullOrWhiteSpace(document.FilePath)
            && !Documents.Any(d => string.Equals(d.FilePath, document.FilePath, StringComparison.OrdinalIgnoreCase)))
        {
            _passwordStore?.RemovePassword(document.FilePath);
            _pdfRenderService.InvalidateFile(document.FilePath);
            _pdfTextService.InvalidateFile(document.FilePath);
        }
        if (ActiveDocument == document)
        {
            ActiveDocument = Documents.Count > 0
                ? Documents[Math.Min(index, Documents.Count - 1)]
                : null;
        }

        if (ActiveDocument is null)
        {
            ViewMode = DocumentViewMode.Standard;
            StatusMessage = _resourceService.GetString("StatusReady");
        }
    }

    public void ZoomIn()
    {
        if (ActiveDocument is null)
        {
            return;
        }

        if (IsPageBrowserMode)
        {
            PageBrowserZoomFactor = PageBrowserZoomHelper.ZoomIn(PageBrowserZoomFactor);
            return;
        }

        ActiveDocument.ZoomFactor = Math.Min(_options.MaxZoom, Math.Round(ActiveDocument.ZoomFactor + _options.ZoomStep, 2));
    }

    public void ZoomOut()
    {
        if (ActiveDocument is null)
        {
            return;
        }

        if (IsPageBrowserMode)
        {
            PageBrowserZoomFactor = PageBrowserZoomHelper.ZoomOut(PageBrowserZoomFactor);
            return;
        }

        ActiveDocument.ZoomFactor = Math.Max(_options.MinZoom, Math.Round(ActiveDocument.ZoomFactor - _options.ZoomStep, 2));
    }

    public void SetZoom(double zoomFactor)
    {
        if (ActiveDocument is not null && double.IsFinite(zoomFactor))
        {
            ActiveDocument.ZoomFactor = Math.Clamp(zoomFactor, _options.MinZoom, _options.MaxZoom);
        }
    }

    /// <summary>啟動時清除先前執行留下、且目前開啟的文件未引用的備份。</summary>
    public void CleanupStaleHistoryBackups()
    {
        if (!Settings.RememberBrowsingState)
        {
            HistoryBackupStore.DeleteUnreferenced(Documents.SelectMany(d => d.GetBackupPaths()).ToList());
        }
    }

    public void CleanupHistoryBackups()
    {
        if (Settings.RememberBrowsingState)
        {
            return;
        }

        foreach (var backup in Documents.SelectMany(d => d.GetBackupPaths()).ToList())
        {
            HistoryBackupStore.Delete(backup);
        }

        HistoryBackupStore.DeleteUnreferenced([]);
    }

    public void ResetZoom()
    {
        if (ActiveDocument is null)
        {
            return;
        }

        if (IsPageBrowserMode)
        {
            PageBrowserZoomFactor = PageBrowserZoomHelper.DefaultZoom;
            return;
        }

        ActiveDocument.ZoomFactor = _options.DefaultZoom;
    }

    public void ShowInfo(string message)
    {
        InfoBarMessage = message;
        IsInfoBarError = false;
        IsInfoBarOpen = true;
        InfoBarSequence++;
    }

    public void ShowError(string message)
    {
        InfoBarMessage = message;
        IsInfoBarError = true;
        IsInfoBarOpen = true;
        InfoBarSequence++;
    }

    private void ShowCancelled() => ShowInfo(_resourceService.GetString("StatusCancelled"));

    public void CloseNotification()
    {
        IsInfoBarOpen = false;
    }

    public void RefreshRecentFiles()
    {
        RecentFiles.Clear();
        foreach (var filePath in Settings.RecentFiles.ToList())
        {
            string fileName;
            string directoryName;
            try
            {
                fileName = Path.GetFileName(filePath);
                directoryName = Path.GetDirectoryName(filePath) ?? string.Empty;
            }
            catch
            {
                fileName = filePath;
                directoryName = string.Empty;
            }

            RecentFiles.Add(new RecentFileItem
            {
                FilePath = filePath,
                FileName = string.IsNullOrEmpty(fileName) ? filePath : fileName,
                DirectoryName = directoryName,
                Exists = File.Exists(filePath)
            });
        }
    }

    public void RemoveRecentFile(string filePath)
    {
        if (Settings.RecentFiles.RemoveAll(f => string.Equals(f, filePath, StringComparison.OrdinalIgnoreCase)) > 0)
        {
            RefreshRecentFiles();
            _ = SaveSettingsAsync();
        }
    }

    public void ClearRecentFiles()
    {
        if (Settings.RecentFiles.Count == 0)
        {
            return;
        }

        Settings.RecentFiles.Clear();
        RefreshRecentFiles();
        _ = SaveSettingsAsync();
    }

    private void AddRecentFile(string filePath)
    {
        Settings.RecentFiles.RemoveAll(f => string.Equals(f, filePath, StringComparison.OrdinalIgnoreCase));
        Settings.RecentFiles.Insert(0, filePath);
        if (Settings.RecentFiles.Count > _options.MaxRecentFiles)
        {
            Settings.RecentFiles.RemoveRange(_options.MaxRecentFiles, Settings.RecentFiles.Count - _options.MaxRecentFiles);
        }

        RefreshRecentFiles();
        _ = SaveSettingsAsync();
    }
}
