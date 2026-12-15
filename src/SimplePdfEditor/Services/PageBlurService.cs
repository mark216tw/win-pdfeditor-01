using System.Runtime.InteropServices.WindowsRuntime;
using Com.Mark.SimplePdfEditor.Helpers;
using Com.Mark.SimplePdfEditor.Models;
using Microsoft.Extensions.Logging;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace Com.Mark.SimplePdfEditor.Services;

public sealed class PageBlurService : IPageBlurService
{
    private const double BlurSigmaPoints = 6.0;
    private const int MinRenderWidth = 600;
    private const int MaxRenderWidth = 3600;
    private const double DesiredPatchLongSide = 1000.0;

    private readonly IPdfRenderService _renderService;
    private readonly ILogger<PageBlurService> _logger;

    public PageBlurService(IPdfRenderService renderService, ILogger<PageBlurService> logger)
    {
        _renderService = renderService;
        _logger = logger;
    }

    public async Task<byte[]?> CreateBlurPatchAsync(
        PdfPageModel page,
        double normalizedX,
        double normalizedY,
        double normalizedWidth,
        double normalizedHeight,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (page.IsBlankPage)
        {
            return null;
        }

        var sourceRect = BlurRegionHelper.ToSourceRect(
            normalizedX,
            normalizedY,
            normalizedWidth,
            normalizedHeight,
            page.RotationDegrees);
        if (sourceRect.Width <= 0.0005 || sourceRect.Height <= 0.0005)
        {
            return null;
        }

        var fractionLongSide = Math.Max(sourceRect.Width, sourceRect.Height);
        var desiredWidth = DesiredPatchLongSide / Math.Max(0.02, fractionLongSide);
        var renderWidth = (uint)Math.Clamp(desiredWidth, MinRenderWidth, MaxRenderWidth);

        var pageBytes = await _renderService.RenderPageAsync(
            page.SourceFilePath!,
            page.SourcePageIndex,
            renderWidth,
            cancellationToken).ConfigureAwait(false);
        if (pageBytes is null || pageBytes.Length == 0)
        {
            throw new InvalidOperationException("無法渲染頁面內容以產生高斯模糊。");
        }

        var (pixels, pixelWidth, pixelHeight) = await DecodeToBgraAsync(pageBytes, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        var left = Math.Clamp((int)Math.Floor(sourceRect.X * pixelWidth), 0, pixelWidth - 1);
        var top = Math.Clamp((int)Math.Floor(sourceRect.Y * pixelHeight), 0, pixelHeight - 1);
        var right = Math.Clamp((int)Math.Ceiling((sourceRect.X + sourceRect.Width) * pixelWidth), left + 1, pixelWidth);
        var bottom = Math.Clamp((int)Math.Ceiling((sourceRect.Y + sourceRect.Height) * pixelHeight), top + 1, pixelHeight);
        var regionWidth = right - left;
        var regionHeight = bottom - top;

        var pageWidthPoints = Math.Max(1.0, page.BaseWidthPoints);
        var pixelsPerPoint = pixelWidth / pageWidthPoints;
        var sigmaPixels = Math.Clamp(BlurSigmaPoints * pixelsPerPoint, 4.0, 120.0);
        var padding = (int)Math.Ceiling(sigmaPixels * 3.0) + 1;

        var paddedLeft = Math.Max(0, left - padding);
        var paddedTop = Math.Max(0, top - padding);
        var paddedRight = Math.Min(pixelWidth, right + padding);
        var paddedBottom = Math.Min(pixelHeight, bottom + padding);
        var paddedWidth = paddedRight - paddedLeft;
        var paddedHeight = paddedBottom - paddedTop;

        var padded = new byte[paddedWidth * paddedHeight * 4];
        for (var row = 0; row < paddedHeight; row++)
        {
            var sourceOffset = ((paddedTop + row) * pixelWidth + paddedLeft) * 4;
            var targetOffset = row * paddedWidth * 4;
            System.Buffer.BlockCopy(pixels, sourceOffset, padded, targetOffset, paddedWidth * 4);
        }

        var blurred = await Task.Run(
            () => GaussianBlurHelper.BlurBgra(padded, paddedWidth, paddedHeight, sigmaPixels),
            cancellationToken).ConfigureAwait(false);

        var patch = new byte[regionWidth * regionHeight * 4];
        var cropOffsetX = left - paddedLeft;
        var cropOffsetY = top - paddedTop;
        for (var row = 0; row < regionHeight; row++)
        {
            var sourceOffset = ((cropOffsetY + row) * paddedWidth + cropOffsetX) * 4;
            var targetOffset = row * regionWidth * 4;
            System.Buffer.BlockCopy(blurred, sourceOffset, patch, targetOffset, regionWidth * 4);
        }

        var (orientedPatch, orientedWidth, orientedHeight) = GaussianBlurHelper.RotateClockwiseBgra(
            patch,
            regionWidth,
            regionHeight,
            page.RotationDegrees);
        var png = await EncodePngAsync(orientedPatch, orientedWidth, orientedHeight, cancellationToken).ConfigureAwait(false);
        _logger.LogDebug(
            "已產生高斯模糊影像區塊：{Width}x{Height}，頁面渲染寬度 {RenderWidth}。",
            orientedWidth,
            orientedHeight,
            pixelWidth);
        return png;
    }

    private static async Task<(byte[] Pixels, int Width, int Height)> DecodeToBgraAsync(
        byte[] encodedBytes,
        CancellationToken cancellationToken)
    {
        using var stream = await CreateStreamAsync(encodedBytes, cancellationToken).ConfigureAwait(false);
        var decoder = await BitmapDecoder.CreateAsync(stream).AsTask(cancellationToken).ConfigureAwait(false);
        var transform = new BitmapTransform();
        var provider = await decoder.GetPixelDataAsync(
            BitmapPixelFormat.Bgra8,
            BitmapAlphaMode.Premultiplied,
            transform,
            ExifOrientationMode.IgnoreExifOrientation,
            ColorManagementMode.DoNotColorManage).AsTask(cancellationToken).ConfigureAwait(false);
        var pixels = provider.DetachPixelData();
        return (pixels, (int)decoder.PixelWidth, (int)decoder.PixelHeight);
    }

    private static async Task<byte[]> EncodePngAsync(
        byte[] pixels,
        int width,
        int height,
        CancellationToken cancellationToken)
    {
        using var stream = new InMemoryRandomAccessStream();
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream)
            .AsTask(cancellationToken)
            .ConfigureAwait(false);
        encoder.SetPixelData(
            BitmapPixelFormat.Bgra8,
            BitmapAlphaMode.Premultiplied,
            (uint)width,
            (uint)height,
            96,
            96,
            pixels);
        await encoder.FlushAsync().AsTask(cancellationToken).ConfigureAwait(false);

        stream.Seek(0);
        var buffer = new byte[stream.Size];
        await stream.ReadAsync(buffer.AsBuffer(), (uint)buffer.Length, InputStreamOptions.None)
            .AsTask(cancellationToken)
            .ConfigureAwait(false);
        return buffer;
    }

    private static async Task<InMemoryRandomAccessStream> CreateStreamAsync(
        byte[] bytes,
        CancellationToken cancellationToken)
    {
        var stream = new InMemoryRandomAccessStream();
        using (var writer = new DataWriter(stream.GetOutputStreamAt(0)))
        {
            writer.WriteBytes(bytes);
            await writer.StoreAsync().AsTask(cancellationToken).ConfigureAwait(false);
            writer.DetachStream();
        }

        stream.Seek(0);
        return stream;
    }
}
