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

        using var stream = await CreateStreamAsync(imageBytes);
        var bitmap = new BitmapImage();
        await bitmap.SetSourceAsync(stream);
        return bitmap;
    }

    public static async Task<(uint Width, uint Height)?> GetPixelSizeAsync(byte[]? imageBytes)
    {
        if (imageBytes is null || imageBytes.Length == 0)
        {
            return null;
        }

        using var stream = await CreateStreamAsync(imageBytes);
        var decoder = await BitmapDecoder.CreateAsync(stream);
        return (decoder.PixelWidth, decoder.PixelHeight);
    }

    private static async Task<InMemoryRandomAccessStream> CreateStreamAsync(byte[] imageBytes)
    {
        var stream = new InMemoryRandomAccessStream();
        using (var writer = new DataWriter(stream.GetOutputStreamAt(0)))
        {
            writer.WriteBytes(imageBytes);
            await writer.StoreAsync();
            writer.DetachStream();
        }

        stream.Seek(0);
        return stream;
    }
}
