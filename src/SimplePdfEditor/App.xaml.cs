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
    private MainWindow? _mainWindow;

    public App()
    {
        InitializeComponent();

        _host = Host.CreateDefaultBuilder()
            .ConfigureAppConfiguration(config =>
            {
                config.SetBasePath(AppContext.BaseDirectory);
                config.AddJsonFile("appsettings.json", optional: true, reloadOnChange: false);
            })
            .ConfigureLogging(logging =>
            {
                logging.ClearProviders();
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
                services.AddSingleton<IPdfRenderService, WinRtPdfRenderService>();
                services.AddSingleton<IPageMosaicService, PageMosaicService>();
                services.AddSingleton<IPdfEditService, PdfSharpEditService>();
                services.AddSingleton<MainViewModel>();
                services.AddTransient<MainWindow>();
            })
            .Build();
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
        _mainWindow = _host.Services.GetRequiredService<MainWindow>();

        var startupFiles = Environment.GetCommandLineArgs()
            .Skip(1)
            .Where(arg => !string.IsNullOrWhiteSpace(arg)
                && arg.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)
                && File.Exists(arg))
            .ToList();

        if (startupFiles.Count > 0)
        {
            _mainWindow.QueueStartupFiles(startupFiles);
        }

        _mainWindow.Activate();
    }
}
