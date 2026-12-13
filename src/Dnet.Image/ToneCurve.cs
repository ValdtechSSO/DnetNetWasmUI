using static System.Buffers.Binary.BinaryPrimitives;
using static Dnet.Image.MatrixProfile;

namespace Dnet.Image;

// Decode at the 256 input levels. For the inverse, sample the same function at
// half-code boundaries. This rounds in encoded space without a per-pixel power.
internal sealed class ToneCurve
{
    internal readonly double[] Decode = new double[256];
    private readonly double[] boundaries = new double[255];
    private readonly byte[] index = new byte[4097];

    private readonly ReadOnlyMemory<byte> samples;
    private readonly double g, a, b, c, d, e, f;
    private readonly int type;

    internal ToneCurve(ReadOnlyMemory<byte> payload)
    {
        var tag = payload.Span;
        if (tag.Length < 12) throw Invalid();
        if (tag.StartsWith("curv"u8))
        {
            int n = ReadInt32BigEndian(tag[8..]);
            if (n < 0 || n > (tag.Length - 12) / 2) throw Invalid();
            if (n <= 1)
            {
                g = n == 0 ? 1 : ReadUInt16BigEndian(tag[12..]) / 256d;
                if (g <= 0) throw Invalid();
            }
            else
            {
                samples = payload.Slice(12, 2 * n);
                int lastSample = 0;
                for (int i = 0; i < n; i++)
                {
                    int value = ReadUInt16BigEndian(samples.Span[(2 * i)..]);
                    if (value < lastSample) throw Invalid();
                    lastSample = value;
                }
            }
        }
        else if (tag.StartsWith("para"u8))
        {
            type = ReadUInt16BigEndian(tag[8..]);
            int n = type switch
            {
                0 => 1, 1 => 3, 2 => 4, 3 => 5, 4 => 7,
                _ => throw new NotSupportedException("Unsupported ICC parametric curve function.")
            };
            if (tag.Length < 12 + 4 * n) throw Invalid();
            g = Fixed(tag, 12);
            a = type == 0 ? 1 : Fixed(tag, 16);
            b = type == 0 ? 0 : Fixed(tag, 20);
            c = type >= 2 ? Fixed(tag, 24) : 0;
            d = type >= 3 ? Fixed(tag, 28) : 0;
            e = type == 4 ? Fixed(tag, 32) : 0;
            f = type == 4 ? Fixed(tag, 36) : 0;
            if (g <= 0 || a <= 0 || (type >= 3 && (c < 0 || a * d + b < -1e-5))) throw Invalid();
        }
        else throw new NotSupportedException("Unsupported ICC tone curve type.");

        double previous = 0;
        for (int i = 0; i <= 510; i++)
        {
            previous = Evaluate(i, 510, previous);
            if ((i & 1) == 0) Decode[i / 2] = previous;
            else boundaries[i / 2] = previous;
        }
        if (Decode[255] <= Decode[0]) throw Invalid();
        int code = 0;
        for (int j = 0; j < index.Length; j++)
        {
            while (code < 255 && boundaries[code] <= j / 4096d) code++;
            index[j] = (byte)code;
        }
    }

    // Retain the original ICC data so higher precision never interpolates the RGBA8 tables.
    internal double Evaluate(int numerator, int denominator, double previous)
    {
        double value;
        if (!samples.IsEmpty)
        {
            int last = samples.Length / 2 - 1;
            double pos = numerator * (double)last / denominator;
            int j = Math.Min((int)pos, last - 1);
            var pair = samples.Span[(2 * j)..];
            int left = ReadUInt16BigEndian(pair), right = ReadUInt16BigEndian(pair[2..]);
            value = (left + (right - left) * (pos - j)) / 65535;
        }
        else
        {
            double x = numerator / (double)denominator;
            value = type switch
            {
                0 => g == 1 ? x : Math.Pow(x, g),
                1 or 2 => Math.Pow(Math.Max(0, a * x + b), g) + c,
                _ => x < d ? c * x + f : Math.Pow(Math.Max(0, a * x + b), g) + e
            };
        }
        if (!double.IsFinite(value)) throw Invalid();
        value = Math.Clamp(value, 0, 1);
        if (value < previous - .00002) throw Invalid();
        return Math.Max(value, previous);
    }

    internal byte Encode(double linear)
    {
        if (linear <= Decode[0]) return 0;
        if (linear >= Decode[255]) return 255;
        int code = index[(int)(linear * 4096)];
        while (code < 255 && linear >= boundaries[code]) code++;
        return (byte)code;
    }

    internal double[] Decode16()
    {
        var values = new double[65536];
        double previous = 0;
        for (int i = 0; i < values.Length; i++)
            values[i] = previous = Evaluate(i, 65535, previous);
        return values;
    }
}

// Half-code thresholds implement rounding in encoded space. Bucket bounds keep
// the inverse search short even for dark inputs and sampled curves with plateaus.
internal sealed class CurveEncoder16
{
    private const int Buckets = 65536;
    private readonly double[] thresholds = new double[65535];
    private readonly ushort[] index = new ushort[Buckets + 1];
    private readonly double min, max;

    internal CurveEncoder16(ToneCurve curve)
    {
        min = curve.Decode[0];
        max = curve.Decode[255];
        double previous = min;
        for (int i = 0; i < thresholds.Length; i++)
            thresholds[i] = previous = curve.Evaluate(2 * i + 1, 131070, previous);
        int code = 0;
        for (int i = 0; i <= Buckets; i++)
        {
            while (code < thresholds.Length && thresholds[code] <= i / (double)Buckets) code++;
            index[i] = (ushort)code;
        }
    }

    internal ushort Encode(double value)
    {
        if (value <= min) return 0;
        if (value >= max) return 65535;
        int bucket = (int)(value * Buckets);
        int lo = index[bucket], hi = index[bucket + 1];
        // Most inverse buckets contain at most one transition. Keep the
        // exact binary64 threshold, including repeated profile entries.
        if (hi == lo) return (ushort)lo;
        if (hi == lo + 1) return (ushort)(value >= thresholds[lo] ? hi : lo);
        while (hi - lo > 8)
        {
            int mid = (lo + hi) / 2;
            if (value >= thresholds[mid]) lo = mid + 1;
            else hi = mid;
        }
        while (lo < hi && value >= thresholds[lo]) lo++;
        return (ushort)lo;
    }
}
