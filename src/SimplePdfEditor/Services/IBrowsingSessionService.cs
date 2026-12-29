using Com.Mark.SimplePdfEditor.Models;

namespace Com.Mark.SimplePdfEditor.Services;

public interface IBrowsingSessionService
{
    Task<BrowsingSessionState?> LoadAsync(CancellationToken cancellationToken = default);

    /// <summary>寫入狀態檔；失敗時回傳 false。</summary>
    Task<bool> SaveAsync(BrowsingSessionState session, CancellationToken cancellationToken = default);

    void Clear();
}
