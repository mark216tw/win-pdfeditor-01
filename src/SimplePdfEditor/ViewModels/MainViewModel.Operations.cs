using Com.Mark.SimplePdfEditor.Models;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Com.Mark.SimplePdfEditor.ViewModels;

public sealed partial class MainViewModel
{
    private OperationScope? _operation;

    /// <summary>存檔、匯出、列印、合併等可取消的作業進行中。</summary>
    [ObservableProperty]
    public partial bool IsOperationRunning { get; set; }

    [ObservableProperty]
    public partial string BusyMessage { get; set; } = string.Empty;

    /// <summary>0 到 100；<see cref="IsBusyProgressIndeterminate"/> 為 true 時忽略。</summary>
    [ObservableProperty]
    public partial double BusyProgress { get; set; }

    [ObservableProperty]
    public partial bool IsBusyProgressIndeterminate { get; set; } = true;

    [ObservableProperty]
    public partial bool CanCancelOperation { get; set; }

    public void CancelOperation()
    {
        if (_operation is null || !CanCancelOperation)
        {
            return;
        }

        CanCancelOperation = false;
        IsBusyProgressIndeterminate = true;
        BusyMessage = _resourceService.GetString("BusyCancelling");
        _operation.Cancel();
    }

    private OperationScope BeginOperation(string messageKey, CancellationToken cancellationToken)
    {
        var scope = new OperationScope(this, _resourceService.GetString(messageKey), cancellationToken);
        _operation = scope;
        BusyMessage = scope.Message;
        BusyProgress = 0;
        IsBusyProgressIndeterminate = true;
        CanCancelOperation = true;
        IsOperationRunning = true;
        IsBusy = true;
        return scope;
    }

    private sealed class OperationScope : IDisposable
    {
        private readonly MainViewModel _owner;
        private readonly CancellationTokenSource _cancellation;

        public OperationScope(MainViewModel owner, string message, CancellationToken cancellationToken)
        {
            _owner = owner;
            Message = message;
            _cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            Token = _cancellation.Token;

            // Progress<T> 於建立時擷取 UI 執行緒，背景回報會自動轉回
            Progress = new Progress<OperationProgress>(Report);
        }

        public string Message { get; }

        public CancellationToken Token { get; }

        public IProgress<OperationProgress> Progress { get; }

        public void Cancel() => _cancellation.Cancel();

        private void Report(OperationProgress value)
        {
            // 忽略作業結束或取消後才送達的回報
            if (!ReferenceEquals(_owner._operation, this) || Token.IsCancellationRequested || value.Total <= 0)
            {
                return;
            }

            var finishing = value.Completed >= value.Total;
            _owner.IsBusyProgressIndeterminate = finishing;
            _owner.BusyProgress = 100.0 * value.Completed / value.Total;
            _owner.BusyMessage = finishing
                ? _owner._resourceService.GetString("BusyFinishing")
                : $"{Message}（{value.Completed} / {value.Total}）";
        }

        public void Dispose()
        {
            if (ReferenceEquals(_owner._operation, this))
            {
                _owner._operation = null;
                _owner.CanCancelOperation = false;
                _owner.IsOperationRunning = false;
                _owner.IsBusy = false;
            }

            _cancellation.Dispose();
        }
    }
}
