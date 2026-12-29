namespace Com.Mark.SimplePdfEditor.Models;

public sealed record SourceFileStamp(string Path, long Length, DateTime LastWriteTimeUtc);
