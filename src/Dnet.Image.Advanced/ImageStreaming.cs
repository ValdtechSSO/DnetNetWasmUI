using System.Runtime.InteropServices;
using static System.Buffers.Binary.BinaryPrimitives;

namespace Dnet.Image.Advanced;

/// <summary>Transform consecutive straight RGBA8 rows in place. The first row is zero-based in the input image.</summary>
public delegate void ImageBlock8(Span<byte> rgba, int width, int firstRow, int rowCount);

/// <summary>Transform consecutive straight RGBA16 rows in place. The first row is zero-based in the input image.</summary>
public delegate void ImageBlock16(Span<ushort> rgba, int width, int firstRow, int rowCount);

/// <summary>Forward-only image processing with reusable blocks. Caller-owned streams stay open, including on failure.</summary>
public static partial class ImageStreaming
{
    /// <summary>Process a tightly packed RGBA8 raster. The stream cursor stops immediately after the final row.</summary>
    public static void TransformRaw8(Stream input, Stream output, int width, int height,
        ImageBlock8? transform = null, int blockRows = 8) =>
        Transform(input, output, width, height, blockRows, 4, transform, null, null);

    /// <summary>Process a tightly packed little-endian RGBA16 raster. The callback sees native ushort samples.</summary>
    public static void TransformRaw16(Stream input, Stream output, int width, int height,
        ImageBlock16? transform = null, int blockRows = 8) =>
        Transform(input, output, width, height, blockRows, 8, null, transform, null);

    /// <summary>Process a non-interlaced RGBA8 PNG and write a new losslessly compressed PNG. A late error can leave incomplete output.</summary>
    public static void TransformPng8(Stream input, Stream output, ImageBlock8? transform = null,
        int blockRows = 8, ImageDecodeLimits? limits = null) =>
        Transform(input, output, 0, 0, blockRows, 4, transform, null, limits ?? new ImageDecodeLimits());

    /// <summary>Process a non-interlaced RGBA16 PNG without rounding or changing byte order in the file. A late error can leave incomplete output.</summary>
    public static void TransformPng16(Stream input, Stream output, ImageBlock16? transform = null,
        int blockRows = 8, ImageDecodeLimits? limits = null) =>
        Transform(input, output, 0, 0, blockRows, 8, null, transform, limits ?? new ImageDecodeLimits());

    private static void Transform(Stream input, Stream output, int width, int height, int blockRows, int stride,
        ImageBlock8? transform8, ImageBlock16? transform16, ImageDecodeLimits? png)
    {
        CheckStreams(input, output);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(blockRows);

        PngSource? source = null;
        if (png != null)
        {
            source = new PngSource(input, output, png, stride, out width, out height);
        }
        else
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        }
        if (width > 32768 || height > 32768) throw new InvalidDataException("Dimensions exceed 32,768 pixels per side.");

        int rowBytes = width * stride;
        // Never allow an imported height or a large requested batch to turn
        // into an unbounded allocation. Partial final blocks have no padding.
        int rows = Math.Min(Math.Min(blockRows, height), 16 * 1024 * 1024 / rowBytes);
        byte[] block = new byte[rowBytes * rows];
        var decoder = source == null ? null : new PngInflater(source, rowBytes);
        var encoder = source == null ? null : new PngWriter(output, rowBytes);
        bool swap = stride == 8 && BitConverter.IsLittleEndian == (source != null);
        for (int first = 0; first < height; first += rows)
        {
            int count = Math.Min(rows, height - first);
            Span<byte> data = block.AsSpan(0, count * rowBytes);
            if (decoder == null) Fill(input, block, 0, data.Length);
            else decoder.ReadBlock(data, stride);
            if (transform16 != null)
            {
                var samples = MemoryMarshal.Cast<byte, ushort>(data);
                if (swap) ReverseEndianness(samples, samples);
                transform16(samples, width, first, count);
                if (swap) ReverseEndianness(samples, samples);
            }
            else transform8?.Invoke(data, width, first, count);

            if (encoder == null) output.Write(block, 0, data.Length);
            else encoder.WriteBlock(data, stride);
        }
        if (decoder != null)
        {
            decoder.Finish();
            encoder!.Finish();
            source!.Finish();
        }
    }

    private static void Fill(Stream input, byte[] buffer, int start, int count)
    {
        while (count != 0)
        {
            int n = input.Read(buffer, start, count);
            if (n <= 0 || n > count) throw new InvalidDataException("Unexpected end of image stream.");
            start += n;
            count -= n;
        }
    }

    private static InvalidDataException BadPng() => new("Invalid PNG chunk, checksum or compressed data.");

    private static void CheckStreams(Stream input, Stream output)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        if (!input.CanRead) throw new ArgumentException("Expected readable input.", nameof(input));
        if (!output.CanWrite || ReferenceEquals(input, output))
            throw new ArgumentException("Use a separate writable output stream.", nameof(output));
    }
}
