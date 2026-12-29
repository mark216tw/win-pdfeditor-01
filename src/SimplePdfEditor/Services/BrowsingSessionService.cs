using System.Text.Json;
using System.Text.Json.Serialization;
using Com.Mark.SimplePdfEditor.Models;
using Microsoft.Extensions.Logging;

namespace Com.Mark.SimplePdfEditor.Services;

public sealed class BrowsingSessionService : IBrowsingSessionService
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = false,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly string _sessionFilePath;
    private readonly ILogger<BrowsingSessionService> _logger;

    public BrowsingSessionService(ILogger<BrowsingSessionService> logger)
        : this(logger, Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Com.Mark.SimplePdfEditor",
            "browsing-session.json"))
    {
    }

    public BrowsingSessionService(ILogger<BrowsingSessionService> logger, string sessionFilePath)
    {
        _logger = logger;
        _sessionFilePath = sessionFilePath;
    }

    public async Task<BrowsingSessionState?> LoadAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            if (!File.Exists(_sessionFilePath))
            {
                return null;
            }

            await using var stream = File.OpenRead(_sessionFilePath);
            var session = await JsonSerializer.DeserializeAsync<BrowsingSessionState>(
                stream,
                SerializerOptions,
                cancellationToken).ConfigureAwait(false);
            if (session is null || session.Version != BrowsingSessionState.CurrentVersion || session.Tabs is null)
            {
                _logger.LogWarning("忽略格式不符的瀏覽狀態檔：{SessionPath}", _sessionFilePath);
                return null;
            }

            return session;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "讀取瀏覽狀態檔 {SessionPath} 失敗。", _sessionFilePath);
            return null;
        }
    }

    public async Task<bool> SaveAsync(BrowsingSessionState session, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);

        var directory = Path.GetDirectoryName(_sessionFilePath);
        var tempPath = Path.Combine(
            string.IsNullOrEmpty(directory) ? Path.GetTempPath() : directory,
            $".{Path.GetFileName(_sessionFilePath)}.{Guid.NewGuid():N}.tmp");

        try
        {
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            await using (var stream = File.Create(tempPath))
            {
                await JsonSerializer.SerializeAsync(stream, session, SerializerOptions, cancellationToken)
                    .ConfigureAwait(false);
            }

            File.Move(tempPath, _sessionFilePath, overwrite: true);
            return true;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "儲存瀏覽狀態檔 {SessionPath} 失敗。", _sessionFilePath);
            TryDeleteFile(tempPath);
            return false;
        }
    }

    public void Clear()
    {
        try
        {
            if (File.Exists(_sessionFilePath))
            {
                File.Delete(_sessionFilePath);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "清除瀏覽狀態檔 {SessionPath} 失敗。", _sessionFilePath);
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // 忽略暫存檔清理失敗
        }
    }
}
