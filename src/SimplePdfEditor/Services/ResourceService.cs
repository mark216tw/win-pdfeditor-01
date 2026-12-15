using Microsoft.Extensions.Logging;
using Microsoft.Windows.ApplicationModel.Resources;

namespace Com.Mark.SimplePdfEditor.Services;

public sealed class ResourceService : IResourceService
{
    private readonly ResourceLoader? _resourceLoader;
    private readonly ILogger<ResourceService> _logger;

    public ResourceService(ILogger<ResourceService> logger)
    {
        _logger = logger;
        try
        {
            _resourceLoader = new ResourceLoader();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "無法初始化 WinUI ResourceLoader，將回退至資源鍵值。");
            _resourceLoader = null;
        }
    }

    public string GetString(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return string.Empty;
        }

        try
        {
            var value = _resourceLoader?.GetString(key);
            return string.IsNullOrEmpty(value) ? key : value;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "讀取字串資源 {ResourceKey} 失敗。", key);
            return key;
        }
    }

    public string Format(string key, params object[] args)
    {
        var template = GetString(key);
        return string.Format(System.Globalization.CultureInfo.CurrentCulture, template, args);
    }
}
