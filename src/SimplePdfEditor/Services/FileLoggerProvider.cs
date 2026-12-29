using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging;

namespace Com.Mark.SimplePdfEditor.Services;

/// <summary>
/// 將紀錄寫入本機檔案，每日一檔、保留七天；正式版沒有除錯輸出時仍能追查錯誤。
/// 紀錄失敗一律忽略，不可影響應用程式本身。
/// </summary>
public sealed class FileLoggerProvider : ILoggerProvider
{
    private const long MaxFileBytes = 5 * 1024 * 1024;
    private const int RetentionDays = 7;

    private readonly string _directory;
    private readonly object _writeLock = new();

    public FileLoggerProvider()
        : this(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Com.Mark.SimplePdfEditor",
            "logs"))
    {
    }

    public FileLoggerProvider(string directory)
    {
        _directory = directory;
        DeleteExpiredFiles();
    }

    public ILogger CreateLogger(string categoryName) => new FileLogger(this, categoryName);

    public void Dispose()
    {
    }

    private void Write(string line)
    {
        try
        {
            lock (_writeLock)
            {
                Directory.CreateDirectory(_directory);
                var path = Path.Combine(_directory, $"app-{DateTime.Now:yyyyMMdd}.log");
                var file = new FileInfo(path);
                if (file.Exists && file.Length >= MaxFileBytes)
                {
                    File.Move(path, Path.ChangeExtension(path, ".old.log"), overwrite: true);
                }

                File.AppendAllText(path, line, Encoding.UTF8);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 磁碟已滿或無權限時放棄該筆紀錄
        }
    }

    private void DeleteExpiredFiles()
    {
        try
        {
            if (!Directory.Exists(_directory))
            {
                return;
            }

            var threshold = DateTime.UtcNow.AddDays(-RetentionDays);
            foreach (var path in Directory.EnumerateFiles(_directory, "app-*.log"))
            {
                if (File.GetLastWriteTimeUtc(path) < threshold)
                {
                    File.Delete(path);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 清理失敗留待下次啟動
        }
    }

    private sealed class FileLogger(FileLoggerProvider provider, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
            {
                return;
            }

            var builder = new StringBuilder()
                .Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture))
                .Append(" [").Append(logLevel).Append("] ")
                .Append(category).Append(": ")
                .AppendLine(formatter(state, exception));
            if (exception is not null)
            {
                builder.AppendLine(exception.ToString());
            }

            provider.Write(builder.ToString());
        }
    }
}
