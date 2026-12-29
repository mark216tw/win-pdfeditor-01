using Com.Mark.SimplePdfEditor.Models;
using Com.Mark.SimplePdfEditor.Services;
using Com.Mark.SimplePdfEditor.ViewModels;
using Com.Mark.SimplePdfEditor.Views;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;

namespace Com.Mark.SimplePdfEditor;

public partial class App : Application
{
    private readonly IHost _host;
    private readonly SingleInstanceCoordinator _singleInstance = new();
    private MainWindow? _mainWindow;

    public App()
    {
        InitializeComponent();
        UnhandledException += App_UnhandledException;

        _host = Host.CreateDefaultBuilder()
            .ConfigureAppConfiguration(config =>
            {
                config.SetBasePath(AppContext.BaseDirectory);
                config.AddJsonFile("appsettings.json", optional: true, reloadOnChange: false);
            })
            .ConfigureLogging(logging =>
            {
                logging.ClearProviders();
                logging.AddProvider(new FileLoggerProvider());
#if DEBUG
                logging.AddDebug();
#endif
            })
            .ConfigureServices((context, services) =>
            {
                services.Configure<AppOptions>(context.Configuration.GetSection(AppOptions.SectionName));
                services.AddSingleton<IResourceService, ResourceService>();
                services.AddSingleton<ISettingsService, SettingsService>();
                services.AddSingleton<IFileAssociationService, WindowsFileAssociationService>();
                services.AddSingleton<IPdfPasswordStore, PdfPasswordStore>();
                services.AddSingleton<PdfiumLibrary>();
                services.AddSingleton<WinRtPdfRenderService>();
                services.AddSingleton<IPdfRenderService, PdfiumPdfRenderService>();
                services.AddSingleton<IPageMosaicService, PageMosaicService>();
                services.AddSingleton<IOcrEngine, WindowsOcrEngine>();
                services.AddSingleton<IPdfOcrService, PdfOcrService>();
                services.AddSingleton<IPdfEditService, PdfSharpEditService>();
                services.AddSingleton<PdfTextService>();
                services.AddSingleton<IPdfTextService, PdfiumTextService>();
                services.AddSingleton<IAnnotationStore, AnnotationStore>();
                services.AddSingleton<IBrowsingSessionService, BrowsingSessionService>();
                services.AddSingleton<IRecoveryStore, RecoveryStore>();
                services.AddSingleton<IPageExportService, PageExportService>();
                services.AddSingleton<IDocumentTextExportService, DocumentTextExportService>();
                services.AddTransient<IDialogService, WinUiDialogService>();
                services.AddSingleton<MainViewModel>();
                services.AddTransient<MainWindow>();
            })
            .Build();

        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            LogCritical(args.ExceptionObject as Exception, "背景執行緒發生未處理的例外。");
        TaskScheduler.UnobservedTaskException += (_, args) =>
            LogCritical(args.Exception, "背景工作發生未觀察到的例外。");
    }

    private void LogCritical(Exception? exception, string message)
    {
        try
        {
            _host.Services.GetService<ILogger<App>>()?.LogCritical(exception, "{Message}", message);
        }
        catch (ObjectDisposedException)
        {
            // 程式結束中，紀錄服務已釋放
        }
    }

    public static T GetService<T>()
        where T : class
    {
        if (Current is App app)
        {
            return app._host.Services.GetRequiredService<T>();
        }

        throw new InvalidOperationException("應用程式尚未初始化。");
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        var startupFiles = Environment.GetCommandLineArgs()
            .Skip(1)
            .Where(arg => !string.IsNullOrWhiteSpace(arg)
                && arg.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)
                && File.Exists(arg))
            .ToList();

        if (!_singleInstance.TryAcquire())
        {
            SingleInstanceCoordinator.TrySendActivation(startupFiles);
            Exit();
            return;
        }

        _host.Services.GetRequiredService<IPageExportService>().CleanupStaleTempDirectories();
        _mainWindow = _host.Services.GetRequiredService<MainWindow>();
        _mainWindow.Closed += (_, _) =>
        {
            _singleInstance.Dispose();
            _host.Dispose();
        };

        if (startupFiles.Count > 0)
        {
            _mainWindow.QueueStartupFiles(startupFiles);
        }

        _mainWindow.Activate();

        _singleInstance.StartListening(files =>
        {
            var window = _mainWindow;
            if (window is null)
            {
                return;
            }

            window.DispatcherQueue.TryEnqueue(() => window.OpenExternalFiles(files));
        });
    }

    private void App_UnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        try
        {
            var logger = _host.Services.GetService<ILogger<App>>();
            logger?.LogCritical(e.Exception, "未處理的應用程式例外：{Message}", e.Message);
        }
        catch
        {
            // 避免例外紀錄本身引發二次崩潰
        }
    }
}
