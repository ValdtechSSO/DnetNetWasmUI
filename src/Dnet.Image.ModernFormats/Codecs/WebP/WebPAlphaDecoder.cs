// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace Dnet.Image.ModernFormats.Codecs;

internal static class WebPAlphaDecoder
{
    public static PooledBuffer Decode(AllocationScope scope, byte[] data, int offset, int length, int width, int height, CancellationToken cancellationToken)
    {
        if (length < 1)
            throw Invalid("The WebP alpha (ALPH) chunk is empty.");

        var header = data[offset];
        var compression = header & 0x03;
        var filter = (header >> 2) & 0x03;
        if (compression > 1)
            throw Invalid(string.Create(CultureInfo.InvariantCulture, $"The WebP alpha compression method {compression} is not defined (0 = none, 1 = lossless)."));

        var count = (long)width * height;
        if (count > CheckedSizes.MaxBufferLength)
            throw CheckedSizes.CreateOverflowException(scope.Limits);

        var plane = scope.Rent((int)count, AllocationKind.DecoderState, clear: false);
        try
        {
            var alpha = plane.RawBuffer.AsSpan(0, (int)count);
            if (compression == 0)
            {
                if (length - 1 < count)
                    throw Invalid(string.Create(CultureInfo.InvariantCulture, $"The uncompressed WebP alpha data has {length - 1} bytes; {count} are needed."));

                data.AsSpan(offset + 1, (int)count).CopyTo(alpha);
            }
            else
            {
                using var argb = Vp8LDecoder.DecodeImageStream(scope, data, offset + 1, length - 1, width, height, cancellationToken);
                var pixels = MemoryMarshal.Cast<byte, uint>(argb.RawBuffer.AsSpan())[..(int)count];
                ExtractGreen(pixels, alpha);
            }

            Unfilter(alpha, width, height, filter);
            return plane;
        }
        catch
        {
            plane.Dispose();
            throw;
        }
    }

    internal static void ExtractGreen(ReadOnlySpan<uint> pixels, Span<byte> alpha)
    {
        var i = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            for (; i <= alpha.Length - Vector128<byte>.Count; i += Vector128<byte>.Count)
            {
                var low = Vector128.Narrow(Green(pixels, i), Green(pixels, i + 4));
                var high = Vector128.Narrow(Green(pixels, i + 8), Green(pixels, i + 12));
                Vector128.Narrow(low, high).CopyTo(alpha.Slice(i, Vector128<byte>.Count));
            }
        }

        for (; i < alpha.Length; i++)
        {
            alpha[i] = (byte)(pixels[i] >> 8);
        }

        // The narrowing keeps the low half of each lane: the green byte once it is shifted down, the high bytes masked away
        static Vector128<uint> Green(ReadOnlySpan<uint> pixels, int start) => Vector128.ShiftRightLogical(Vector128.Create(pixels.Slice(start, Vector128<uint>.Count)), 8) & Vector128.Create(0xFFu);
    }

    public static void Unfilter(Span<byte> alpha, int width, int height, int filter)
    {
        if (filter == 0 || alpha.IsEmpty)
            return;

        // First row: the left neighbor (0 for the first value), whatever the filter
        var first = alpha[..width];
        for (var x = 1; x < width; x++)
        {
            first[x] += first[x - 1];
        }

        for (var y = 1; y < height; y++)
        {
            var row = alpha.Slice(y * width, width);
            var above = alpha.Slice((y - 1) * width, width);

            // First column: the top neighbor, whatever the filter
            row[0] += above[0];
            switch (filter)
            {
                case 1:
                {
                    var left = row[0];
                    for (var x = 1; x < width; x++)
                    {
                        left += row[x];
                        row[x] = left;
                    }

                    break;
                }

                case 2:
                {
                    var x = 1;
                    if (Vector128.IsHardwareAccelerated)
                    {
                        for (; x <= width - Vector128<byte>.Count; x += Vector128<byte>.Count)
                        {
                            var target = row.Slice(x, Vector128<byte>.Count);
                            (Vector128.Create<byte>(target) + Vector128.Create<byte>(above.Slice(x, Vector128<byte>.Count))).CopyTo(target);
                        }
                    }

                    for (; x < width; x++)
                    {
                        row[x] += above[x];
                    }

                    break;
                }

                default:
                {
                    int left = row[0];
                    for (var x = 1; x < width; x++)
                    {
                        left = (byte)(row[x] + Math.Clamp(left + above[x] - above[x - 1], 0, 255));
                        row[x] = (byte)left;
                    }

                    break;
                }
            }
        }
    }

    internal static void UnfilterScalar(Span<byte> alpha, int width, int height, int filter)
    {
        if (filter == 0)
            return;

        for (var y = 0; y < height; y++)
        {
            var row = alpha.Slice(y * width, width);
            var above = y == 0 ? default : alpha.Slice((y - 1) * width, width);
            for (var x = 0; x < width; x++)
            {
                row[x] = (byte)(row[x] + Predict(row, above, x, y, filter));
            }
        }
    }

    public static int Predict(ReadOnlySpan<byte> row, ReadOnlySpan<byte> above, int x, int y, int filter)
    {
        if (y == 0)
            return x == 0 ? 0 : row[x - 1];

        if (x == 0)
            return above[0];

        return filter switch
        {
            1 => row[x - 1],
            2 => above[x],
            _ => Math.Clamp(row[x - 1] + above[x] - above[x - 1], 0, 255),
        };
    }

    private static InvalidImageContentException Invalid(string message) => new(message, ImageFormat.WebP);
}
