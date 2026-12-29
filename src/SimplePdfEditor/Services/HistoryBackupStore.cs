using System.Diagnostics;

namespace Com.Mark.SimplePdfEditor.Services;

/// <summary>
/// 覆寫來源 PDF 前的備份，讓儲存後仍可復原。備份放在暫存資料夾，關閉分頁或下次啟動時清除。
/// </summary>
public static class HistoryBackupStore
{
    public static string RootDirectory { get; } = Path.Combine(Path.GetTempPath(), "SimplePdfEditorHistory");

    public static string Create(string sourcePath)
    {
        var directory = Path.Combine(RootDirectory, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var backupPath = Path.Combine(directory, Path.GetFileName(sourcePath));
        File.Copy(sourcePath, backupPath);
        return backupPath;
    }

    public static bool IsBackup(string? path) =>
        path is not null && path.StartsWith(RootDirectory, StringComparison.OrdinalIgnoreCase);

    public static void Delete(string backupPath)
    {
        try
        {
            if (IsBackup(backupPath) && Path.GetDirectoryName(backupPath) is { } directory && Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 清理失敗時留待下次啟動
        }
    }

    /// <summary>刪除先前執行留下且未被引用的備份。本次執行建立的備份由所屬分頁負責清除。</summary>
    public static void DeleteUnreferenced(IEnumerable<string> referencedPaths)
    {
        if (!Directory.Exists(RootDirectory))
        {
            return;
        }

        var keep = referencedPaths
            .Select(Path.GetDirectoryName)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        DateTime processStart;
        using (var process = Process.GetCurrentProcess())
        {
            processStart = process.StartTime.ToUniversalTime();
        }

        foreach (var directory in Directory.EnumerateDirectories(RootDirectory))
        {
            if (!keep.Contains(directory) && Directory.GetCreationTimeUtc(directory) < processStart)
            {
                Delete(Path.Combine(directory, "_"));
            }
        }
    }
}
