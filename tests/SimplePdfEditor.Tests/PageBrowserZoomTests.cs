using Com.Mark.SimplePdfEditor.Helpers;
using Com.Mark.SimplePdfEditor.Models;
using Com.Mark.SimplePdfEditor.Services;
using Com.Mark.SimplePdfEditor.ViewModels;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Com.Mark.SimplePdfEditor.Tests;

public sealed class PageBrowserZoomTests
{
    [Fact]
    public void CalculateItemSize_ScalesPaperAreaAndKeepsDefaultMatch()
    {
        var (defaultWidth, defaultHeight) = PageBrowserZoomHelper.CalculateItemSize(1.0);
        Assert.Equal(204.0, defaultWidth);
        Assert.Equal(268.0, defaultHeight);

        var (minWidth, minHeight) = PageBrowserZoomHelper.CalculateItemSize(0.1);
        Assert.Equal(126.0, minWidth);
        Assert.Equal(170.0, minHeight);

        var (maxWidth, maxHeight) = PageBrowserZoomHelper.CalculateItemSize(5.0);
        Assert.Equal(438.0, maxWidth);
        Assert.Equal(562.0, maxHeight);
    }

    [Fact]
    public void ZoomInAndZoomOut_RespectBoundsAndStep()
    {
        var zoomedIn = PageBrowserZoomHelper.ZoomIn(PageBrowserZoomHelper.DefaultZoom);
        Assert.Equal(1.15, zoomedIn);

        var zoomedOut = PageBrowserZoomHelper.ZoomOut(PageBrowserZoomHelper.DefaultZoom);
        Assert.Equal(0.85, zoomedOut);

        Assert.Equal(PageBrowserZoomHelper.MaxZoom, PageBrowserZoomHelper.ZoomIn(PageBrowserZoomHelper.MaxZoom));
        Assert.Equal(PageBrowserZoomHelper.MinZoom, PageBrowserZoomHelper.ZoomOut(PageBrowserZoomHelper.MinZoom));
        Assert.Equal(PageBrowserZoomHelper.DefaultZoom, PageBrowserZoomHelper.ClampZoom(double.NaN));
    }

    [Fact]
    public void CalculateThumbnailRasterWidth_IncreasesForZoomAndDpi()
    {
        var baseWidth = PageBrowserZoomHelper.CalculateThumbnailRasterWidth(1.0, 1.0);
        Assert.Equal(PageBrowserZoomHelper.MinThumbnailRasterWidth, baseWidth);

        var zoomedWidth = PageBrowserZoomHelper.CalculateThumbnailRasterWidth(2.0, 1.5);
        Assert.True(zoomedWidth >= 468u);
        Assert.Equal(0u, zoomedWidth % 64u);

        var cappedWidth = PageBrowserZoomHelper.CalculateThumbnailRasterWidth(2.5, 4.0);
        Assert.Equal(PageBrowserZoomHelper.MaxThumbnailRasterWidth, cappedWidth);
    }

    [Fact]
    public void MainViewModel_ZoomInPageBrowserMode_ScalesPageBrowserWithoutExitingOrChangingDocumentZoom()
    {
        var viewModel = CreateMainViewModel();
        var doc = new DocumentTabViewModel("sample.pdf", [new PdfPageModel(), new PdfPageModel()], defaultZoom: 1.25);
        viewModel.Documents.Add(doc);
        viewModel.ActiveDocument = doc;
        viewModel.ViewMode = DocumentViewMode.PageBrowser;

        viewModel.ZoomIn();
        Assert.Equal(DocumentViewMode.PageBrowser, viewModel.ViewMode);
        Assert.Equal(1.15, viewModel.PageBrowserZoomFactor);
        Assert.Equal("115%", viewModel.PageBrowserZoomPercentText);
        Assert.Equal(1.25, doc.ZoomFactor);

        viewModel.ZoomOut();
        viewModel.ZoomOut();
        Assert.Equal(DocumentViewMode.PageBrowser, viewModel.ViewMode);
        Assert.Equal(0.85, viewModel.PageBrowserZoomFactor);
        Assert.Equal("85%", viewModel.PageBrowserZoomPercentText);
        Assert.Equal(1.25, doc.ZoomFactor);

        viewModel.ResetZoom();
        Assert.Equal(DocumentViewMode.PageBrowser, viewModel.ViewMode);
        Assert.Equal(1.0, viewModel.PageBrowserZoomFactor);
        Assert.Equal("100%", viewModel.PageBrowserZoomPercentText);
        Assert.Equal(1.25, doc.ZoomFactor);
    }

    [Fact]
    public void MainViewModel_ZoomInStandardMode_DoesNotModifyPageBrowserZoom()
    {
        var viewModel = CreateMainViewModel();
        var doc = new DocumentTabViewModel("sample.pdf", [new PdfPageModel()], defaultZoom: 1.0);
        viewModel.Documents.Add(doc);
        viewModel.ActiveDocument = doc;
        viewModel.PageBrowserZoomFactor = 1.6;
        viewModel.ViewMode = DocumentViewMode.Standard;

        viewModel.ZoomIn();
        Assert.Equal(1.15, doc.ZoomFactor);
        Assert.Equal(1.6, viewModel.PageBrowserZoomFactor);

        viewModel.ResetZoom();
        Assert.Equal(1.0, doc.ZoomFactor);
        Assert.Equal(1.6, viewModel.PageBrowserZoomFactor);
    }

    [Fact]
    public async Task MainViewModel_ExportPageImageAsync_UsesSpecifiedPageInsteadOfCurrentPage()
    {
        var exportService = new RecordingPageExportService();
        var viewModel = CreateMainViewModel(exportService);
        var firstPage = new PdfPageModel();
        var secondPage = new PdfPageModel();
        var doc = new DocumentTabViewModel("sample.pdf", [firstPage, secondPage], defaultZoom: 1.0);
        viewModel.Documents.Add(doc);
        viewModel.ActiveDocument = doc;
        doc.SelectedPageIndex = 0;

        var result = await viewModel.ExportPageImageAsync(secondPage, "page.jpg", asJpeg: true);

        Assert.True(result);
        Assert.Same(secondPage, exportService.LastPage);
        Assert.Equal("page.jpg", exportService.LastOutputPath);
        Assert.True(exportService.LastAsJpeg);
    }

    private static MainViewModel CreateMainViewModel(IPageExportService? pageExportService = null)
    {
        return new MainViewModel(
            new PdfSharpEditService(NullLogger<PdfSharpEditService>.Instance),
            new StubPdfRenderService(),
            new StubSettingsService(),
            new StubFileAssociationService(),
            new StubResourceService(),
            new StubPdfTextService(),
            new AnnotationStore(NullLogger<AnnotationStore>.Instance),
            pageExportService ?? new StubPageExportService(),
            Options.Create(new AppOptions()),
            NullLogger<MainViewModel>.Instance);
    }

    private sealed class StubPdfRenderService : IPdfRenderService
    {
        public Task<byte[]?> RenderPageAsync(string filePath, int pageIndex, uint targetWidthPixels, CancellationToken cancellationToken = default) =>
            Task.FromResult<byte[]?>(null);

        public void InvalidateFile(string filePath)
        {
        }
    }

    private sealed class StubSettingsService : ISettingsService
    {
        public Task<UserSettings> LoadAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new UserSettings());

        public Task SaveAsync(UserSettings settings, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }

    private sealed class StubFileAssociationService : IFileAssociationService
    {
        public bool IsPdfAssociated() => false;

        public void RegisterPdfAssociation()
        {
        }

        public void UnregisterPdfAssociation()
        {
        }

        public void OpenWindowsDefaultAppsSettings()
        {
        }
    }

    private sealed class StubResourceService : IResourceService
    {
        public string GetString(string key) => key;

        public string Format(string key, params object[] args) => string.Format(key, args);
    }

    private sealed class StubPdfTextService : IPdfTextService
    {
        public Task<IReadOnlyList<PdfSearchMatch>> SearchAsync(
            IReadOnlyList<PdfPageModel> pages,
            string query,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<PdfSearchMatch>>([]);

        public Task<string> GetPageTextAsync(PdfPageModel page, CancellationToken cancellationToken = default) =>
            Task.FromResult(string.Empty);

        public Task<PdfTextPage?> GetTextPageAsync(PdfPageModel page, CancellationToken cancellationToken = default) =>
            Task.FromResult<PdfTextPage?>(null);

        public Task<string> GetTextInRegionAsync(
            PdfPageModel page,
            NormalizedRect visualRegion,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(string.Empty);

        public void InvalidateFile(string filePath)
        {
        }
    }

    private sealed class StubPageExportService : IPageExportService
    {
        public Task ExportRedactedPdfAsync(
            IReadOnlyList<PdfPageModel> pages,
            string outputPath,
            CancellationToken cancellationToken = default, IProgress<OperationProgress>? progress = null) => Task.CompletedTask;

        public Task ExportPageImageAsync(
            PdfPageModel page,
            string outputPath,
            bool asJpeg,
            uint widthPixels = 1800,
            CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task<string> CreatePrintPdfAsync(
            IReadOnlyList<PdfPageModel> pages,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(string.Empty);

        public Task<IReadOnlyList<byte[]>> RenderPrintPagesAsync(
            IReadOnlyList<PdfPageModel> pages,
            uint widthPixels = 1600,
            CancellationToken cancellationToken = default, IProgress<OperationProgress>? progress = null) =>
            Task.FromResult<IReadOnlyList<byte[]>>([]);

        public Task PrintAsync(IReadOnlyList<PdfPageModel> pages, CancellationToken cancellationToken = default, IProgress<OperationProgress>? progress = null) =>
            Task.CompletedTask;

        public void CleanupStaleTempDirectories()
        {
        }
    }

    private sealed class RecordingPageExportService : IPageExportService
    {
        public Task ExportRedactedPdfAsync(
            IReadOnlyList<PdfPageModel> pages,
            string outputPath,
            CancellationToken cancellationToken = default, IProgress<OperationProgress>? progress = null) => Task.CompletedTask;

        public PdfPageModel? LastPage { get; private set; }

        public string? LastOutputPath { get; private set; }

        public bool LastAsJpeg { get; private set; }

        public Task ExportPageImageAsync(
            PdfPageModel page,
            string outputPath,
            bool asJpeg,
            uint widthPixels = 1800,
            CancellationToken cancellationToken = default)
        {
            LastPage = page;
            LastOutputPath = outputPath;
            LastAsJpeg = asJpeg;
            return Task.CompletedTask;
        }

        public Task<string> CreatePrintPdfAsync(
            IReadOnlyList<PdfPageModel> pages,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(string.Empty);

        public Task<IReadOnlyList<byte[]>> RenderPrintPagesAsync(
            IReadOnlyList<PdfPageModel> pages,
            uint widthPixels = 1600,
            CancellationToken cancellationToken = default, IProgress<OperationProgress>? progress = null) =>
            Task.FromResult<IReadOnlyList<byte[]>>([]);

        public Task PrintAsync(IReadOnlyList<PdfPageModel> pages, CancellationToken cancellationToken = default, IProgress<OperationProgress>? progress = null) =>
            Task.CompletedTask;

        public void CleanupStaleTempDirectories()
        {
        }
    }
}
