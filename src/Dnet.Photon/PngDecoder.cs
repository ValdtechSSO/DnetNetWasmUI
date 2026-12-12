// Adapted from photon-rs 0.3.3. Copyright 2023 Silvia O'Dwyer. Apache-2.0.
namespace Dnet.Photon;

using System.Buffers.Binary;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Wasm;

internal static class PngDecoder
{
    private static int Int(ReadOnlySpan<byte> data) => BinaryPrimitives.ReadInt32BigEndian(data);
    private static int Short(ReadOnlySpan<byte> data) => BinaryPrimitives.ReadUInt16BigEndian(data);
    private static byte Channel(byte[] row, int i, int step) =>
        step == 1 ? row[i] : (byte)((Short(row.AsSpan(i)) + 128) / 257);
    private static InvalidDataException Invalid() => new("Invalid PNG image.");

    internal static PhotonImage Decode(byte[] png)
    {
        if (png.Length < 45 || Int(png.AsSpan(8)) != 13 || !png.AsSpan(12, 4).SequenceEqual("IHDR"u8)) throw Invalid();
        var width = Int(png.AsSpan(16));
        var height = Int(png.AsSpan(20));
        var depth = png[24];
        var type = png[25];
        var channels = type switch { 0 or 3 => 1, 2 => 3, 4 => 2, 6 => 4, _ => throw Invalid() };
        if (width <= 0 || height <= 0 || depth is not (1 or 2 or 4 or 8 or 16) ||
            (depth < 8 && channels > 1) || (type == 3 && depth == 16) ||
            png[26] != 0 || png[27] != 0 || png[28] > 1) throw Invalid();
        if ((long)width * height > 64 * 1024 * 1024) throw new InvalidDataException("Image exceeds 64 megapixels.");
        ReadOnlySpan<byte> palette = default, transparency = default;
        int start = -1, total = 0;
        for (var i = 8; ; )
        {
            if (i > png.Length - 12) throw Invalid();
            var length = Int(png.AsSpan(i));
            if (length < 0 || length > png.Length - i - 12) throw Invalid();
            var name = png.AsSpan(i + 4, 4);
            var data = png.AsSpan(i + 8, length);
            if (PngEncoder.Crc(png.AsSpan(i + 4, length + 4)) != (uint)Int(png.AsSpan(i + 8 + length))) throw Invalid();
            if (name.SequenceEqual("IDAT"u8))
            {
                // The input is private to Base64ToImage. In multi-chunk PNGs close gaps in place,
                // after checking the chunk CRC. The common single-chunk case needs no copy.
                if (start < 0) start = i + 8;
                if (start + total != i + 8) data.CopyTo(png.AsSpan(start + total));
                total += length;
            }
            else if (name.SequenceEqual("PLTE"u8))
            {
                if (start >= 0) throw Invalid();
                palette = data;
            }
            else if (name.SequenceEqual("tRNS"u8))
            {
                if (start >= 0) throw Invalid();
                transparency = data;
            }
            else if (name.SequenceEqual("IEND"u8)) break;
            else if (i != 8 && (name[0] & 32) == 0) throw Invalid();
            i += length + 12;
        }

        if (total == 0) throw Invalid();
        var image = new PhotonImage(width, height);
        var rgba = type == 6 && depth == 8 && png[28] == 0;
        if (rgba && PhotonInflater.Supports(png.AsSpan(start, total)))
        {
            var inflater = new PhotonInflater(png, start, total);
            ReadRgba(null, image, inflater);
            inflater.Finish();
            return image;
        }

        using var compressed = new MemoryStream(png, start, total, writable: false);
        using var stream = new ZLibStream(compressed, CompressionMode.Decompress);
        if (rgba)
        {
            ReadRgba(stream, image, null);
            if (stream.ReadByte() != -1) throw Invalid();
            return image;
        }
        // Adam7 passes followed by the single non-interlaced pass.
        ReadOnlySpan<byte> passes = [0,0,8,8, 4,0,8,8, 0,4,4,8, 2,0,4,4, 0,2,2,4, 1,0,2,2, 0,1,1,2, 0,0,1,1];
        var bits = channels * depth;
        var stride = (bits + 7) / 8;
        for (var pass = png[28] == 0 ? 28 : 0; pass < (png[28] == 0 ? 32 : 28); pass += 4)
        {
            int x0 = passes[pass], y0 = passes[pass + 1], dx = passes[pass + 2], dy = passes[pass + 3];
            if (x0 >= width || y0 >= height) continue;
            var count = (width - x0 + dx - 1) / dx;
            var row = new byte[(int)(((long)count * bits + 7) / 8)];
            var prior = new byte[row.Length];
            for (var y = y0; y < height; y += dy)
            {
                var filter = stream.ReadByte();
                stream.ReadExactly(row);
                Unfilter(filter, row, prior, stride);
                if (type == 6 && depth == 8 && dx == 1)
                {
                    row.CopyTo(image.Buffer, y * width * 4);
                    (prior, row) = (row, prior);
                    continue;
                }
                for (int x = x0, i = 0; x < width; x += dx, i += stride)
                {
                    var p = image.Buffer;
                    var j = (y * width + x) * 4;
                    var step = depth == 16 ? 2 : 1;
                    p[j + 3] = 255;
                    if (type is 2 or 6)
                    {
                        p[j] = Channel(row, i, step);
                        p[j + 1] = Channel(row, i + step, step);
                        p[j + 2] = Channel(row, i + step * 2, step);
                        if (type == 6) p[j + 3] = Channel(row, i + step * 3, step);
                        else if (transparency.Length == 6 && (depth == 16
                            ? row.AsSpan(i, 6).SequenceEqual(transparency)
                            : p[j] == Short(transparency) && p[j + 1] == Short(transparency[2..]) && p[j + 2] == Short(transparency[4..])))
                            p[j + 3] = 0;
                        continue;
                    }
                    var sample = depth switch
                    {
                        16 => Short(row.AsSpan(i)), 8 => row[i],
                        _ => (row[i * depth / 8] >> (8 - depth - i * depth % 8)) & ((1 << depth) - 1)
                    };
                    if (type == 3)
                    {
                        if (sample * 3 + 2 >= palette.Length) throw Invalid();
                        palette.Slice(sample * 3, 3).CopyTo(p.AsSpan(j));
                        if (sample < transparency.Length) p[j + 3] = transparency[sample];
                    }
                    else
                    {
                        p[j] = p[j + 1] = p[j + 2] = (byte)(depth == 16 ? (sample + 128) / 257 : sample * 255 / ((1 << depth) - 1));
                        if (type == 4) p[j + 3] = Channel(row, i + step, step);
                        else if (transparency.Length == 2 && sample == Short(transparency)) p[j + 3] = 0;
                    }
                }
                (prior, row) = (row, prior);
            }
        }
        if (stream.ReadByte() != -1) throw Invalid();
        return image;
    }

    // Inflate several scanlines at once. Keep the reconstructed row in the output
    // for the next predictor, including at the boundary between two batches.
    private static void ReadRgba(ZLibStream? stream, PhotonImage image, PhotonInflater? fast)
    {
        var rowBytes = image.Width * 4;
        var stride = rowBytes + 1;
        var batch = Math.Min(image.Height, Math.Max(1, 131072 / stride));
        var buffer = new byte[batch * stride + (fast == null ? 0 : PhotonInflater.Padding)];
        ReadOnlySpan<byte> prior = image.Buffer.AsSpan(0, rowBytes);
        for (var y = 0; y < image.Height; y += batch)
        {
            var count = Math.Min(batch, image.Height - y);
            if (fast == null) stream!.ReadExactly(buffer.AsSpan(0, count * stride));
            else fast.Read(buffer, count * stride);
            for (var i = 0; i < count; i++)
            {
                var current = buffer.AsSpan(i * stride + 1, rowBytes);
                var output = image.Buffer.AsSpan((y + i) * rowBytes, rowBytes);
                var filter = buffer[i * stride];
                if (PackedSimd.IsSupported && filter is 1 or 2)
                    ReconstructRgba(filter, current, prior, output);
                else
                {
                    Unfilter(filter, current, prior, 4);
                    current.CopyTo(output);
                }
                prior = output;
            }
        }
    }

    // PNG Sub and Up reconstruct by wrapping byte addition. Write directly
    // into the output so the next row can immediately use it as its predictor.
    private static void ReconstructRgba(int filter, ReadOnlySpan<byte> row, ReadOnlySpan<byte> prior, Span<byte> output)
    {
        var input = MemoryMarshal.Cast<byte, Vector128<byte>>(row);
        var target = MemoryMarshal.Cast<byte, Vector128<byte>>(output);
        var start = input.Length * 16;
        if (filter == 2)
        {
            var up = MemoryMarshal.Cast<byte, Vector128<byte>>(prior);
            for (var i = 0; i < input.Length; i++) target[i] = input[i] + up[i];
            for (var i = start; i < row.Length; i++) output[i] = (byte)(row[i] + prior[i]);
            return;
        }
        // Prefix sum over four RGBA pixels. Out-of-range swizzle indices give zero.
        var one = Vector128.Create((byte)255,255,255,255, 0,1,2,3, 4,5,6,7, 8,9,10,11);
        var two = Vector128.Create((byte)255,255,255,255, 255,255,255,255, 0,1,2,3, 4,5,6,7);
        var last = Vector128.Create(0x0f0e0d0cu).AsByte();
        var carry = Vector128<byte>.Zero;
        for (var i = 0; i < input.Length; i++)
        {
            var sum = input[i];
            sum += PackedSimd.Swizzle(sum, one);
            sum += PackedSimd.Swizzle(sum, two);
            sum += carry;
            target[i] = sum;
            carry = PackedSimd.Swizzle(sum, last);
        }
        for (var i = start; i < row.Length; i++)
            output[i] = i < 4 ? row[i] : (byte)(row[i] + output[i - 4]);
    }

    // Paeth depends on the preceding pixel but its four channels are independent.
    // Widen to signed lanes for the predictor and wrap the residual sum back to bytes.
    private static void PaethRgba(Span<uint> row, ReadOnlySpan<uint> prior)
    {
        var left = Vector128<short>.Zero;
        var diagonal = left;
        var mask = Vector128.Create((short)255);
        for (var i = 0; i < row.Length; i++)
        {
            var up = PackedSimd.ZeroExtendWideningLower(Vector128.Create(prior[i]).AsByte()).AsInt16();
            var delta = PackedSimd.ZeroExtendWideningLower(Vector128.Create(row[i]).AsByte()).AsInt16();
            var threshold = diagonal + diagonal + diagonal - left - up;
            var lo = PackedSimd.Min(left, up);
            var hi = PackedSimd.Max(left, up);
            var prediction = PackedSimd.BitwiseSelect(lo, diagonal, PackedSimd.CompareGreaterThanOrEqual(threshold, hi));
            prediction = PackedSimd.BitwiseSelect(hi, prediction, PackedSimd.CompareLessThanOrEqual(threshold, lo));
            left = (prediction + delta) & mask;
            row[i] = PackedSimd.ExtractScalar(PackedSimd.ConvertNarrowingSaturateUnsigned(left, left).AsUInt32(), 0);
            diagonal = up;
        }
    }

    private static void AverageRgba(Span<uint> row, ReadOnlySpan<uint> prior)
    {
        var left = Vector128<byte>.Zero;
        for (var i = 0; i < row.Length; i++)
        {
            var up = Vector128.Create(prior[i]).AsByte();
            // The PNG average rounds down. Complementing the rounded-up average
            // of the complements handles odd sums without overflowing a byte.
            var prediction = ~PackedSimd.AverageRounded(~left, ~up);
            left = prediction + Vector128.Create(row[i]).AsByte();
            row[i] = PackedSimd.ExtractScalar(left.AsUInt32(), 0);
        }
    }

    private static void Unfilter(int filter, Span<byte> row, ReadOnlySpan<byte> prior, int stride)
    {
        if (PackedSimd.IsSupported && stride == 4 && filter is 3 or 4)
        {
            var current = MemoryMarshal.Cast<byte, uint>(row);
            var previous = MemoryMarshal.Cast<byte, uint>(prior);
            if (filter == 3) AverageRgba(current, previous);
            else PaethRgba(current, previous);
            return;
        }
        switch (filter)
        {
            case 0: return;
            case 1:
                for (var i = stride; i < row.Length; i++) row[i] += row[i - stride];
                break;
            case 2:
                for (var i = 0; i < row.Length; i++) row[i] += prior[i];
                break;
            case 3:
                for (var i = 0; i < stride; i++) row[i] += (byte)(prior[i] >> 1);
                for (var i = stride; i < row.Length; i++) row[i] += (byte)((row[i - stride] + prior[i]) >> 1);
                break;
            case 4:
                for (var i = 0; i < stride; i++) row[i] += prior[i];
                for (var i = stride; i < row.Length; i++)
                {
                    // Paeth chooses the opposite endpoint outside the middle third of [lo, hi].
                    int left = row[i - stride], up = prior[i], diagonal = prior[i - stride];
                    var threshold = 3 * diagonal - left - up;
                    var lo = Math.Min(left, up);
                    var hi = Math.Max(left, up);
                    row[i] += (byte)(threshold <= lo ? hi : threshold >= hi ? lo : diagonal);
                }
                break;
            default: throw Invalid();
        }
    }
}
