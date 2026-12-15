using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace Com.Mark.SimplePdfEditor.Services;

public sealed class SingleInstanceCoordinator : IDisposable
{
    private const string MutexName = @"Local\Com.Mark.SimplePdfEditor.SingleInstance";
    private const string PipeName = "Com.Mark.SimplePdfEditor.Activation";
    private const int ConnectTimeoutMilliseconds = 5000;

    private Mutex? _mutex;
    private bool _ownsMutex;
    private CancellationTokenSource? _listenCts;
    private bool _disposed;

    public bool TryAcquire()
    {
        _mutex = new Mutex(initiallyOwned: true, MutexName, out var createdNew);
        _ownsMutex = createdNew;
        if (!createdNew)
        {
            _mutex.Dispose();
            _mutex = null;
        }

        return createdNew;
    }

    public static bool TrySendActivation(IReadOnlyList<string> filePaths)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out, PipeOptions.None);
            client.Connect(ConnectTimeoutMilliseconds);
            using var writer = new StreamWriter(client, new UTF8Encoding(false)) { AutoFlush = true };
            writer.WriteLine(JsonSerializer.Serialize(filePaths.ToList()));
            return true;
        }
        catch
        {
            return false;
        }
    }

    public void StartListening(Action<IReadOnlyList<string>> onActivated)
    {
        ArgumentNullException.ThrowIfNull(onActivated);
        _listenCts?.Cancel();
        _listenCts?.Dispose();
        _listenCts = new CancellationTokenSource();
        var token = _listenCts.Token;

        _ = Task.Run(async () =>
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    await using var server = new NamedPipeServerStream(
                        PipeName,
                        PipeDirection.In,
                        NamedPipeServerStream.MaxAllowedServerInstances,
                        PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous);
                    await server.WaitForConnectionAsync(token).ConfigureAwait(false);
                    using var reader = new StreamReader(server, Encoding.UTF8);
                    var line = await reader.ReadLineAsync(token).ConfigureAwait(false);
                    IReadOnlyList<string> files = [];
                    if (!string.IsNullOrWhiteSpace(line))
                    {
                        files = JsonSerializer.Deserialize<List<string>>(line) ?? [];
                    }

                    onActivated(files);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch
                {
                    // 繼續等待下一次啟動通知
                }
            }
        }, token);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _listenCts?.Cancel();
        _listenCts?.Dispose();
        if (_mutex is not null)
        {
            try
            {
                if (_ownsMutex)
                {
                    _mutex.ReleaseMutex();
                }
            }
            catch
            {
                // 忽略釋放失敗
            }

            _mutex.Dispose();
            _mutex = null;
        }
    }
}
