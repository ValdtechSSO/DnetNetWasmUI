using System.Text;
using static System.Buffers.Binary.BinaryPrimitives;

namespace Dnet.Image;

internal static class RasterCodec
{
    private static InvalidDataException Invalid() => new("Invalid raster image.");

    internal static RgbaImage DecodeBmp(ReadOnlySpan<byte> bytes, ImageDecodeLimits limits)
    {
        if (bytes.Length < 54) throw Invalid();
        int start = ReadInt32LittleEndian(bytes[10..]), dib = ReadInt32LittleEndian(bytes[14..]);
        if (dib < 40 || dib > bytes.Length - 14 || start < dib + 14 || start > bytes.Length || ReadUInt16LittleEndian(bytes[26..]) != 1)
            throw Invalid();
        int w = ReadInt32LittleEndian(bytes[18..]), signed = ReadInt32LittleEndian(bytes[22..]);
        if (signed == int.MinValue) throw Invalid();
        int h = Math.Abs(signed);
        limits.Check(w, h);
        int depth = ReadUInt16LittleEndian(bytes[28..]), compression = ReadInt32LittleEndian(bytes[30..]);
        bool alpha = compression == 3 && depth == 32 && dib >= 56 &&
            bytes.Slice(54, 16).SequenceEqual((ReadOnlySpan<byte>)[0,0,255,0, 0,255,0,0, 255,0,0,0, 0,0,0,255]);
        if (!alpha && (compression != 0 || depth is not (24 or 32))) throw new NotSupportedException("Unsupported BMP pixel layout.");
        int stride = (w * (depth / 8) + 3) & ~3;
        if ((long)h * stride > bytes.Length - start) throw Invalid();
        var image = new RgbaImage(w, h);
        for (int y = 0; y < h; y++)
        {
            int p = start + (signed > 0 ? h - 1 - y : y) * stride;
            for (int x = 0; x < w; x++, p += depth / 8)
                Bgr(bytes[p..], image.Buffer.AsSpan(4 * (y * w + x)), alpha);
        }
        return image;
    }

    internal static byte[] EncodeBmp(RgbaImage image)
    {
        bool alpha = false;
        for (int i = 3; i < image.Pixels.Length; i += 4)
            if (image.Pixels[i] != 255) { alpha = true; break; }
        // Classic, bottom-up 24-bit rows are widely interoperable. Use V4
        // bitfields for transparency because BI_RGB ignores its fourth byte.
        int offset = alpha ? 122 : 54, step = alpha ? 4 : 3;
        int stride = (image.Width * step + 3) & ~3;
        var file = new byte[checked(offset + stride * image.Height)];
        "BM"u8.CopyTo(file);
        WriteInt32LittleEndian(file.AsSpan(2), file.Length);
        WriteInt32LittleEndian(file.AsSpan(10), offset);
        WriteInt32LittleEndian(file.AsSpan(14), offset - 14);
        WriteInt32LittleEndian(file.AsSpan(18), image.Width);
        WriteInt32LittleEndian(file.AsSpan(22), image.Height);
        file[26] = 1;
        file[28] = (byte)(step * 8);
        WriteInt32LittleEndian(file.AsSpan(34), file.Length - offset);
        if (alpha)
        {
            file[30] = 3;
            file[56] = file[59] = file[62] = file[69] = 255;
            WriteInt32LittleEndian(file.AsSpan(70), 0x73524742);
        }
        for (int y = 0; y < image.Height; y++)
        {
            int p = offset + (image.Height - 1 - y) * stride;
            for (int x = 0; x < image.Width; x++, p += step)
            {
                var pixel = image.Pixels[((y * image.Width + x) * 4)..];
                file[p] = pixel[2];
                file[p + 1] = pixel[1];
                file[p + 2] = pixel[0];
                if (alpha) file[p + 3] = pixel[3];
            }
        }
        return file;
    }

    private static void Bgr(ReadOnlySpan<byte> input, Span<byte> output, bool alpha)
    {
        output[0] = input[2];
        output[1] = input[1];
        output[2] = input[0];
        output[3] = alpha ? input[3] : (byte)255;
    }

    internal static RgbaImage DecodeTga(ReadOnlySpan<byte> bytes, ImageDecodeLimits limits)
    {
        if (bytes.Length < 18) throw Invalid();
        if (bytes[1] != 0 || bytes[2] is not (2 or 10) || bytes[16] is not (24 or 32) || (bytes[17] & 192) != 0)
            throw new NotSupportedException("Expected 24-bit or 32-bit true-colour TGA.");
        int w = ReadUInt16LittleEndian(bytes[12..]), h = ReadUInt16LittleEndian(bytes[14..]);
        limits.Check(w, h);
        int p = 18 + bytes[0], step = bytes[16] / 8;
        int end = bytes.EndsWith("TRUEVISION-XFILE.\0"u8) ? bytes.Length - 26 : bytes.Length;
        var image = new RgbaImage(w, h);
        for (int i = 0; i < w * h;)
        {
            if (p >= end) throw Invalid();
            int packet = bytes[2] == 10 ? bytes[p++] : 0;
            int count = 1 + (packet & 127);
            if (count > w * h - i) throw Invalid();
            for (int j = 0; j < count; j++, i++)
            {
                if (p > end - step) throw Invalid();
                int x = i % w, y = i / w;
                if ((bytes[17] & 16) != 0) x = w - 1 - x;
                if ((bytes[17] & 32) == 0) y = h - 1 - y;
                Bgr(bytes[p..], image.Buffer.AsSpan(4 * (y * w + x)), step == 4 && (bytes[17] & 15) != 0);
                if (packet < 128 || j + 1 == count) p += step;
            }
        }
        return image;
    }

    internal static byte[] EncodeTga(RgbaImage image)
    {
        image.ValidateDimensions(65535);
        var file = new byte[18 + image.Pixels.Length + 26];
        file[2] = 2;
        WriteUInt16LittleEndian(file.AsSpan(12), (ushort)image.Width);
        WriteUInt16LittleEndian(file.AsSpan(14), (ushort)image.Height);
        file[16] = 32;
        file[17] = 40;
        for (int i = 0; i < image.Pixels.Length; i += 4) Bgr(image.Pixels[i..], file.AsSpan(18 + i), true);
        "TRUEVISION-XFILE.\0"u8.CopyTo(file.AsSpan(file.Length - 18));
        return file;
    }

    private static bool Space(byte n) => n is 9 or 10 or 11 or 12 or 13 or 32;

    private static int Number(ReadOnlySpan<byte> bytes, ref int p)
    {
        if (p >= bytes.Length || !Space(bytes[p])) throw Invalid();
        while (p < bytes.Length)
        {
            if (Space(bytes[p])) { p++; continue; }
            if (bytes[p] != '#') break;
            while (p < bytes.Length && bytes[p] != '\n' && bytes[p] != '\r') p++;
        }
        int value = 0;
        while (p < bytes.Length && bytes[p] is >= 48 and <= 57)
        {
            if (value > 100_000_000) throw Invalid();
            value = value * 10 + bytes[p++] - 48;
        }
        if (value == 0) throw Invalid();
        return value;
    }

    internal static RgbaImage DecodePpm(ReadOnlySpan<byte> bytes, ImageDecodeLimits limits)
    {
        int p = 2;
        int w = Number(bytes, ref p), h = Number(bytes, ref p), max = Number(bytes, ref p);
        limits.Check(w, h);
        if (max > 65535 || p >= bytes.Length || !Space(bytes[p++])) throw Invalid();
        int size = w * h * (max > 255 ? 6 : 3);
        if (bytes.Length - p == size + 1 && bytes[p - 1] == 13 && bytes[p] == 10) p++;
        if (bytes.Length - p != size) throw Invalid();
        var image = new RgbaImage(w, h);
        for (int i = 0; i < image.Buffer.Length; i += 4)
        {
            for (int j = 0; j < 3; j++)
            {
                int sample = max > 255 ? ReadUInt16BigEndian(bytes[p..]) : bytes[p];
                if (sample > max) throw Invalid();
                p += max > 255 ? 2 : 1;
                image.Buffer[i + j] = (byte)((sample * 255 + max / 2) / max);
            }
            image.Buffer[i + 3] = 255;
        }
        return image;
    }

    internal static byte[] EncodePpm(RgbaImage image)
    {
        using var output = new MemoryStream();
        output.Write(Encoding.UTF8.GetBytes("P6\n" + image.Width + " " + image.Height + "\n255\n"));
        for (int i = 0; i < image.Pixels.Length; i += 4)
        {
            if (image.Pixels[i + 3] != 255) throw new NotSupportedException("PPM requires opaque pixels.");
            output.Write(image.Pixels.Slice(i, 3));
        }
        return output.ToArray();
    }
}
