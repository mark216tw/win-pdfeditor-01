namespace Com.Mark.SimplePdfEditor.Helpers;

public static class OcrImageHelper
{
    public const int MinRenderWidth = 1200;
    public const int DefaultMaxRenderWidth = 3600;
    public const double DesiredRegionLongSidePixels = 1400.0;

    /// <summary>
    /// 依據來源頁面裁切比例與 OCR 引擎最大影像尺寸上限，計算最佳頁面渲染寬度。
    /// </summary>
    public static uint CalculateRenderWidth(
        NormalizedRect sourceRect,
        double pageBaseWidthPoints,
        double pageBaseHeightPoints,
        int maxImageDimension = DefaultMaxRenderWidth)
    {
        var safeMax = Math.Clamp(maxImageDimension, MinRenderWidth, DefaultMaxRenderWidth);
        var fractionLongSide = Math.Max(sourceRect.Width, sourceRect.Height);
        var desiredWidth = DesiredRegionLongSidePixels / Math.Max(0.05, fractionLongSide);

        // 若頁面為直向（高度大於寬度），需確保渲染後高度亦不超過 maxImageDimension
        var widthPoints = Math.Max(1.0, pageBaseWidthPoints);
        var heightPoints = Math.Max(1.0, pageBaseHeightPoints);
        var aspectRatio = heightPoints / widthPoints;
        var maxWidthByHeight = aspectRatio > 1.0
            ? (int)Math.Floor(safeMax / aspectRatio)
            : safeMax;

        var upperBound = Math.Max(256, Math.Min(safeMax, maxWidthByHeight));
        var lowerBound = Math.Min(MinRenderWidth, upperBound);
        return (uint)Math.Clamp((int)Math.Round(desiredWidth), lowerBound, upperBound);
    }

    /// <summary>
    /// 從整頁 BGRA 緩衝區裁切指定標準化區域，並依頁面旋轉角度轉正為視覺正向影像。
    /// </summary>
    public static (byte[] Pixels, int Width, int Height) CropAndOrientBgra(
        byte[] pageBgraPixels,
        int pageWidth,
        int pageHeight,
        NormalizedRect sourceRect,
        int rotationDegrees)
    {
        ArgumentNullException.ThrowIfNull(pageBgraPixels);
        if (pageWidth <= 0 || pageHeight <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(pageWidth), "影像寬高必須大於 0。");
        }

        if (pageBgraPixels.Length < pageWidth * pageHeight * 4)
        {
            throw new ArgumentException("像素資料長度不足。", nameof(pageBgraPixels));
        }

        var left = Math.Clamp((int)Math.Floor(sourceRect.X * pageWidth), 0, pageWidth - 1);
        var top = Math.Clamp((int)Math.Floor(sourceRect.Y * pageHeight), 0, pageHeight - 1);
        var right = Math.Clamp((int)Math.Ceiling((sourceRect.X + sourceRect.Width) * pageWidth), left + 1, pageWidth);
        var bottom = Math.Clamp((int)Math.Ceiling((sourceRect.Y + sourceRect.Height) * pageHeight), top + 1, pageHeight);

        var regionWidth = right - left;
        var regionHeight = bottom - top;

        byte[] cropped;
        if (left == 0 && top == 0 && regionWidth == pageWidth && regionHeight == pageHeight)
        {
            cropped = pageBgraPixels;
        }
        else
        {
            cropped = new byte[regionWidth * regionHeight * 4];
            var rowBytes = regionWidth * 4;
            for (var row = 0; row < regionHeight; row++)
            {
                var sourceOffset = ((top + row) * pageWidth + left) * 4;
                var targetOffset = row * rowBytes;
                Buffer.BlockCopy(pageBgraPixels, sourceOffset, cropped, targetOffset, rowBytes);
            }
        }

        return MosaicHelper.RotateClockwiseBgra(cropped, regionWidth, regionHeight, rotationDegrees);
    }
}
