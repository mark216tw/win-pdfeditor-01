using Com.Mark.SimplePdfEditor.Helpers;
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
        double blockSizePoints = MosaicHelper.DefaultBlockSizePoints,
        CancellationToken cancellationToken = default);
}
