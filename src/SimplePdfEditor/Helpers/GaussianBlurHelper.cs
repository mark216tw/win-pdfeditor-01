namespace Com.Mark.SimplePdfEditor.Helpers;

public static class GaussianBlurHelper
{
    public static byte[] BlurBgra(byte[] pixels, int width, int height, double sigma)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        if (width <= 0 || height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "影像尺寸必須大於 0。");
        }

        var expectedLength = width * height * 4;
        if (pixels.Length < expectedLength)
        {
            throw new ArgumentException("像素資料長度不足。", nameof(pixels));
        }

        var result = new byte[expectedLength];
        if (sigma <= 0.01)
        {
            Array.Copy(pixels, result, expectedLength);
            return result;
        }

        var radius = Math.Max(1, (int)Math.Ceiling(sigma * 3.0));
        var kernel = CreateKernel(sigma, radius);
        var intermediate = new byte[expectedLength];

        Parallel.For(0, height, y =>
        {
            var rowOffset = y * width * 4;
            for (var x = 0; x < width; x++)
            {
                var r = 0.0;
                var g = 0.0;
                var b = 0.0;
                var a = 0.0;

                for (var k = -radius; k <= radius; k++)
                {
                    var sx = Math.Clamp(x + k, 0, width - 1);
                    var weight = kernel[k + radius];
                    var offset = rowOffset + (sx * 4);
                    b += pixels[offset] * weight;
                    g += pixels[offset + 1] * weight;
                    r += pixels[offset + 2] * weight;
                    a += pixels[offset + 3] * weight;
                }

                var target = rowOffset + (x * 4);
                intermediate[target] = ToByte(b);
                intermediate[target + 1] = ToByte(g);
                intermediate[target + 2] = ToByte(r);
                intermediate[target + 3] = ToByte(a);
            }
        });

        var stride = width * 4;
        Parallel.For(0, width, x =>
        {
            for (var y = 0; y < height; y++)
            {
                var r = 0.0;
                var g = 0.0;
                var b = 0.0;
                var a = 0.0;

                for (var k = -radius; k <= radius; k++)
                {
                    var sy = Math.Clamp(y + k, 0, height - 1);
                    var weight = kernel[k + radius];
                    var offset = (sy * stride) + (x * 4);
                    b += intermediate[offset] * weight;
                    g += intermediate[offset + 1] * weight;
                    r += intermediate[offset + 2] * weight;
                    a += intermediate[offset + 3] * weight;
                }

                var target = (y * stride) + (x * 4);
                result[target] = ToByte(b);
                result[target + 1] = ToByte(g);
                result[target + 2] = ToByte(r);
                result[target + 3] = ToByte(a);
            }
        });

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

    private static double[] CreateKernel(double sigma, int radius)
    {
        var kernel = new double[(radius * 2) + 1];
        var sum = 0.0;
        var twoSigmaSquared = 2.0 * sigma * sigma;
        for (var i = -radius; i <= radius; i++)
        {
            var value = Math.Exp(-(i * i) / twoSigmaSquared);
            kernel[i + radius] = value;
            sum += value;
        }

        for (var i = 0; i < kernel.Length; i++)
        {
            kernel[i] /= sum;
        }

        return kernel;
    }

    private static byte ToByte(double value)
    {
        return (byte)Math.Clamp(Math.Round(value), 0, 255);
    }
}
