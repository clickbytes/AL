using SkiaSharp;

namespace AL.Desktop;

internal sealed record QuickImage(SKBitmap Bitmap, string Format) :
    QuickDocument($"{Format} · {Bitmap.Width} × {Bitmap.Height}"), IDisposable
{
    internal static QuickImage Decode(byte[] encoded)
    {
        using var data = SKData.CreateCopy(encoded);
        using var codec = SKCodec.Create(data) ?? throw new InvalidDataException("This image cannot be decoded.");
        return Draw(codec.Info.Width, codec.Info.Height, codec.EncodedFormat.ToString(), bitmap =>
        {
            if (codec.GetPixels(bitmap.Info, bitmap.GetPixels()) != SKCodecResult.Success)
                throw new InvalidDataException("The image is incomplete or damaged.");
        });
    }

    internal static QuickImage Draw(int width, int height, string format, Action<SKBitmap> draw)
    {
        if (width is <= 0 or > 8192 || height is <= 0 or > 8192 || (long)width * height > 12_000_000)
            throw new InvalidDataException("Image exceeds the preview limit of 12 megapixels or 8192 pixels per side.");
        var bitmap = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        try
        {
            draw(bitmap);
            return new(bitmap, format);
        }
        catch
        {
            bitmap.Dispose();
            throw;
        }
    }

    public void Dispose() => Bitmap.Dispose();
}
