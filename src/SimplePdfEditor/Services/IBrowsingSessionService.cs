using Com.Mark.SimplePdfEditor.Models;

namespace Com.Mark.SimplePdfEditor.Services;

public interface IBrowsingSessionService
{
    Task<BrowsingSessionState?> LoadAsync(CancellationToken cancellationToken = default);

    Task SaveAsync(BrowsingSessionState session, CancellationToken cancellationToken = default);

    void Clear();
}
