using Com.Mark.SimplePdfEditor.Models;

namespace Com.Mark.SimplePdfEditor.Services;

public interface IPageMosaicService
{
    Task<byte[]?> CreateMosaicPatchAsync(
        PdfPageModel page,
        double normalizedX,
        double normalizedY,
        double normalizedWidth,
        double normalizedHeight,
        CancellationToken cancellationToken = default);
}
