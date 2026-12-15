namespace Com.Mark.SimplePdfEditor.Models;

public sealed class RecentFileItem
{
    public required string FilePath { get; init; }

    public required string FileName { get; init; }

    public required string DirectoryName { get; init; }

    public bool Exists { get; init; }
}
