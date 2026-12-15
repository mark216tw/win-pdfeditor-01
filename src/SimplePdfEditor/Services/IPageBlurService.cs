using Com.Mark.SimplePdfEditor.Models;

namespace Com.Mark.SimplePdfEditor.Services;

public interface IPageBlurService
{
    Task<byte[]?> CreateBlurPatchAsync(
        PdfPageModel page,
        double normalizedX,
        double normalizedY,
        double normalizedWidth,
        double normalizedHeight,
        CancellationToken cancellationToken = default);
}
