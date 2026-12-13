using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Wasm;
using static System.Buffers.Binary.BinaryPrimitives;

namespace Dnet.Image.ColorManagement;

// An ICC LUT maps normalized device/PCS codes in place. PCS encoding is handled
// by the caller. The last grid coordinate varies fastest, then output channels.
internal sealed class IccLookup
{
    private readonly ReadOnlyMemory<byte> data;
    private readonly int inputs, outputs, inputCount, outputCount, precision, gridStart;
    private readonly double[]? inputTable, outputTable;
    private readonly Vertex[]? grid;
    private readonly int[] corners = [];
    private readonly int[] sizes, strides;
    private readonly bool forward, legacy;
    private readonly double[]? matrix;
    private readonly ToneCurve[]? a, b, m;
    internal readonly double XyzScale, LabScale;

    private static InvalidDataException Invalid() => new("Malformed ICC transform table.");

    internal IccLookup(ReadOnlyMemory<byte> tag, int inputChannels, int outputChannels, bool toPcs, bool lab)
    {
        data = tag;
        inputs = inputChannels;
        outputs = outputChannels;
        forward = toPcs;
        sizes = new int[inputs];
        strides = new int[inputs];
        var bytes = tag.Span;
        if (bytes.Length < 12 || bytes[8] != inputs || bytes[9] != outputs) throw Invalid();
        bool lut8 = bytes.StartsWith("mft1"u8);
        legacy = lut8 || bytes.StartsWith("mft2"u8);
        XyzScale = lut8 ? 255d / 128 : 65535d / 32768;
        LabScale = legacy && !lut8 ? 65535d / 65280 : 1;
        if (legacy)
        {
            if (bytes.Length < (lut8 ? 48 : 52)) throw Invalid();
            precision = lut8 ? 1 : 2;
            inputCount = lut8 ? 256 : U16(48);
            outputCount = lut8 ? 256 : U16(50);
            if (inputCount is < 2 or > 4096 || outputCount is < 2 or > 4096) throw Invalid();
            // The legacy matrix is only active on XYZ input.
            if (!forward && !lab) matrix = Matrix(12, false);
            gridStart = (lut8 ? 48 : 52) + inputs * inputCount * precision;
            sizes.AsSpan().Fill(bytes[10]);
            int outputStart = CheckGrid();
            if (outputs * outputCount * precision > bytes.Length - outputStart) throw Invalid();
            inputTable = PrepareTable(lut8 ? 48 : 52, inputs, inputCount);
            outputTable = PrepareTable(outputStart, outputs, outputCount);
            corners = PrepareCorners();
            grid = PrepareGrid(outputStart);
            return;
        }
        if (!(forward ? bytes.StartsWith("mAB "u8) : bytes.StartsWith("mBA "u8)))
            throw new NotSupportedException("Expected lut8, lut16, lutAToB or lutBToA.");
        if (bytes.Length < 32) throw Invalid();
        int bo = Offset(12), matrixOffset = Offset(16), mo = Offset(20), gridOffset = Offset(24), ao = Offset(28);
        if (bo == 0 || (mo == 0) != (matrixOffset == 0) || (ao == 0) != (gridOffset == 0)
            || (gridOffset == 0 && inputs != outputs)) throw Invalid();
        b = Curves(bo, 3);
        if (mo != 0)
        {
            matrix = Matrix(matrixOffset, true);
            m = Curves(mo, 3);
        }
        if (gridOffset != 0)
        {
            a = Curves(ao, forward ? inputs : outputs);
            if (gridOffset > bytes.Length - 20) throw Invalid();
            precision = bytes[gridOffset + 16];
            if (precision is not (1 or 2)) throw Invalid();
            for (int i = 0; i < inputs; i++) sizes[i] = bytes[gridOffset + i];
            gridStart = gridOffset + 20;
            int end = CheckGrid();
            corners = PrepareCorners();
            grid = PrepareGrid(end);
        }
    }

    private int U16(int offset) => ReadUInt16BigEndian(data.Span[offset..]);

    private int Offset(int p)
    {
        int value = ReadInt32BigEndian(data.Span[p..]);
        if (value != 0 && (value < 32 || value % 4 != 0 || value >= data.Length)) throw Invalid();
        return value;
    }

    private int CheckGrid()
    {
        long size = outputs * precision;
        for (int i = inputs - 1; i >= 0; i--)
        {
            if (sizes[i] < 2) throw Invalid();
            strides[i] = (int)size / (precision * outputs);
            size *= sizes[i];
            if (size > data.Length - gridStart) throw Invalid();
        }
        return gridStart + (int)size;
    }

    private double[] Matrix(int start, bool offsets)
    {
        var values = new double[12];
        int n = offsets ? 12 : 9;
        if (start > data.Length - 4 * n) throw Invalid();
        for (int i = 0; i < n; i++) values[i] = MatrixProfile.Fixed(data.Span, start + 4 * i);
        return values;
    }

    private ToneCurve[] Curves(int start, int count)
    {
        var result = new ToneCurve[count];
        for (int i = 0; i < count; i++)
        {
            if (start > data.Length - 12) throw Invalid();
            var bytes = data.Span[start..];
            int size;
            if (bytes.StartsWith("curv"u8))
            {
                int n = ReadInt32BigEndian(bytes[8..]);
                if (n < 0 || n > (bytes.Length - 12) / 2) throw Invalid();
                size = 12 + 2 * n;
            }
            else if (bytes.StartsWith("para"u8))
            {
                int n = U16(start + 8) switch { 0 => 1, 1 => 3, 2 => 4, 3 => 5, 4 => 7, _ => throw Invalid() };
                size = 12 + 4 * n;
            }
            else throw Invalid();
            if (size > bytes.Length) throw Invalid();
            result[i] = new ToneCurve(data.Slice(start, size));
            start += (size + 3) & ~3;
        }
        return result;
    }

    private double Sample(int offset) => precision == 1 ? data.Span[offset] / 255d : U16(offset) / 65535d;

    private double[]? PrepareTable(int start, int channels, int count)
    {
        var table = new double[channels * count];
        bool identity = count == 2;
        for (int i = 0; i < table.Length; i++)
        {
            table[i] = Sample(start + i * precision);
            identity &= table[i] == (i & 1);
        }
        // Only a two-point identity can be elided without changing the last
        // bit of the interpolated result. The grid already clamps its inputs.
        return identity ? null : table;
    }

    private static void Tables(Span<double> v, double[] table, int channels, int count)
    {
        for (int i = 0; i < channels; i++)
        {
            double t = Math.Clamp(v[i], 0, 1) * (count - 1);
            int k = Math.Min((int)t, count - 2);
            int p = i * count + k;
            double first = table[p];
            v[i] = first + (table[p + 1] - first) * (t - k);
        }
    }

    private int[] PrepareCorners()
    {
        var offsets = new int[1 << inputs];
        for (int axis = 0; axis < inputs; axis++)
        {
            int n = 1 << axis;
            for (int i = 0; i < n; i++) offsets[i + n] = offsets[i] + strides[axis];
        }
        return offsets;
    }

    private struct Vertex
    {
        internal double X, Y, Z, K;

        internal void Add(in Vertex value, double weight)
        {
            X += weight * value.X;
            Y += weight * value.Y;
            Z += weight * value.Z;
            K += weight * value.K;
        }
    }

    private Vertex[]? PrepareGrid(int end)
    {
        // Bound the expanded grid to 256 KiB. Large printer profiles remain
        // packed in their original byte buffer instead of expanding up to 8x.
        int count = (end - gridStart) / (precision * outputs);
        if (inputs == 1 || outputs == 1 || count > 8192) return null;
        var samples = new Vertex[count];
        for (int i = 0, p = gridStart; i < count; i++, p += precision * outputs)
        {
            samples[i].X = Sample(p);
            samples[i].Y = Sample(p + precision);
            samples[i].Z = Sample(p + 2 * precision);
            if (outputs == 4) samples[i].K = Sample(p + 3 * precision);
        }
        return samples;
    }

    private double Position(double value, int axis, ref int origin)
    {
        double pos = Math.Clamp(value, 0, 1) * (sizes[axis] - 1);
        int cell = Math.Min((int)pos, sizes[axis] - 2);
        origin += cell * strides[axis];
        return pos - cell;
    }

    private void Grid(Span<double> v)
    {
        if (grid == null)
        {
            PackedGrid(v);
            return;
        }

        // Reuse the first two dimensions' weights across all planes. Preserve
        // the order of both products and sums for exact half-code rounding.
        int origin = 0;
        double x = Position(v[0], 0, ref origin), y = Position(v[1], 1, ref origin);
        double z = Position(v[2], 2, ref origin), k = inputs == 4 ? Position(v[3], 3, ref origin) : 0;
        double a = (1 - x) * (1 - y), b = x * (1 - y), c = (1 - x) * y, d = x * y;
#if IMAGE_ICC_SIMD
        if (PackedSimd.IsSupported)
        {
            // Each vertex occupies XY and ZK. Preserve the scalar corner order.
            var values = MemoryMarshal.Cast<Vertex, Vector128<double>>(grid.AsSpan());
            var xy = Vector128<double>.Zero;
            var zk = Vector128<double>.Zero;
            for (int i = 0; i < corners.Length; i += 4)
            {
                double wz = (i & 4) == 0 ? 1 - z : z;
                double wk = (i & 8) == 0 ? 1 - k : k;
                int index = 2 * (origin + corners[i]);
                var factor = Vector128.Create(a * wz * wk);
                xy += values[index] * factor;
                zk += values[index + 1] * factor;
                index = 2 * (origin + corners[i + 1]);
                factor = Vector128.Create(b * wz * wk);
                xy += values[index] * factor;
                zk += values[index + 1] * factor;
                index = 2 * (origin + corners[i + 2]);
                factor = Vector128.Create(c * wz * wk);
                xy += values[index] * factor;
                zk += values[index + 1] * factor;
                index = 2 * (origin + corners[i + 3]);
                factor = Vector128.Create(d * wz * wk);
                xy += values[index] * factor;
                zk += values[index + 1] * factor;
            }
            var result = MemoryMarshal.Cast<double, Vector128<double>>(v);
            result[0] = xy;
            result[1] = zk;
            return;
        }
#endif
        Vertex sum = default;
        for (int i = 0; i < corners.Length; i += 4)
        {
            double wz = (i & 4) == 0 ? 1 - z : z;
            double wk = (i & 8) == 0 ? 1 - k : k;
            sum.Add(grid[origin + corners[i]], a * wz * wk);
            sum.Add(grid[origin + corners[i + 1]], b * wz * wk);
            sum.Add(grid[origin + corners[i + 2]], c * wz * wk);
            sum.Add(grid[origin + corners[i + 3]], d * wz * wk);
        }
        v[0] = sum.X;
        v[1] = sum.Y;
        v[2] = sum.Z;
        v[3] = sum.K;
    }

    private void PackedGrid(Span<double> v)
    {
        Span<double> weights = stackalloc double[16];
        weights[0] = 1;
        int n = 1, origin = 0;
        for (int i = 0; i < inputs; i++, n *= 2)
        {
            double t = Position(v[i], i, ref origin);
            for (int j = 0; j < n; j++)
            {
                weights[j + n] = weights[j] * t;
                weights[j] *= 1 - t;
            }
        }

        v.Clear();
        for (int j = 0; j < n; j++)
        {
            int p = gridStart + (origin + corners[j]) * precision * outputs;
            for (int c = 0; c < outputs; c++) v[c] += weights[j] * Sample(p + c * precision);
        }
    }

    private void Multiply(Span<double> v)
    {
        if (matrix == null) return;
        double x = v[0], y = v[1], z = v[2];
        for (int i = 0; i < 3; i++)
            v[i] = matrix[3 * i] * x + matrix[3 * i + 1] * y + matrix[3 * i + 2] * z + matrix[9 + i];
    }

    private static void Curves(Span<double> v, ToneCurve[]? curves)
    {
        if (curves == null) return;
        const int steps = 1 << 24;
        for (int i = 0; i < curves.Length; i++)
            v[i] = curves[i].Evaluate((int)(Math.Clamp(v[i], 0, 1) * steps + .5), steps, 0);
    }

    internal void Apply(Span<double> v)
    {
        if (legacy)
        {
            Multiply(v);
            if (inputTable != null) Tables(v, inputTable, inputs, inputCount);
            Grid(v);
            if (outputTable != null) Tables(v, outputTable, outputs, outputCount);
            else for (int i = 0; i < outputs; i++) v[i] = Math.Clamp(v[i], 0, 1);
        }
        else if (forward)
        {
            Curves(v, a);
            if (gridStart != 0) Grid(v);
            Curves(v, m);
            Multiply(v);
            Curves(v, b);
        }
        else
        {
            Curves(v, b);
            Multiply(v);
            Curves(v, m);
            if (gridStart != 0) Grid(v);
            Curves(v, a);
        }
    }
}
