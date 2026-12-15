namespace Com.Mark.SimplePdfEditor.Services;

public interface IPdfRenderService
{
    Task<byte[]?> RenderPageAsync(
        string filePath,
        int pageIndex,
        uint targetWidthPixels,
        CancellationToken cancellationToken = default);

    void InvalidateFile(string filePath);
}
