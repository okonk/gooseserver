using System.Runtime.InteropServices;
using SkiaSharp;

namespace Goose.Tools.SpriteBundle;

public sealed class RgbaImage : IDisposable
{
    private readonly SKBitmap _bitmap;

    public RgbaImage(int width, int height, SKColor fill = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        // Unpremul keeps the RGB carried under a zero alpha; premultiplying would discard it.
        _bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        Pixels.Fill(Pack(fill));
    }

    public int Width => _bitmap.Width;
    public int Height => _bitmap.Height;

    public SKColor this[int x, int y]
    {
        get
        {
            var bytes = MemoryMarshal.AsBytes(Row(y).Slice(x, 1));
            return new SKColor(bytes[0], bytes[1], bytes[2], bytes[3]);
        }
        set => Row(y)[x] = Pack(value);
    }

    public Span<uint> Row(int y) => Pixels.Slice(checked(y * Width), Width);

    public static (int Width, int Height) Identify(string path)
    {
        using var codec = OpenCodec(File.ReadAllBytes(path));
        return (codec.Info.Width, codec.Info.Height);
    }

    public static RgbaImage Load(string path) => Decode(File.ReadAllBytes(path));

    public static RgbaImage Decode(byte[] encoded)
    {
        using var codec = OpenCodec(encoded);
        var image = new RgbaImage(codec.Info.Width, codec.Info.Height);
        var result = codec.GetPixels(image._bitmap.Info, image._bitmap.GetPixels());
        if (result == SKCodecResult.Success)
            return image;

        image.Dispose();
        throw new InvalidDataException($"the pixel data could not be decoded ({result})");
    }

    public byte[] EncodePng()
    {
        using var pixmap = _bitmap.PeekPixels();
        using var data = pixmap.Encode(SKEncodedImageFormat.Png, 100)
            ?? throw new InvalidOperationException("the PNG encoder failed");
        return data.ToArray();
    }

    public void Dispose() => _bitmap.Dispose();

    private Span<uint> Pixels => MemoryMarshal.Cast<byte, uint>(_bitmap.GetPixelSpan());

    private static uint Pack(SKColor c) =>
        MemoryMarshal.Read<uint>([c.Red, c.Green, c.Blue, c.Alpha]);

    private static SKCodec OpenCodec(byte[] encoded)
    {
        using var data = SKData.CreateCopy(encoded);
        return SKCodec.Create(data)
            ?? throw new InvalidDataException("the image header could not be read");
    }
}
