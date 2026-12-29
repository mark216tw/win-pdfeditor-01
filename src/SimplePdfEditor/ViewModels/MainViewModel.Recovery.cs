using Com.Mark.SimplePdfEditor.Models;
using Com.Mark.SimplePdfEditor.Services;
using Microsoft.Extensions.Logging;

namespace Com.Mark.SimplePdfEditor.ViewModels;

public sealed partial class MainViewModel
{
    private readonly IRecoveryStore? _recoveryStore;
    private readonly SemaphoreSlim _recoveryLock = new(1, 1);
    private string _recoverySignature = string.Empty;
    private bool _recoveryClosed;

    /// <summary>有未儲存的變更時寫入復原檔，全部儲存後移除。需在 UI 執行緒呼叫。</summary>
    public async Task AutoSaveRecoveryAsync()
    {
        if (_recoveryStore is null || IsBusy || !await _recoveryLock.WaitAsync(0))
        {
            return;
        }

        try
        {
            if (_recoveryClosed)
            {
                return;
            }

            var dirty = Documents.Where(d => d.IsDirty).ToList();
            var signature = string.Join('|', dirty.Select(d => $"{d.TabId}:{d.Revision}"));
            if (signature == _recoverySignature)
            {
                return;
            }

            if (dirty.Count == 0)
            {
                _recoveryStore.Clear();
            }
            else
            {
                var tabs = dirty.Select(CreateSessionTab).ToList();
                var session = new BrowsingSessionState { ActiveTabIndex = 0, Tabs = tabs };
                var saved = await Task.Run(() =>
                {
                    foreach (var tab in tabs)
                    {
                        tab.SourceStamps = CaptureStamps(tab);
                    }

                    return _recoveryStore.SaveAsync(session);
                });
                if (!saved)
                {
                    return;
                }
            }

            _recoverySignature = signature;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "寫入當機復原檔失敗。");
        }
        finally
        {
            _recoveryLock.Release();
        }
    }

    /// <summary>正常關閉時移除復原檔，之後不再寫入。</summary>
    public async Task DiscardRecoveryAsync()
    {
        await _recoveryLock.WaitAsync();
        try
        {
            _recoveryClosed = true;
            _recoveryStore?.Clear();
        }
        finally
        {
            _recoveryLock.Release();
        }
    }

    /// <summary>上次未正常結束時留下的未儲存文件。</summary>
    public async Task<BrowsingSessionState?> LoadRecoveryAsync()
    {
        if (_recoveryStore is null)
        {
            return null;
        }

        var session = await _recoveryStore.LoadAsync();
        return session is { Tabs.Count: > 0 } ? session : null;
    }

    public void ClearRecovery() => _recoveryStore?.Clear();

    /// <summary>還原復原檔中的文件；來源檔案遺失、已變動或未輸入密碼的文件不套用。</summary>
    public async Task RestoreRecoveryAsync(
        BrowsingSessionState session,
        Func<string, bool, Task<string?>>? passwordPrompt,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        var skipped = new List<string>();
        foreach (var tabState in session.Tabs)
        {
            if (tabState.Pages is not { Count: > 0 } || string.IsNullOrWhiteSpace(tabState.FilePath))
            {
                continue;
            }

            try
            {
                if (!IsUnchanged(tabState) || !await UnlockSourcesAsync(tabState, passwordPrompt, cancellationToken))
                {
                    skipped.Add(Path.GetFileName(tabState.FilePath));
                    continue;
                }

                var tab = CreateRestoredTab(tabState);
                Documents.Add(tab);
                ActiveDocument = tab;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "復原文件失敗：{FilePath}", tabState.FilePath);
                skipped.Add(Path.GetFileName(tabState.FilePath));
            }
        }

        if (skipped.Count > 0)
        {
            var copyPath = _recoveryStore?.Preserve() ?? string.Empty;
            ShowError(_resourceService.Format("ErrorRecoverySkipped", string.Join("、", skipped), copyPath));
        }
    }

    private async Task<bool> UnlockSourcesAsync(
        BrowsingSessionTab tabState,
        Func<string, bool, Task<string?>>? passwordPrompt,
        CancellationToken cancellationToken)
    {
        foreach (var path in GetSourcePaths(tabState))
        {
            if (await LoadPagesWithPasswordAsync(path, passwordPrompt, cancellationToken) is null)
            {
                return false;
            }
        }

        return true;
    }

    private static IEnumerable<string> GetSourcePaths(BrowsingSessionTab tab) =>
        tab.Pages
            .Select(p => p.SourceFilePath)
            .OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase);

    private static List<SourceFileStamp> CaptureStamps(BrowsingSessionTab tab) =>
        GetSourcePaths(tab)
            .Select(path => new FileInfo(path))
            .Where(file => file.Exists)
            .Select(file => new SourceFileStamp(file.FullName, file.Length, file.LastWriteTimeUtc))
            .ToList();

    private static bool IsUnchanged(BrowsingSessionTab tab)
    {
        if (!GetSourcePaths(tab).All(File.Exists))
        {
            return false;
        }

        return (tab.SourceStamps ?? []).All(stamp =>
        {
            var file = new FileInfo(stamp.Path);
            return file.Exists && file.Length == stamp.Length && file.LastWriteTimeUtc == stamp.LastWriteTimeUtc;
        });
    }
}
