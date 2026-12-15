using System.Text.Json;
using Com.Mark.SimplePdfEditor.Models;
using Microsoft.Extensions.Logging;

namespace Com.Mark.SimplePdfEditor.Services;

public sealed class SettingsService : ISettingsService
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true
    };

    private readonly string _settingsFilePath;
    private readonly ILogger<SettingsService> _logger;

    public SettingsService(ILogger<SettingsService> logger)
        : this(logger, Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Com.Mark.SimplePdfEditor",
            "settings.json"))
    {
    }

    public SettingsService(ILogger<SettingsService> logger, string settingsFilePath)
    {
        _logger = logger;
        _settingsFilePath = settingsFilePath;
    }

    public async Task<UserSettings> LoadAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            if (!File.Exists(_settingsFilePath))
            {
                return new UserSettings();
            }

            await using var stream = File.OpenRead(_settingsFilePath);
            var settings = await JsonSerializer.DeserializeAsync<UserSettings>(
                stream,
                SerializerOptions,
                cancellationToken).ConfigureAwait(false);
            return settings ?? new UserSettings();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "讀取使用者設定檔 {SettingsPath} 失敗，改用預設設定。", _settingsFilePath);
            return new UserSettings();
        }
    }

    public async Task SaveAsync(UserSettings settings, CancellationToken cancellationToken = default)
    {
        try
        {
            var directory = Path.GetDirectoryName(_settingsFilePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            await using var stream = File.Create(_settingsFilePath);
            await JsonSerializer.SerializeAsync(
                stream,
                settings,
                SerializerOptions,
                cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "儲存使用者設定檔 {SettingsPath} 失敗。", _settingsFilePath);
        }
    }
}
