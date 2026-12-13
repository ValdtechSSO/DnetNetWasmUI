// C# adaptation of photon-rs 0.3.3 transform.rs. Copyright 2023 Silvia O'Dwyer. Apache-2.0.
// Filtered sampling adapted from image 0.24.9, imageops/sample.rs (see LICENSE-image-MIT).
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Wasm;

namespace Dnet.Image;

/// <summary>Image transformations. Only the two flips modify the source.</summary>
public static partial class Transform
{
    /// <summary>Resize packed RGBA8 pixels with the selected sampling kernel and return an independent image.</summary>
    public static RgbaImage Resize(RgbaImage image, int width, int height, SamplingFilter filter)
    {
        if (filter == SamplingFilter.Nearest) return ResizeNearest(image, width, height);
        var radius = filter switch
        {
            SamplingFilter.Triangle => 1,
            SamplingFilter.CatmullRom => 2,
            SamplingFilter.Gaussian or SamplingFilter.Lanczos3 => 3,
            _ => throw new ArgumentOutOfRangeException(nameof(filter))
        };
        if (width == image.Width && height == image.Height) return new RgbaImage(image.Pixels, width, height);

        var output = new RgbaImage(width, height);
        if (output.Buffer.Length == 0) return output;
        if (image.Buffer.Length == 0) throw new ArgumentException("An empty source cannot supply pixels.", nameof(image));

        return Resample(image.Width, image.Height, output, radius, filter, image.Buffer, null);
    }

    // Only borrowed for the synchronous read. The editor fills the same storage
    // directly from Canvas for every strip instead of returning a byte[] per call.
    internal delegate void ReadRows(int first, int count, Span<byte> destination);

    internal static RgbaImage ReduceLanczos3(int sourceWidth, int sourceHeight, int width, int height, ReadRows read)
    {
        ArgumentNullException.ThrowIfNull(read);
        if (width <= 0 || width > sourceWidth) throw new ArgumentOutOfRangeException(nameof(width));
        if (height <= 0 || height > sourceHeight) throw new ArgumentOutOfRangeException(nameof(height));
        int stride = checked(sourceWidth * 4);
        int rows = Math.Min(sourceHeight, Math.Max(1, (2 * 1024 * 1024) / stride));
        return Resample(sourceWidth, sourceHeight, new RgbaImage(width, height), 3, SamplingFilter.Lanczos3,
            new byte[rows * stride], read);
    }

    // Workers share the same coordinates and weights as the sequential pass.
    // Neighbouring bands overlap in input space only. Never clip a filter at a seam.
    internal sealed class LanczosBands
    {
        private readonly int height, stride;
        private readonly SampleWindow[] columns, rows;
        private readonly float[] row;
        private readonly float[]? adjacent;

        internal LanczosBands(int sourceWidth, int sourceHeight, int width, int height)
        {
            if (width <= 0 || width > sourceWidth) throw new ArgumentOutOfRangeException(nameof(width));
            if (height <= 0 || height > sourceHeight) throw new ArgumentOutOfRangeException(nameof(height));
            // Both axes are independent of pixel values. Reuse the vertical
            // windows across bands, VP8L replay and repeated exports.
            rows = Columns(sourceHeight, height, 3, SamplingFilter.Lanczos3);
            this.height = height;
            stride = checked(sourceWidth * 4);
            row = new float[stride];
            if (PackedSimd.IsSupported && stride % 16 == 0 && sourceHeight >= height * 2)
                adjacent = new float[stride];
            columns = Columns(sourceWidth, width, 3, SamplingFilter.Lanczos3);
            // Share only adjacent equal weights. Equal first and last
            // references in PackRow imply both middle windows also match.
            if (PackedSimd.IsSupported && sourceWidth % width == 0)
                for (int x = 1; x < width; x++)
                    if (columns[x].Weights.AsSpan().SequenceEqual(columns[x - 1].Weights))
                        columns[x] = new SampleWindow(columns[x].Start, columns[x - 1].Weights);
        }

        internal (int First, int Count) InputRange(int first, int count)
        {
            if (first < 0 || first >= height) throw new ArgumentOutOfRangeException(nameof(first));
            if (count < 1 || count > height - first) throw new ArgumentOutOfRangeException(nameof(count));
            int start = rows[first].Start;
            var last = rows[first + count - 1];
            return (start, last.Start + last.Weights.Length - start);
        }

        internal void Reduce(int first, int count, ReadOnlySpan<byte> pixels, byte[] output, int outputRow = 0)
        {
            var range = InputRange(first, count);
            if (pixels.Length != checked(range.Count * stride)) throw new ArgumentException("Incomplete band.", nameof(pixels));
            if (outputRow < 0 || output.Length < checked(columns.Length * (outputRow + count) * 4)) throw new ArgumentException("Output too small.", nameof(output));
            for (int y = 0; y < count; y++)
            {
                var window = rows[first + y];
                int offset = (outputRow + y) * columns.Length * 4;
                if (adjacent != null && y + 1 < count)
                {
                    var second = rows[first + y + 1];
                    PairRows(pixels, range.First, window, second, adjacent);
                    PackRow(row, output.AsSpan(offset, columns.Length * 4));
                    PackRow(adjacent, output.AsSpan(offset + columns.Length * 4, columns.Length * 4));
                    y++;
                    continue;
                }
                Array.Clear(row);
                for (int i = 0; i < window.Weights.Length; i++)
                    Accumulate(row, pixels.Slice((window.Start - range.First + i) * stride, stride), window.Weights[i]);
                if (PackedSimd.IsSupported) PackRow(row, output.AsSpan(offset, columns.Length * 4));
                else Horizontal(row, columns, output, offset);
            }
        }

        // Adjacent vertical windows overlap. Unpack each source vector once
        // for both sums. Keep the original accumulation order in each lane.
        private void PairRows(ReadOnlySpan<byte> pixels, int origin, SampleWindow a, SampleWindow b, float[] next)
        {
            Array.Clear(row);
            Array.Clear(next);
            int overlap = b.Start - a.Start;
            int common = Math.Min(a.Weights.Length - overlap, b.Weights.Length);
            for (int i = 0; i < overlap; i++)
                Accumulate(row, pixels.Slice((a.Start - origin + i) * stride, stride), a.Weights[i]);
            var dst = MemoryMarshal.Cast<float, Vector128<float>>(row.AsSpan());
            var dst2 = MemoryMarshal.Cast<float, Vector128<float>>(next.AsSpan());
            for (int i = 0; i < common; i++)
            {
                var src = MemoryMarshal.Cast<byte, Vector128<byte>>(pixels.Slice((b.Start - origin + i) * stride, stride));
                var wa = Vector128.Create(a.Weights[i + overlap]);
                var wb = Vector128.Create(b.Weights[i]);
                for (int j = 0; j < src.Length; j++)
                {
                    var low = PackedSimd.ZeroExtendWideningLower(src[j]);
                    var high = PackedSimd.ZeroExtendWideningUpper(src[j]);
                    var p = PackedSimd.ConvertToSingle(PackedSimd.ZeroExtendWideningLower(low));
                    var q = PackedSimd.ConvertToSingle(PackedSimd.ZeroExtendWideningUpper(low));
                    var r = PackedSimd.ConvertToSingle(PackedSimd.ZeroExtendWideningLower(high));
                    var t = PackedSimd.ConvertToSingle(PackedSimd.ZeroExtendWideningUpper(high));
                    int k = j * 4;
                    dst[k] += p * wa;
                    dst[k + 1] += q * wa;
                    dst[k + 2] += r * wa;
                    dst[k + 3] += t * wa;
                    dst2[k] += p * wb;
                    dst2[k + 1] += q * wb;
                    dst2[k + 2] += r * wb;
                    dst2[k + 3] += t * wb;
                }
            }
            for (int i = common; i < b.Weights.Length; i++)
                Accumulate(next, pixels.Slice((b.Start - origin + i) * stride, stride), b.Weights[i]);
        }

        // Integer reduction ratios share all interior coefficients. Keep
        // four independent RGBA sums in flight with the same tap order as
        // HorizontalSimd, then narrow sixteen channels in one store.
        private void PackRow(float[] samples, Span<byte> destination)
        {
            var values = MemoryMarshal.Cast<float, Vector128<float>>(samples.AsSpan());
            var target = MemoryMarshal.Cast<byte, Vector128<byte>>(destination);
            int x = 0;
            for (int i = 0; i < target.Length; i++, x += 4)
            {
                SampleWindow p = columns[x], q = columns[x + 1], r = columns[x + 2], s = columns[x + 3];
                Vector128<float> a, b, c, d;
                if (p.Weights == s.Weights)
                {
                    a = b = c = d = Vector128<float>.Zero;
                    int x0 = p.Start, x1 = q.Start, x2 = r.Start, x3 = s.Start;
                    foreach (float tap in p.Weights)
                    {
                        a += values[x0++] * tap;
                        b += values[x1++] * tap;
                        c += values[x2++] * tap;
                        d += values[x3++] * tap;
                    }
                }
                else
                {
                    a = Sum(values, p);
                    b = Sum(values, q);
                    c = Sum(values, r);
                    d = Sum(values, s);
                }
                var lo = PackedSimd.ConvertNarrowingSaturateSigned(Round(a), Round(b));
                var hi = PackedSimd.ConvertNarrowingSaturateSigned(Round(c), Round(d));
                target[i] = PackedSimd.ConvertNarrowingSaturateUnsigned(lo, hi);
            }
            for (; x < columns.Length; x++)
            {
                var value = Sum(values, columns[x]);
                destination[x * 4] = ToByte(value.GetElement(0));
                destination[x * 4 + 1] = ToByte(value.GetElement(1));
                destination[x * 4 + 2] = ToByte(value.GetElement(2));
                destination[x * 4 + 3] = ToByte(value.GetElement(3));
            }

            // Doubling is exact. Truncating before the integer addition
            // keeps floats immediately below n + 0.5 on the lower byte.
            static Vector128<int> Round(Vector128<float> value) =>
                (PackedSimd.ConvertToInt32Saturate(value + value) + Vector128.Create(1)) >> 1;

            static Vector128<float> Sum(ReadOnlySpan<Vector128<float>> values, SampleWindow window)
            {
                int start = window.Start;
                var sum = Vector128<float>.Zero;
                foreach (float tap in window.Weights) sum += values[start++] * tap;
                return sum;
            }
        }
    }

    private static SampleWindow[] Columns(int sourceWidth, int width, int radius, SamplingFilter filter)
    {
        var columns = new SampleWindow[width];
        for (var x = 0; x < width; x++)
            columns[x] = Window(sourceWidth, width, x, radius, filter);
        return columns;
    }

    private static RgbaImage Resample(int sourceWidth, int sourceHeight, RgbaImage output, int radius,
        SamplingFilter filter, byte[] source, ReadRows? read)
    {
        int width = output.Width, height = output.Height;
        var columns = Columns(sourceWidth, width, radius, filter);

        // Photon samples vertically first and keeps fractional channel values until the horizontal pass.
        int stride = sourceWidth * 4;
        int capacity = source.Length / stride;
        // A reduction has at most seven overlapping Lanczos3 windows per
        // source line (six lobes plus edge rounding). Retain only unfinished
        // sums at strip boundaries. In-memory resizes need just one row.
        int slots = read is null || capacity == sourceHeight ? 1 : 8;
        var rows = new float[slots][];
        var windows = new SampleWindow[slots];
        int next = 0;
        for (int first = 0; first < sourceHeight;)
        {
            int count = Math.Min(capacity, sourceHeight - first);
            if (read is not null) read(first, count, source.AsSpan(0, count * stride));
            int end = first + count;
            for (int y = next; y < height; y++)
            {
                int slot = y % slots;
                var window = windows[slot];
                if (window.Weights is null)
                {
                    window = Window(sourceHeight, height, y, radius, filter);
                    if (window.Start >= end) break;
                    windows[slot] = window;
                    if (rows[slot] is null) rows[slot] = new float[stride];
                    else Array.Clear(rows[slot]);
                }
                var row = rows[slot];
                int limit = window.Start + window.Weights.Length;
                int stop = Math.Min(end, limit);
                for (int line = Math.Max(first, window.Start); line < stop; line++)
                    Accumulate(row, source.AsSpan((line - first) * stride, stride), window.Weights[line - window.Start]);

                if (limit > end) continue;
                Horizontal(row, columns, output.Buffer, y * width * 4);
                windows[slot] = default;
                next = y + 1;
            }
            first = end;
        }
        return output;
    }

    private static void Horizontal(float[] row, SampleWindow[] columns, byte[] output, int offset)
    {
        if (PackedSimd.IsSupported)
        {
            HorizontalSimd(row, columns, output, offset);
            return;
        }

        for (var x = 0; x < columns.Length; x++)
        {
            var column = columns[x];
            var index = column.Start * 4;
            float red = 0, green = 0, blue = 0, alpha = 0;
            foreach (var weight in column.Weights)
            {
                red += row[index] * weight;
                green += row[index + 1] * weight;
                blue += row[index + 2] * weight;
                alpha += row[index + 3] * weight;
                index += 4;
            }
            int dst = offset + x * 4;
            output[dst] = ToByte(red);
            output[dst + 1] = ToByte(green);
            output[dst + 2] = ToByte(blue);
            output[dst + 3] = ToByte(alpha);
        }
    }

    private static void Accumulate(float[] row, ReadOnlySpan<byte> pixels, float weight)
    {
        int c = 0;
        if (PackedSimd.IsSupported)
        {
            var src = MemoryMarshal.Cast<byte, Vector128<byte>>(pixels);
            var dst = MemoryMarshal.Cast<float, Vector128<float>>(row.AsSpan());
            var scale = Vector128.Create(weight);
            for (int i = 0; i < src.Length; i++)
            {
                var low = PackedSimd.ZeroExtendWideningLower(src[i]);
                var high = PackedSimd.ZeroExtendWideningUpper(src[i]);
                int j = i * 4;
                dst[j] += PackedSimd.ConvertToSingle(PackedSimd.ZeroExtendWideningLower(low)) * scale;
                dst[j + 1] += PackedSimd.ConvertToSingle(PackedSimd.ZeroExtendWideningUpper(low)) * scale;
                dst[j + 2] += PackedSimd.ConvertToSingle(PackedSimd.ZeroExtendWideningLower(high)) * scale;
                dst[j + 3] += PackedSimd.ConvertToSingle(PackedSimd.ZeroExtendWideningUpper(high)) * scale;
            }
            c = src.Length * 16;
        }
        for (; c < pixels.Length; c++) row[c] += pixels[c] * weight;
    }

    private static void HorizontalSimd(float[] row, SampleWindow[] columns, byte[] output, int dst)
    {
        var pixels = MemoryMarshal.Cast<float, Vector128<float>>(row.AsSpan());
        foreach (var column in columns)
        {
            int index = column.Start;
            var sum = Vector128<float>.Zero;
            foreach (float weight in column.Weights) sum += pixels[index++] * weight;
            output[dst++] = ToByte(PackedSimd.ExtractScalar(sum, 0));
            output[dst++] = ToByte(PackedSimd.ExtractScalar(sum, 1));
            output[dst++] = ToByte(PackedSimd.ExtractScalar(sum, 2));
            output[dst++] = ToByte(PackedSimd.ExtractScalar(sum, 3));
        }
    }

    private readonly record struct SampleWindow(int Start, float[] Weights);

    private static SampleWindow Window(int sourceLength, int targetLength, int position, int radius, SamplingFilter filter)
    {
        var ratio = (float)sourceLength / targetLength;
        var scale = Math.Max(1f, ratio);
        var support = radius * scale;
        var centre = (position + 0.5f) * ratio;
        var start = Math.Clamp((int)MathF.Floor(centre - support), 0, sourceLength - 1);
        var end = (int)Math.Clamp((long)MathF.Ceiling(centre + support), start + 1, sourceLength);
        var weights = new float[end - start];
        centre -= 0.5f;
        float sum = 0;
        for (var i = 0; i < weights.Length; i++)
        {
            var distance = (start + i - centre) / scale;
            weights[i] = Kernel(distance, filter);
            sum += weights[i];
        }
        for (var i = 0; i < weights.Length; i++) weights[i] /= sum;
        return new(start, weights);
    }

    private static float Kernel(float distance, SamplingFilter filter)
    {
        var x = MathF.Abs(distance);
        var square = x * x;
        return filter switch
        {
            SamplingFilter.Triangle => Math.Max(0f, 1f - x),
            SamplingFilter.CatmullRom when x < 1f => (9f * (square * x) - 15f * square + 6f) / 6f,
            SamplingFilter.CatmullRom when x < 2f => (-3f * (square * x) + 15f * square - 24f * x + 12f) / 6f,
            SamplingFilter.CatmullRom => 0f,
            SamplingFilter.Gaussian => (1f / (MathF.Sqrt(2f * MathF.PI) * 0.5f)) * ResizeMath.GaussianExp(-square / 0.5f),
            SamplingFilter.Lanczos3 => x < 3f ? Sinc(distance) * Sinc(distance / 3f) : 0f,
            _ => throw new ArgumentOutOfRangeException(nameof(filter))
        };
    }

    private static float Sinc(float x)
    {
        if (x == 0f) return 1f;
        var angle = x * MathF.PI;
        return MathF.Sin(angle) / angle;
    }

    // Round halves up after clipping. Adding the half in double precision preserves floats just below a tie.
    private static byte ToByte(float value) => (byte)(Math.Clamp(value, 0f, 255f) + 0.5d);

    /// <summary>Resize an image using the nearest-neighbour sampling mode.</summary>
    public static RgbaImage ResizeNearest(RgbaImage image, int width, int height)
    {
        if (width == image.Width && height == image.Height) return new RgbaImage(image.Pixels, width, height);
        var output = new RgbaImage(width, height);
        if (output.Buffer.Length == 0) return output;
        if (image.Buffer.Length == 0) throw new ArgumentException("An empty source cannot supply pixels.", nameof(image));

        var xRatio = (float)image.Width / width;
        var yRatio = (float)image.Height / height;
        for (var y = 0; y < height; y++)
        {
            var sourceY = Math.Min((int)((y + 0.5f) * yRatio), image.Height - 1);
            for (var x = 0; x < width; x++)
            {
                var sourceX = Math.Min((int)((x + 0.5f) * xRatio), image.Width - 1);
                var from = (sourceY * image.Width + sourceX) * 4;
                image.Buffer.AsSpan(from, 4).CopyTo(output.Buffer.AsSpan((y * width + x) * 4, 4));
            }
        }
        return output;
    }
}
