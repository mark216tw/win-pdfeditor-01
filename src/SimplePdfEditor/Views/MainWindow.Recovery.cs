using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Com.Mark.SimplePdfEditor.Views;

public sealed partial class MainWindow : Window
{
    // ─── 當機復原 ──────────────────────────────────────────────

    private static readonly TimeSpan RecoveryAutoSaveInterval = TimeSpan.FromSeconds(15);

    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _recoveryTimer;
    private bool _isRecoveryPending;

    private async Task RestoreAfterCrashAsync()
    {
        try
        {
            var session = await _viewModel.LoadRecoveryAsync();
            if (session is null)
            {
                return;
            }

            _isRecoveryPending = true;
            await WaitForXamlRootAsync();
            var names = string.Join("\n", session.Tabs.Select(t => System.IO.Path.GetFileName(t.FilePath)));
            var restore = await _dialogService.ConfirmActionAsync(
                _resourceService.GetString("DialogRecoveryTitle"),
                _resourceService.Format("DialogRecoveryMessage", names),
                _resourceService.GetString("DialogRecoveryRestore"),
                _resourceService.GetString("DialogDiscard"));
            if (restore)
            {
                await _viewModel.RestoreRecoveryAsync(session, _dialogService.PromptPdfPasswordAsync);
            }
            else
            {
                _viewModel.ClearRecovery();
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "檢查當機復原內容失敗。");
        }
        finally
        {
            _isRecoveryPending = false;
        }
    }

    private Task WaitForXamlRootAsync()
    {
        if (RootGrid.XamlRoot is not null && RootGrid.IsLoaded)
        {
            return Task.CompletedTask;
        }

        var loaded = new TaskCompletionSource();
        void OnLoaded(object sender, RoutedEventArgs e)
        {
            RootGrid.Loaded -= OnLoaded;
            loaded.TrySetResult();
        }

        RootGrid.Loaded += OnLoaded;
        return loaded.Task;
    }

    private void StartRecoveryAutoSave()
    {
        _recoveryTimer = DispatcherQueue.CreateTimer();
        _recoveryTimer.Interval = RecoveryAutoSaveInterval;
        _recoveryTimer.Tick += async (_, _) => await _viewModel.AutoSaveRecoveryAsync();
        _recoveryTimer.Start();
    }
}
