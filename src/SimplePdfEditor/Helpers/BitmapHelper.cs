using System.Runtime.InteropServices.WindowsRuntime;
using Com.Mark.SimplePdfEditor.Models;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace Com.Mark.SimplePdfEditor.Helpers;

public static class BitmapHelper
{
    public static async Task<BitmapImage?> FromBytesAsync(byte[]? imageBytes)
    {
        if (imageBytes is null || imageBytes.Length == 0)
        {
            return null;
        }

        using var memoryStream = new MemoryStream(imageBytes, writable: false);
        using var randomAccessStream = memoryStream.AsRandomAccessStream();
        var bitmap = new BitmapImage();
        await bitmap.SetSourceAsync(randomAccessStream);
        return bitmap;
    }

    public static async Task<RenderedPageBitmap?> DecodeBgraAsync(byte[]? imageBytes)
    {
        if (imageBytes is null || imageBytes.Length == 0)
        {
            return null;
        }

        using var memoryStream = new MemoryStream(imageBytes, writable: false);
        using var randomAccessStream = memoryStream.AsRandomAccessStream();
        var decoder = await BitmapDecoder.CreateAsync(randomAccessStream);
        var pixels = await decoder.GetPixelDataAsync(
            BitmapPixelFormat.Bgra8,
            BitmapAlphaMode.Premultiplied,
            new BitmapTransform(),
            ExifOrientationMode.IgnoreExifOrientation,
            ColorManagementMode.DoNotColorManage);
        return new RenderedPageBitmap(pixels.DetachPixelData(), (int)decoder.PixelWidth, (int)decoder.PixelHeight);
    }

    public static WriteableBitmap? FromBgraPixels(byte[]? bgraPixels, int width, int height)
    {
        if (bgraPixels is null || bgraPixels.Length == 0 || width <= 0 || height <= 0)
        {
            return null;
        }

        var expectedBytes = width * height * 4;
        if (bgraPixels.Length < expectedBytes)
        {
            return null;
        }

        var bitmap = new WriteableBitmap(width, height);
        using (var stream = bitmap.PixelBuffer.AsStream())
        {
            stream.Write(bgraPixels, 0, expectedBytes);
        }

        bitmap.Invalidate();
        return bitmap;
    }

    public static async Task<(uint Width, uint Height)?> GetPixelSizeAsync(byte[]? imageBytes)
    {
        if (imageBytes is null || imageBytes.Length == 0)
        {
            return null;
        }

        using var memoryStream = new MemoryStream(imageBytes, writable: false);
        using var randomAccessStream = memoryStream.AsRandomAccessStream();
        var decoder = await BitmapDecoder.CreateAsync(randomAccessStream);
        return (decoder.PixelWidth, decoder.PixelHeight);
    }
}
