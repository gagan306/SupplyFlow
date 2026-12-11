using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace SupplyFlow.Modules.Barcode.Generation;

// Minimal dependency-free PNG decoder (non-interlaced, color types 0/2/3/4/6,
// bit depths 1/2/4/8/16). It lets the API decode uploaded barcode images without
// pulling a licensed or vulnerable imaging library into the supply chain.
public static class PngReader
{
    public sealed record RgbaImage(int Width, int Height, byte[] Pixels);

    private static readonly byte[] Signature = [137, 80, 78, 71, 13, 10, 26, 10];

    public static RgbaImage Read(Stream stream)
    {
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        var data = buffer.ToArray();

        if (data.Length < Signature.Length || !data.AsSpan(0, Signature.Length).SequenceEqual(Signature))
        {
            throw new InvalidDataException("Not a PNG image.");
        }

        var offset = Signature.Length;
        var width = 0;
        var height = 0;
        var bitDepth = 8;
        var colorType = 6;
        byte[]? palette = null;
        byte[]? transparency = null;
        using var idat = new MemoryStream();

        while (offset + 12 <= data.Length)
        {
            var length = (int)BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(offset, 4));
            var type = Encoding.ASCII.GetString(data, offset + 4, 4);
            var chunk = data.AsSpan(offset + 8, length);

            switch (type)
            {
                case "IHDR":
                    width = (int)BinaryPrimitives.ReadUInt32BigEndian(chunk[..4]);
                    height = (int)BinaryPrimitives.ReadUInt32BigEndian(chunk.Slice(4, 4));
                    bitDepth = chunk[8];
                    colorType = chunk[9];
                    if (chunk[10] != 0) throw new InvalidDataException("Unsupported PNG compression method.");
                    if (chunk[11] != 0) throw new InvalidDataException("Unsupported PNG filter method.");
                    if (chunk[12] != 0) throw new InvalidDataException("Interlaced PNG images are not supported.");
                    break;
                case "PLTE":
                    palette = chunk.ToArray();
                    break;
                case "tRNS":
                    transparency = chunk.ToArray();
                    break;
                case "IDAT":
                    idat.Write(chunk);
                    break;
            }

            offset += 12 + length;
            if (type == "IEND")
            {
                break;
            }
        }

        if (width <= 0 || height <= 0)
        {
            throw new InvalidDataException("Invalid PNG header.");
        }

        idat.Position = 0;
        using var inflater = new ZLibStream(idat, CompressionMode.Decompress);
        using var rawBuffer = new MemoryStream();
        inflater.CopyTo(rawBuffer);
        var raw = rawBuffer.ToArray();

        var channels = colorType switch
        {
            0 => 1,
            2 => 3,
            3 => 1,
            4 => 2,
            6 => 4,
            _ => throw new InvalidDataException("Unsupported PNG color type.")
        };
        var bitsPerPixel = channels * bitDepth;
        var bytesPerRow = (width * bitsPerPixel + 7) / 8;
        var bytesPerPixel = Math.Max(1, bitsPerPixel / 8);

        var pixels = new byte[width * height * 4];
        var previous = new byte[bytesPerRow];
        var current = new byte[bytesPerRow];
        var position = 0;

        for (var y = 0; y < height; y++)
        {
            if (position >= raw.Length)
            {
                throw new InvalidDataException("Truncated PNG image data.");
            }

            var filter = raw[position++];
            raw.AsSpan(position, bytesPerRow).CopyTo(current);
            position += bytesPerRow;

            Unfilter(filter, current, previous, bytesPerPixel);
            ExpandRow(current, pixels, y, width, bitDepth, colorType, channels, palette, transparency);
            (previous, current) = (current, previous);
        }

        return new RgbaImage(width, height, pixels);
    }

    private static void Unfilter(byte filter, byte[] row, byte[] previous, int bytesPerPixel)
    {
        switch (filter)
        {
            case 0:
                break;
            case 1:
                for (var i = bytesPerPixel; i < row.Length; i++)
                {
                    row[i] = (byte)(row[i] + row[i - bytesPerPixel]);
                }
                break;
            case 2:
                for (var i = 0; i < row.Length; i++)
                {
                    row[i] = (byte)(row[i] + previous[i]);
                }
                break;
            case 3:
                for (var i = 0; i < row.Length; i++)
                {
                    var left = i >= bytesPerPixel ? row[i - bytesPerPixel] : 0;
                    row[i] = (byte)(row[i] + ((left + previous[i]) >> 1));
                }
                break;
            case 4:
                for (var i = 0; i < row.Length; i++)
                {
                    var a = i >= bytesPerPixel ? row[i - bytesPerPixel] : 0;
                    var b = previous[i];
                    var c = i >= bytesPerPixel ? previous[i - bytesPerPixel] : 0;
                    row[i] = (byte)(row[i] + Paeth(a, b, c));
                }
                break;
            default:
                throw new InvalidDataException($"Unsupported PNG filter {filter}.");
        }
    }

    private static int Paeth(int a, int b, int c)
    {
        var p = a + b - c;
        var pa = Math.Abs(p - a);
        var pb = Math.Abs(p - b);
        var pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }

    private static void ExpandRow(
        byte[] row,
        byte[] pixels,
        int y,
        int width,
        int bitDepth,
        int colorType,
        int channels,
        byte[]? palette,
        byte[]? transparency)
    {
        for (var x = 0; x < width; x++)
        {
            byte r, g, b, a = 255;

            switch (colorType)
            {
                case 0:
                    var gray = Sample(row, x, 0, channels, bitDepth);
                    r = g = b = bitDepth == 8 ? (byte)gray : (byte)(gray * 255 / ((1 << bitDepth) - 1));
                    break;
                case 2:
                    r = (byte)Sample(row, x, 0, channels, bitDepth);
                    g = (byte)Sample(row, x, 1, channels, bitDepth);
                    b = (byte)Sample(row, x, 2, channels, bitDepth);
                    break;
                case 3:
                    var index = Sample(row, x, 0, channels, bitDepth);
                    if (palette is null || index * 3 + 2 >= palette.Length)
                    {
                        throw new InvalidDataException("PNG palette is missing or too short.");
                    }
                    r = palette[index * 3];
                    g = palette[index * 3 + 1];
                    b = palette[index * 3 + 2];
                    if (transparency is not null && index < transparency.Length)
                    {
                        a = transparency[index];
                    }
                    break;
                case 4:
                    r = g = b = (byte)Sample(row, x, 0, channels, bitDepth);
                    a = (byte)Sample(row, x, 1, channels, bitDepth);
                    break;
                default:
                    r = (byte)Sample(row, x, 0, channels, bitDepth);
                    g = (byte)Sample(row, x, 1, channels, bitDepth);
                    b = (byte)Sample(row, x, 2, channels, bitDepth);
                    a = (byte)Sample(row, x, 3, channels, bitDepth);
                    break;
            }

            var target = (y * width + x) * 4;
            pixels[target] = r;
            pixels[target + 1] = g;
            pixels[target + 2] = b;
            pixels[target + 3] = a;
        }
    }

    private static int Sample(byte[] row, int x, int channel, int channels, int bitDepth)
    {
        if (bitDepth == 8)
        {
            return row[x * channels + channel];
        }

        if (bitDepth == 16)
        {
            return row[(x * channels + channel) * 2];
        }

        // Sub-byte depths only occur with a single channel (grayscale or palette).
        var bitIndex = x * bitDepth;
        var byteIndex = bitIndex / 8;
        var shift = 8 - bitDepth - (bitIndex % 8);
        return (row[byteIndex] >> shift) & ((1 << bitDepth) - 1);
    }
}
