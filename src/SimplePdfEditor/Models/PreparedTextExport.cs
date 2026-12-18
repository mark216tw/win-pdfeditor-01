namespace Com.Mark.SimplePdfEditor.Models;

public sealed class PreparedTextExport
{
    public required TextExportFormat Format { get; init; }

    public required string Content { get; init; }

    public int SelectedPageCount { get; init; }

    public int ExportedPageCount { get; init; }

    public bool HasText => ExportedPageCount > 0 && !string.IsNullOrEmpty(Content);
}
