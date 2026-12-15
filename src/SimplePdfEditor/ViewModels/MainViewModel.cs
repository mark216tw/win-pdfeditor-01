using System.Collections.ObjectModel;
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
    private readonly AppOptions _options;
    private readonly ILogger<MainViewModel> _logger;

    public MainViewModel(
        IPdfEditService pdfEditService,
        IPdfRenderService pdfRenderService,
        ISettingsService settingsService,
        IFileAssociationService fileAssociationService,
        IResourceService resourceService,
        IOptions<AppOptions> options,
        ILogger<MainViewModel> logger)
    {
        _pdfEditService = pdfEditService;
        _pdfRenderService = pdfRenderService;
        _settingsService = settingsService;
        _fileAssociationService = fileAssociationService;
        _resourceService = resourceService;
        _options = options.Value;
        _logger = logger;
        StatusMessage = _resourceService.GetString("StatusReady");
    }

    public ObservableCollection<DocumentTabViewModel> Documents { get; } = [];

    public UserSettings Settings { get; private set; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasActiveDocument))]
    [NotifyPropertyChangedFor(nameof(IsEmptyState))]
    public partial DocumentTabViewModel? ActiveDocument { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBrowseMode))]
    [NotifyPropertyChangedFor(nameof(IsTextMode))]
    [NotifyPropertyChangedFor(nameof(IsHighlightMode))]
    [NotifyPropertyChangedFor(nameof(IsWhiteoutMode))]
    [NotifyPropertyChangedFor(nameof(IsInkMode))]
    [NotifyPropertyChangedFor(nameof(IsRectangleMode))]
    [NotifyPropertyChangedFor(nameof(IsEllipseMode))]
    [NotifyPropertyChangedFor(nameof(IsMosaicMode))]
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
    public partial bool IsSidebarOpen { get; set; } = true;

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

    public bool HasActiveDocument => ActiveDocument is not null;

    public bool IsEmptyState => ActiveDocument is null;

    public bool IsBrowseMode => SelectedToolMode == EditorToolMode.Browse;

    public bool IsTextMode => SelectedToolMode == EditorToolMode.Text;

    public bool IsHighlightMode => SelectedToolMode == EditorToolMode.Highlight;

    public bool IsWhiteoutMode => SelectedToolMode == EditorToolMode.Whiteout;

    public bool IsInkMode => SelectedToolMode == EditorToolMode.Ink;

    public bool IsRectangleMode => SelectedToolMode == EditorToolMode.Rectangle;

    public bool IsEllipseMode => SelectedToolMode == EditorToolMode.Ellipse;

    public bool IsMosaicMode => SelectedToolMode == EditorToolMode.Mosaic;

    public double MinZoom => _options.MinZoom;

    public double MaxZoom => _options.MaxZoom;

    public bool IsAnnotationToolActive => SelectedToolMode != EditorToolMode.Browse;

    public bool HasAnyUnsavedDocuments => Documents.Any(d => d.IsDirty);

    public bool IsPdfAssociated => _fileAssociationService.IsPdfAssociated();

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
    }

    public async Task SaveSettingsAsync()
    {
        Settings.IsSidebarOpen = IsSidebarOpen;
        await _settingsService.SaveAsync(Settings);
    }

    public async Task<DocumentTabViewModel?> OpenDocumentAsync(string filePath, CancellationToken cancellationToken = default)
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
            var pages = await _pdfEditService.LoadPagesAsync(filePath, cancellationToken);
            var tab = new DocumentTabViewModel(filePath, pages, _options.DefaultZoom);
            Documents.Add(tab);
            ActiveDocument = tab;
            AddRecentFile(filePath);
            StatusMessage = $"{tab.FileName}（共 {tab.PageCount} 頁）";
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
            IsBusy = false;
        }
    }

    public async Task<bool> SaveDocumentAsync(
        DocumentTabViewModel document,
        string? targetPath = null,
        CancellationToken cancellationToken = default)
    {
        var outputPath = string.IsNullOrWhiteSpace(targetPath) ? document.FilePath : targetPath;
        if (string.IsNullOrWhiteSpace(outputPath))
        {
            return false;
        }

        IsBusy = true;
        try
        {
            await _pdfEditService.SaveDocumentAsync(document.GetPageModels(), outputPath, cancellationToken);
            _pdfRenderService.InvalidateFile(outputPath);
            var reloadedPages = await _pdfEditService.LoadPagesAsync(outputPath, cancellationToken);
            document.MarkSaved(outputPath, reloadedPages);
            AddRecentFile(outputPath);
            ShowInfo(_resourceService.GetString("StatusSaved"));
            StatusMessage = $"{document.FileName}（{_resourceService.GetString("StatusSaved")}）";
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "儲存 PDF 失敗：{OutputPath}", outputPath);
            ShowError(_resourceService.Format("ErrorSaveFailed", ex.Message));
            return false;
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task<bool> MergeDocumentsAsync(
        IReadOnlyList<string> inputPaths,
        string outputPath,
        CancellationToken cancellationToken = default)
    {
        IsBusy = true;
        try
        {
            await _pdfEditService.MergeFilesAsync(inputPaths, outputPath, cancellationToken);
            _pdfRenderService.InvalidateFile(outputPath);
            await OpenDocumentAsync(outputPath, cancellationToken);
            ShowInfo(_resourceService.GetString("StatusMerged"));
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "合併 PDF 失敗：{OutputPath}", outputPath);
            ShowError(_resourceService.Format("ErrorMergeFailed", ex.Message));
            return false;
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task<bool> ExportCurrentPageAsync(string outputPath, CancellationToken cancellationToken = default)
    {
        if (ActiveDocument?.SelectedPage is null)
        {
            return false;
        }

        IsBusy = true;
        try
        {
            await _pdfEditService.ExportSinglePageAsync(
                ActiveDocument.SelectedPage.Model,
                outputPath,
                cancellationToken);
            ShowInfo(_resourceService.GetString("StatusExported"));
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "匯出單頁 PDF 失敗：{OutputPath}", outputPath);
            ShowError(_resourceService.Format("ErrorSaveFailed", ex.Message));
            return false;
        }
        finally
        {
            IsBusy = false;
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
        if (ActiveDocument == document)
        {
            ActiveDocument = Documents.Count > 0
                ? Documents[Math.Min(index, Documents.Count - 1)]
                : null;
        }

        if (ActiveDocument is null)
        {
            StatusMessage = _resourceService.GetString("StatusReady");
        }
    }

    public void ZoomIn()
    {
        if (ActiveDocument is null)
        {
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

        ActiveDocument.ZoomFactor = Math.Max(_options.MinZoom, Math.Round(ActiveDocument.ZoomFactor - _options.ZoomStep, 2));
    }

    public void ResetZoom()
    {
        if (ActiveDocument is null)
        {
            return;
        }

        ActiveDocument.ZoomFactor = _options.DefaultZoom;
    }

    public void ShowInfo(string message)
    {
        InfoBarMessage = message;
        IsInfoBarError = false;
        IsInfoBarOpen = true;
    }

    public void ShowError(string message)
    {
        InfoBarMessage = message;
        IsInfoBarError = true;
        IsInfoBarOpen = true;
    }

    public void CloseNotification()
    {
        IsInfoBarOpen = false;
    }

    private void AddRecentFile(string filePath)
    {
        Settings.RecentFiles.RemoveAll(f => string.Equals(f, filePath, StringComparison.OrdinalIgnoreCase));
        Settings.RecentFiles.Insert(0, filePath);
        if (Settings.RecentFiles.Count > _options.MaxRecentFiles)
        {
            Settings.RecentFiles.RemoveRange(_options.MaxRecentFiles, Settings.RecentFiles.Count - _options.MaxRecentFiles);
        }
    }
}
