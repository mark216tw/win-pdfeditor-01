namespace Com.Mark.SimplePdfEditor.Helpers;

public static class MosaicHelper
{
    public const double DefaultBlockSizePoints = 8.0;
    public const double MinBlockSizePoints = 3.0;
    public const double MaxBlockSizePoints = 28.0;

    public static IReadOnlyList<double> BlockSizePresets { get; } = [4.0, 6.0, 8.0, 12.0, 16.0, 22.0];

    public static double ClampBlockSizePoints(double blockSizePoints) =>
        Math.Clamp(double.IsFinite(blockSizePoints) ? blockSizePoints : DefaultBlockSizePoints, MinBlockSizePoints, MaxBlockSizePoints);

    public static byte[] PixelateBgra(byte[] pixels, int width, int height, int blockSize)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        if (width <= 0 || height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "影像寬高必須大於 0。");
        }

        var expectedLength = width * height * 4;
        if (pixels.Length < expectedLength)
        {
            throw new ArgumentException("像素資料長度不足。", nameof(pixels));
        }

        var result = new byte[expectedLength];
        if (blockSize <= 1)
        {
            Array.Copy(pixels, result, expectedLength);
            return result;
        }

        for (var blockTop = 0; blockTop < height; blockTop += blockSize)
        {
            var blockBottom = Math.Min(blockTop + blockSize, height);
            for (var blockLeft = 0; blockLeft < width; blockLeft += blockSize)
            {
                var blockRight = Math.Min(blockLeft + blockSize, width);
                long b = 0;
                long g = 0;
                long r = 0;
                long a = 0;
                var count = 0;

                for (var y = blockTop; y < blockBottom; y++)
                {
                    var rowOffset = y * width * 4;
                    for (var x = blockLeft; x < blockRight; x++)
                    {
                        var offset = rowOffset + (x * 4);
                        b += pixels[offset];
                        g += pixels[offset + 1];
                        r += pixels[offset + 2];
                        a += pixels[offset + 3];
                        count++;
                    }
                }

                var averageB = (byte)Math.Clamp(Math.Round((double)b / count), 0, 255);
                var averageG = (byte)Math.Clamp(Math.Round((double)g / count), 0, 255);
                var averageR = (byte)Math.Clamp(Math.Round((double)r / count), 0, 255);
                var averageA = (byte)Math.Clamp(Math.Round((double)a / count), 0, 255);

                for (var y = blockTop; y < blockBottom; y++)
                {
                    var rowOffset = y * width * 4;
                    for (var x = blockLeft; x < blockRight; x++)
                    {
                        var offset = rowOffset + (x * 4);
                        result[offset] = averageB;
                        result[offset + 1] = averageG;
                        result[offset + 2] = averageR;
                        result[offset + 3] = averageA;
                    }
                }
            }
        }

        return result;
    }

    public static (byte[] Pixels, int Width, int Height) RotateClockwiseBgra(
        byte[] pixels,
        int width,
        int height,
        int degrees)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        var rotation = ((degrees % 360) + 360) % 360;
        if (rotation == 0)
        {
            return (pixels, width, height);
        }

        if (pixels.Length < width * height * 4)
        {
            throw new ArgumentException("像素資料長度不足。", nameof(pixels));
        }

        var targetWidth = rotation is 90 or 270 ? height : width;
        var targetHeight = rotation is 90 or 270 ? width : height;
        var result = new byte[targetWidth * targetHeight * 4];

        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var (targetX, targetY) = rotation switch
                {
                    90 => (height - 1 - y, x),
                    180 => (width - 1 - x, height - 1 - y),
                    _ => (y, width - 1 - x)
                };
                var sourceOffset = ((y * width) + x) * 4;
                var targetOffset = ((targetY * targetWidth) + targetX) * 4;
                result[targetOffset] = pixels[sourceOffset];
                result[targetOffset + 1] = pixels[sourceOffset + 1];
                result[targetOffset + 2] = pixels[sourceOffset + 2];
                result[targetOffset + 3] = pixels[sourceOffset + 3];
            }
        }

        return (result, targetWidth, targetHeight);
    }
}
