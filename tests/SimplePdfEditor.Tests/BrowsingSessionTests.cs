using Com.Mark.SimplePdfEditor.Helpers;
using Com.Mark.SimplePdfEditor.Models;
using Com.Mark.SimplePdfEditor.Services;
using Com.Mark.SimplePdfEditor.ViewModels;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Com.Mark.SimplePdfEditor.Tests;

public sealed class BrowsingSessionTests : IDisposable
{
    private readonly string _tempDirectory = Path.Combine(
        Path.GetTempPath(),
        $"SimplePdfEditorSessionTests-{Guid.NewGuid():N}");

    public BrowsingSessionTests()
    {
        Directory.CreateDirectory(_tempDirectory);
    }

    [Fact]
    public void UserSettings_RememberBrowsingState_DefaultsToFalse()
    {
        Assert.False(new UserSettings().RememberBrowsingState);
    }

    [Fact]
    public async Task SessionService_RoundTripsTabsReadingProgressAndAnnotations()
    {
        var sessionPath = Path.Combine(_tempDirectory, "browsing-session.json");
        var service = new BrowsingSessionService(NullLogger<BrowsingSessionService>.Instance, sessionPath);
        var page = new PdfPageModel
        {
            SourceFilePath = "sample.pdf",
            SourcePageIndex = 2,
            RotationDegrees = 90
        };
        page.Annotations.Add(new PageAnnotation
        {
            Kind = AnnotationKind.Text,
            NormalizedX = 0.1,
            NormalizedY = 0.2,
            NormalizedWidth = 0.3,
            NormalizedHeight = 0.1,
            Text = "測試標註",
            ColorHex = "#FF112233"
        });

        var state = new BrowsingSessionState
        {
            ActiveTabIndex = 0,
            ViewMode = DocumentViewMode.PageBrowser,
            PageBrowserZoomFactor = 1.6,
            Tabs =
            [
                new BrowsingSessionTab
                {
                    FilePath = "sample.pdf",
                    SelectedPageIndex = 2,
                    ZoomFactor = 1.5,
                    IsDirty = true,
                    ScrollAnchorPageIndex = 1,
                    ScrollAnchorNormalizedX = 0.25,
                    ScrollAnchorNormalizedY = 0.75,
                    Pages = [page]
                }
            ]
        };

        await service.SaveAsync(state);
        var loaded = await service.LoadAsync();

        Assert.NotNull(loaded);
        Assert.Equal(DocumentViewMode.PageBrowser, loaded!.ViewMode);
        Assert.Equal(1.6, loaded.PageBrowserZoomFactor);
        var tab = Assert.Single(loaded.Tabs);
        Assert.Equal("sample.pdf", tab.FilePath);
        Assert.Equal(2, tab.SelectedPageIndex);
        Assert.Equal(1.5, tab.ZoomFactor);
        Assert.True(tab.IsDirty);
        Assert.Equal(1, tab.ScrollAnchorPageIndex);
        Assert.Equal(0.25, tab.ScrollAnchorNormalizedX);
        Assert.Equal(0.75, tab.ScrollAnchorNormalizedY);
        var loadedPage = Assert.Single(tab.Pages);
        Assert.Equal(90, loadedPage.RotationDegrees);
        var annotation = Assert.Single(loadedPage.Annotations);
        Assert.Equal(AnnotationKind.Text, annotation.Kind);
        Assert.Equal("測試標註", annotation.Text);
    }

    [Fact]
    public async Task SaveAndRestoreBrowsingSession_RestoresDirtyTabAndAnnotations()
    {
        var pdfPath = Path.Combine(_tempDirectory, "sample.pdf");
        await File.WriteAllTextAsync(pdfPath, "%PDF-1.4");
        var sessionPath = Path.Combine(_tempDirectory, "browsing-session.json");
        var sessionService = new BrowsingSessionService(NullLogger<BrowsingSessionService>.Instance, sessionPath);
        var settings = new UserSettings { RememberBrowsingState = true };

        var sourceViewModel = CreateMainViewModel(settings, sessionService);
        await sourceViewModel.InitializeAsync();
        var page = new PdfPageModel { SourceFilePath = pdfPath, SourcePageIndex = 1 };
        var document = new DocumentTabViewModel(pdfPath, [new PdfPageModel { SourceFilePath = pdfPath, SourcePageIndex = 0 }, page], 1.0);
        document.SelectedPageIndex = 1;
        document.ZoomFactor = 1.75;
        document.ScrollAnchorPageIndex = 1;
        document.ScrollAnchorNormalizedX = 0.4;
        document.ScrollAnchorNormalizedY = 0.65;
        document.AddAnnotationToPage(1, new PageAnnotation
        {
            Kind = AnnotationKind.Text,
            Text = "記憶內容"
        });
        sourceViewModel.Documents.Add(document);
        sourceViewModel.ActiveDocument = document;
        sourceViewModel.ViewMode = DocumentViewMode.PageBrowser;
        sourceViewModel.PageBrowserZoomFactor = 1.3;

        await sourceViewModel.SaveBrowsingSessionAsync();

        var restoredViewModel = CreateMainViewModel(settings, sessionService);
        await restoredViewModel.InitializeAsync();
        await restoredViewModel.RestoreBrowsingSessionAsync();

        var restored = Assert.Single(restoredViewModel.Documents);
        Assert.Equal(pdfPath, restored.FilePath);
        Assert.Equal(1, restored.SelectedPageIndex);
        Assert.Equal(1.75, restored.ZoomFactor);
        Assert.Equal(1, restored.ScrollAnchorPageIndex);
        Assert.Equal(0.4, restored.ScrollAnchorNormalizedX);
        Assert.Equal(0.65, restored.ScrollAnchorNormalizedY);
        Assert.True(restored.IsDirty);
        Assert.Same(restored, restoredViewModel.ActiveDocument);
        Assert.Equal(DocumentViewMode.PageBrowser, restoredViewModel.ViewMode);
        Assert.Equal(1.3, restoredViewModel.PageBrowserZoomFactor);
        var restoredAnnotation = Assert.Single(restored.Pages[1].Model.Annotations);
        Assert.Equal("記憶內容", restoredAnnotation.Text);
    }

    [Fact]
    public void ReadingPosition_RoundTripsWithinSinglePage()
    {
        (double Width, double Height)[] pages = [(600, 1200)];
        var position = ViewportZoomAnchorCalculator.CaptureReadingPosition(
            pages,
            pageSpacing: 4,
            horizontalOffset: 0,
            verticalOffset: 300,
            viewportWidth: 1000);

        Assert.NotNull(position);
        Assert.Equal(0, position!.Value.PageIndex);
        Assert.Equal(0.25, position.Value.NormalizedY);
        var (horizontal, vertical) = ViewportZoomAnchorCalculator.CalculateReadingPositionOffsets(
            position.Value,
            pages,
            pageSpacing: 4,
            viewportWidth: 1000,
            viewportHeight: 600);
        Assert.Equal(0, horizontal);
        Assert.Equal(300, vertical);
    }

    [Fact]
    public void ReadingPosition_RoundTripsHorizontallyWhenZoomed()
    {
        (double Width, double Height)[] pages = [(1600, 2400), (1600, 2400)];
        var position = ViewportZoomAnchorCalculator.CaptureReadingPosition(
            pages,
            pageSpacing: 4,
            horizontalOffset: 250,
            verticalOffset: 500,
            viewportWidth: 1000);

        Assert.NotNull(position);
        Assert.Equal(0, position!.Value.PageIndex);
        var (horizontal, vertical) = ViewportZoomAnchorCalculator.CalculateReadingPositionOffsets(
            position.Value,
            pages,
            pageSpacing: 4,
            viewportWidth: 1000,
            viewportHeight: 600);
        Assert.Equal(250, horizontal);
        Assert.Equal(500, vertical);
    }

    [Fact]
    public async Task SaveBrowsingSession_WhenDisabled_ClearsStoredSession()
    {
        var sessionPath = Path.Combine(_tempDirectory, "browsing-session.json");
        var sessionService = new BrowsingSessionService(NullLogger<BrowsingSessionService>.Instance, sessionPath);
        await sessionService.SaveAsync(new BrowsingSessionState());
        Assert.True(File.Exists(sessionPath));

        var viewModel = CreateMainViewModel(new UserSettings { RememberBrowsingState = false }, sessionService);
        await viewModel.SaveBrowsingSessionAsync();

        Assert.False(File.Exists(sessionPath));
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
    }

    internal static MainViewModel CreateMainViewModel(
        UserSettings settings,
        IBrowsingSessionService sessionService,
        IRecoveryStore? recoveryStore = null)
    {
        return new MainViewModel(
            new PdfSharpEditService(NullLogger<PdfSharpEditService>.Instance),
            new StubPdfRenderService(),
            new StubSettingsService(settings),
            new StubFileAssociationService(),
            new StubResourceService(),
            new StubPdfTextService(),
            new AnnotationStore(NullLogger<AnnotationStore>.Instance),
            new StubPageExportService(),
            Options.Create(new AppOptions()),
            NullLogger<MainViewModel>.Instance,
            passwordStore: null,
            browsingSessionService: sessionService,
            recoveryStore: recoveryStore);
    }

    private sealed class StubPdfRenderService : IPdfRenderService
    {
        public Task<byte[]?> RenderPageAsync(string filePath, int pageIndex, uint targetWidthPixels, CancellationToken cancellationToken = default) =>
            Task.FromResult<byte[]?>(null);

        public void InvalidateFile(string filePath)
        {
        }
    }

    private sealed class StubSettingsService(UserSettings settings) : ISettingsService
    {
        public Task<UserSettings> LoadAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(settings);

        public Task SaveAsync(UserSettings settingsToSave, CancellationToken cancellationToken = default) =>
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
}
