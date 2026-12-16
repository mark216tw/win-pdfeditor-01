using Com.Mark.SimplePdfEditor.Models;

namespace Com.Mark.SimplePdfEditor.Services;

public interface IPdfRenderService
{
    Task<byte[]?> RenderPageAsync(
        string filePath,
        int pageIndex,
        uint targetWidthPixels,
        CancellationToken cancellationToken = default);

    Task<RenderedPageBitmap?> RenderPageBgraAsync(
        string filePath,
        int pageIndex,
        uint targetWidthPixels,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<RenderedPageBitmap?>(null);

    void InvalidateFile(string filePath);
}
