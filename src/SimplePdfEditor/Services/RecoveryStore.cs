using Com.Mark.SimplePdfEditor.Models;
using Microsoft.Extensions.Logging;

namespace Com.Mark.SimplePdfEditor.Services;

public sealed class RecoveryStore : IRecoveryStore
{
    private readonly BrowsingSessionService _inner;
    private readonly ILogger<BrowsingSessionService> _logger;
    private readonly string _filePath;

    public RecoveryStore(ILogger<BrowsingSessionService> logger)
        : this(logger, Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Com.Mark.SimplePdfEditor",
            "recovery.json"))
    {
    }

    public RecoveryStore(ILogger<BrowsingSessionService> logger, string filePath)
    {
        _logger = logger;
        _filePath = filePath;
        _inner = new BrowsingSessionService(logger, filePath);
    }

    public Task<BrowsingSessionState?> LoadAsync(CancellationToken cancellationToken = default) =>
        _inner.LoadAsync(cancellationToken);

    public Task<bool> SaveAsync(BrowsingSessionState session, CancellationToken cancellationToken = default) =>
        _inner.SaveAsync(session, cancellationToken);

    public void Clear() => _inner.Clear();

    public string? Preserve()
    {
        try
        {
            var copyPath = Path.ChangeExtension(_filePath, ".unrestored.json");
            File.Copy(_filePath, copyPath, overwrite: true);
            return copyPath;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "保留復原檔複本失敗。");
            return null;
        }
    }
}
