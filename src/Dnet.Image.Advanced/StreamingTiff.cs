using System.Runtime.InteropServices;
using static System.Buffers.Binary.BinaryPrimitives;

namespace Dnet.Image.Advanced;

public static partial class ImageStreaming
{
    /// <summary>Transcode one uncompressed, strip-based RGB or straight RGBA TIFF from seekable input to RGBA8 TIFF.</summary>
    public static void TransformTiff8(Stream input, Stream output, ImageBlock8? transform = null,
        int blockRows = 8, ImageDecodeLimits? limits = null) =>
        Tiff(input, output, 8, blockRows, transform, null, limits ?? new ImageDecodeLimits());

    /// <summary>Transcode one uncompressed, strip-based RGB or straight RGBA TIFF from seekable input to RGBA16 TIFF.</summary>
    public static void TransformTiff16(Stream input, Stream output, ImageBlock16? transform = null,
        int blockRows = 8, ImageDecodeLimits? limits = null) =>
        Tiff(input, output, 16, blockRows, null, transform, limits ?? new ImageDecodeLimits());

    private static NotSupportedException TiffProfile() => new("Expected one upright, chunky, uncompressed RGB or straight RGBA TIFF page.");

    private static void Tiff(Stream input, Stream output, byte depth, int blockRows, ImageBlock8? edit8,
        ImageBlock16? edit16, ImageDecodeLimits limits)
    {
        CheckStreams(input, output);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(blockRows);
        if (!input.CanSeek) throw new ArgumentException("TIFF requires seekable input.", nameof(input));
        long origin = input.Position, length = input.Length - origin;
        if (length < 8 || length > limits.MaxInputBytes) throw TiffDirectory.Invalid();
        var dir = new TiffDirectory(ReadDirectory(input, origin, length));
        int width = dir.Value(256), height = dir.Value(257), channels = dir.Value(277);
        limits.Check(width, height);
        if (width > 32768 || height > 32768 || dir.Next != 0 || channels is not (3 or 4) ||
            dir.Value(259, 1) != 1 || dir.Value(262) != 2 || dir.Value(284, 1) != 1 ||
            dir.Value(317, 1) != 1 || dir.Value(266, 1) != 1 || dir.Value(274, 1) != 1 ||
            dir.Value(338, 0) != (channels == 4 ? 2 : 0)) throw TiffProfile();
        var depths = dir.Field(258);
        var formats = dir.Field(339);
        if (depths.Count != channels && depths.Count != 1 || formats.Count > channels) throw TiffProfile();
        for (int i = 0; i < depths.Count; i++) if (depths.Index(i) != depth) throw TiffProfile();
        for (int i = 0; i < formats.Count; i++) if (formats.Index(i) != 1) throw TiffProfile();
        var offsets = dir.Field(273);
        var sizes = dir.Field(279);
        var rows = dir.Field(278);
        if (rows.Count > 1) throw TiffDirectory.Invalid();
        int strip = rows.Count == 0 ? height : (int)Math.Min((uint)height, rows.Number(0));
        if (strip == 0 || offsets.Count != (height - 1) / strip + 1 || offsets.Count != sizes.Count)
            throw TiffDirectory.Invalid();

        int bytes = depth / 8, stride = width * bytes * 4, total = stride * height;
        blockRows = Math.Min(Math.Min(strip, blockRows), 16777216 / stride);
        var buffer = new byte[blockRows * stride];
        byte[] header = [73,73,42,0,0,0,0,0];
        WriteInt32LittleEndian(header.AsSpan(4), 8 + total);
        output.Write(header, 0, 8);
        for (int s = 0; s < offsets.Count; s++)
        {
            int offset = offsets.Index(s), first = s * strip, end = Math.Min(first + strip, height);
            int size = (end - first) * width * channels * bytes;
            if (offset < 8 || sizes.Index(s) != size || offset > length - size) throw TiffDirectory.Invalid();
            input.Position = origin + offset;
            for (; first < end; first += blockRows)
            {
                int count = Math.Min(blockRows, end - first);
                Fill(input, buffer, 0, count * width * channels * bytes);
                var pixels = buffer.AsSpan(0, count * stride);
                if (channels == 3)
                {
                    for (int i = count * width - 1; i >= 0; i--)
                    {
                        pixels.Slice(i * 3 * bytes, 3 * bytes).CopyTo(pixels[(i * 4 * bytes)..]);
                        pixels.Slice((i * 4 + 3) * bytes, bytes).Fill(255);
                    }
                }
                if (depth == 8) edit8?.Invoke(pixels, width, first, count);
                else
                {
                    var samples = MemoryMarshal.Cast<byte, ushort>(pixels);
                    if (dir.Little != BitConverter.IsLittleEndian) ReverseEndianness(samples, samples);
                    edit16?.Invoke(samples, width, first, count);
                    if (!BitConverter.IsLittleEndian) ReverseEndianness(samples, samples);
                }
                output.Write(buffer, 0, pixels.Length);
            }
        }
        var entries = new TiffEntries(true);
        TiffDocument.AddRaster(entries, true, width, height, depth, 8, total);
        using var footer = new MemoryStream();
        entries.Write(footer, 8 + total);
        output.Write(footer.GetBuffer(), 0, (int)footer.Length);
    }

    // Rebase just the fields needed for raster access into a small private directory.
    // Unknown metadata payloads and intervening image data are never copied.
    private static byte[] ReadDirectory(Stream input, long origin, long length)
    {
        byte[] header = new byte[10];
        Fill(input, header, 0, 8);
        bool little = header.AsSpan().StartsWith("II*\0"u8);
        if (!little && !header.AsSpan().StartsWith("MM\0*"u8)) throw TiffDirectory.Invalid();
        int Offset(ReadOnlySpan<byte> b) => little ? ReadInt32LittleEndian(b) : ReadInt32BigEndian(b);
        int Short(ReadOnlySpan<byte> b) => little ? ReadUInt16LittleEndian(b) : ReadUInt16BigEndian(b);
        void Set(Span<byte> b, int n)
        {
            if (little) WriteInt32LittleEndian(b, n);
            else WriteInt32BigEndian(b, n);
        }
        int directory = Offset(header.AsSpan(4));
        if (directory < 8 || directory > length - 6) throw TiffDirectory.Invalid();
        input.Position = origin + directory;
        Fill(input, header, 8, 2);
        int count = Short(header.AsSpan(8));
        if (count > 4096) throw TiffDirectory.Invalid();
        int cursor = 14 + count * 12;
        var data = new byte[cursor];
        header.CopyTo(data, 0);
        Set(data.AsSpan(4), 8);
        Fill(input, data, 10, cursor - 10);
        var seen = new HashSet<int>();
        for (int i = 10; i < 10 + count * 12; i += 12)
        {
            int tag = Short(data.AsSpan(i));
            if (!seen.Add(tag)) throw TiffDirectory.Invalid();
            if (tag is 324 or 325) throw TiffProfile();
            if (tag is not (258 or 273 or 279 or 339)) continue;
            int type = Short(data.AsSpan(i + 2)), n = Offset(data.AsSpan(i + 4));
            if (n < 1 || n > (tag is 273 or 279 ? 32768 : 4) || type is not (3 or 4)) throw TiffDirectory.Invalid();
            int size = n * (type == 3 ? 2 : 4);
            if (size <= 4) continue;
            int at = Offset(data.AsSpan(i + 8));
            if (at < 8 || at > length - size) throw TiffDirectory.Invalid();
            Array.Resize(ref data, cursor + size);
            Set(data.AsSpan(i + 8), cursor);
            input.Position = origin + at;
            Fill(input, data, cursor, size);
            cursor += size;
        }
        return data;
    }
}
