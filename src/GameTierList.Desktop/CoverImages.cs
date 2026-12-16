using System.Buffers.Binary;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GameTierList.Core;

namespace GameTierList.Desktop;

// Decode selected files and requested portraits on a worker. Preflight dimensions
// before WIC allocates a frame. Store a center crop without EXIF, paths or URLs.
internal static class CoverImages
{
    internal static Cover Decode(byte[] bytes) => Decode(bytes, online: false);
    internal static Cover DecodeOnline(byte[] bytes) => Decode(bytes, online: true);

    internal static Cover DecodeSteam(byte[] bytes) => Decode(bytes, online: true, allowHalf: true);

    private static Cover Decode(byte[] bytes, bool online, bool allowHalf = false)
    {
        if (bytes.Length is < 24 or > 8 * 1024 * 1024) throw new InvalidDataException();
        ReadOnlySpan<byte> signature = [137, 80, 78, 71, 13, 10, 26, 10];
        bool png = bytes.AsSpan(0, 8).SequenceEqual(signature);
        var (width, height) = png ? CheckPng(bytes) : CheckJpeg(bytes);
        if (width is < 1 or > 8192 || height is < 1 or > 8192 || (long)width * height > 16_000_000)
            throw new InvalidDataException();
        // Inspect the payload independently of the catalog metadata.
        if (online && (width, height) != (600, 900) && !(allowHalf && (width, height) == (300, 450)))
            throw new InvalidDataException();
        try
        {
            using var stream = new MemoryStream(bytes, writable: false);
            const BitmapCreateOptions options = BitmapCreateOptions.IgnoreColorProfile;
            BitmapDecoder decoder = png ? new PngBitmapDecoder(stream, options, BitmapCacheOption.OnLoad) :
                new JpegBitmapDecoder(stream, options, BitmapCacheOption.OnLoad);
            var frame = decoder.Frames[0];
            if (decoder.Frames.Count != 1 || frame.PixelWidth != width || frame.PixelHeight != height)
                throw new InvalidDataException();

            int w = Math.Min(width, Math.Max(1, height * 2 / 3));
            int h = Math.Min(height, Math.Max(1, width * 3 / 2));
            var cropped = new CroppedBitmap(frame, new((width - w) / 2, (height - h) / 2, w, h));
            var scaled = new TransformedBitmap(cropped, new ScaleTransform((double)Cover.Width / w, (double)Cover.Height / h));
            if (scaled.PixelWidth != Cover.Width || scaled.PixelHeight != Cover.Height) throw new InvalidDataException();
            var normalized = new FormatConvertedBitmap(scaled, PixelFormats.Rgb24, null, 0);
            byte[] pixels = new byte[Cover.ByteCount];
            normalized.CopyPixels(pixels, Cover.Width * 3, 0);
            return new Cover(pixels);
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or COMException or InvalidOperationException
            or ArgumentException or FormatException or OverflowException)
        {
            throw new InvalidDataException();
        }
    }

    private static (int, int) CheckPng(ReadOnlySpan<byte> bytes)
    {
        if (BinaryPrimitives.ReadInt32BigEndian(bytes[8..]) != 13 || !bytes.Slice(12, 4).SequenceEqual("IHDR"u8))
            throw new InvalidDataException();
        bool hasData = false;
        int offset = 8;
        while (offset <= bytes.Length - 12)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(bytes[offset..]);
            if (length < 0 || length > bytes.Length - offset - 12) throw new InvalidDataException();
            var type = bytes.Slice(offset + 4, 4);
            if ((offset != 8 && type.SequenceEqual("IHDR"u8)) || type.SequenceEqual("acTL"u8))
                throw new InvalidDataException();
            offset += 12 + length;
            if (type.SequenceEqual("IDAT"u8)) hasData = true;
            if (type.SequenceEqual("IEND"u8) && offset == bytes.Length && length == 0 && hasData)
                return (BinaryPrimitives.ReadInt32BigEndian(bytes[16..]), BinaryPrimitives.ReadInt32BigEndian(bytes[20..]));
        }
        throw new InvalidDataException();
    }

    private static (int, int) CheckJpeg(ReadOnlySpan<byte> bytes)
    {
        if (bytes[0] != 0xff || bytes[1] != 0xd8 || bytes[^2] != 0xff || bytes[^1] != 0xd9)
            throw new InvalidDataException();
        int offset = 2;
        while (offset <= bytes.Length - 4)
        {
            if (bytes[offset++] != 0xff) break;
            while (offset < bytes.Length && bytes[offset] == 0xff) offset++;
            if (offset > bytes.Length - 3) break;
            byte marker = bytes[offset++];
            int length = BinaryPrimitives.ReadUInt16BigEndian(bytes[offset..]);
            if (length < 2 || length > bytes.Length - offset) break;
            if (marker is 0xc0 or 0xc1 or 0xc2 && length >= 8)
                return (BinaryPrimitives.ReadUInt16BigEndian(bytes[(offset + 5)..]),
                    BinaryPrimitives.ReadUInt16BigEndian(bytes[(offset + 3)..]));
            if (marker is 0xda or 0xd9) break;
            offset += length;
        }
        throw new InvalidDataException();
    }
}

// Grid virtualization requests pixels only for realized rows. The frozen
// bitmap follows its immutable cover, never the recycled visual or AppID.
public sealed class CoverConverter : IValueConverter
{
    private readonly ConditionalWeakTable<Cover, BitmapSource> cache = new();

    public object? Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is Cover cover ? cache.GetValue(cover, static item =>
        {
            var bitmap = BitmapSource.Create(Cover.Width, Cover.Height, 96, 96, PixelFormats.Rgb24,
                null, item.Pixels.ToArray(), Cover.Width * 3);
            bitmap.Freeze();
            return bitmap;
        }) : null;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
