using static System.Buffers.Binary.BinaryPrimitives;

namespace Dnet.Image.ColorManagement;

// One end of a transform. All conversions meet in relative D50 XYZ.
internal sealed class IccDevice
{
    internal const double X = .9642, Z = .8249;
    internal readonly int Channels;
    internal readonly byte[] Bytes;
    internal readonly double Black;
    private readonly double[]? matrix;
    private readonly double[][]? curves;
    private readonly CurveEncoder16[]? encoders;
    private readonly IccLookup? lookup;
    private readonly bool lab;

    private static InvalidDataException Invalid() => new("Malformed ICC device profile.");

    internal IccDevice(ReadOnlySpan<byte> profile, bool source, IccIntent intent, bool compensate)
    {
        if (profile.Length is < 132 or > 16777216 || ReadInt32BigEndian(profile) != profile.Length
            || !profile.Slice(36, 4).SequenceEqual("acsp"u8)) throw Invalid();
        if (profile[8] is not (2 or 4) || ReadUInt32BigEndian(profile[12..]) is not
            (0x6D6E7472 or 0x73636E72 or 0x73706163 or 0x70727472))
            throw new NotSupportedException("Expected an ICC v2/v4 input, display, colour space or output profile.");
        Channels = ReadUInt32BigEndian(profile[16..]) switch
        {
            0x47524159 => 1, 0x52474220 => 3, 0x434D594B => 4,
            _ => throw new NotSupportedException("Expected GRAY, RGB or CMYK.")
        };
        lab = profile.Slice(20, 4).SequenceEqual("Lab "u8);
        if (!lab && !profile.Slice(20, 4).SequenceEqual("XYZ "u8))
            throw new NotSupportedException("Expected XYZ or Lab PCS.");
        if (Math.Abs(MatrixProfile.Fixed(profile, 68) - X) > .001 || Math.Abs(MatrixProfile.Fixed(profile, 72) - 1) > .001 ||
            Math.Abs(MatrixProfile.Fixed(profile, 76) - Z) > .001) throw Invalid();
        int n = ReadInt32BigEndian(profile[128..]);
        if (n is < 1 or > 1024 || n > (profile.Length - 132) / 12) throw Invalid();
        Bytes = profile.ToArray();
        var tags = new Dictionary<uint, (int Start, int Length)>();
        bool hasLuts = false;
        for (int i = 0; i < n; i++)
        {
            var entry = profile[(132 + 12 * i)..];
            uint id = ReadUInt32BigEndian(entry);
            int start = ReadInt32BigEndian(entry[4..]), length = ReadInt32BigEndian(entry[8..]);
            if (start % 4 != 0 || start < 132 + 12 * n || length < 8 || length > Bytes.Length - start) throw Invalid();
            foreach (var other in tags.Values)
                if (start < other.Start + other.Length && other.Start < start + length &&
                    (start != other.Start || length != other.Length)) throw Invalid();
            if (!tags.TryAdd(id, (start, length))) throw Invalid();
            if ((id >> 8) is 0x443242 or 0x423244)
                throw new NotSupportedException("ICC multi-process element transforms are unsupported.");
            hasLuts |= (id >> 8) is 0x413242 or 0x423241;
        }

        ReadOnlyMemory<byte> Tag(uint id) => tags.TryGetValue(id, out var item)
            ? Bytes.AsMemory(item.Start, item.Length) : default;

        IccLookup Lookup(bool toPcs)
        {
            uint first = toPcs ? 0x41324230u : 0x42324130u;
            var payload = Tag(first + (uint)intent);
            if (payload.IsEmpty) payload = Tag(first);
            if (payload.IsEmpty) throw new NotSupportedException("Profile lacks the requested ICC transform direction.");
            return new(payload, toPcs ? Channels : 3, toPcs ? 3 : Channels, toPcs, lab);
        }

        if (hasLuts) lookup = Lookup(source);
        else
        {
            ToneCurve[] trc;
            if (Channels == 1 && !lab)
            {
                var gray = Tag(0x6B545243); // kTRC
                if (gray.IsEmpty) throw Invalid();
                trc = [new ToneCurve(gray)];
            }
            else if (Channels == 3)
            {
                var rgb = MatrixProfile.Load(profile);
                trc = [rgb.Red, rgb.Green, rgb.Blue];
                matrix = source ? rgb.Matrix : rgb.Inverse;
            }
            else throw new NotSupportedException("Expected an ICC lookup table for this device.");
            // MatrixProfile reuses ToneCurve instances for byte-identical tags.
            // Share their immutable 65,536-entry tables, including the case
            // where only green and blue have the same curve.
            if (source) curves = new double[Channels][];
            else encoders = new CurveEncoder16[Channels];
            for (int i = 0; i < Channels; i++)
            {
                int j = 0;
                while (trc[j] != trc[i]) j++;
                if (curves != null) curves[i] = j == i ? trc[i].Decode16() : curves[j];
                else encoders![i] = j == i ? new CurveEncoder16(trc[i]) : encoders[j];
            }
        }

        if (!compensate) return;
        var black = Tag(0x626B7074).Span;
        if (!black.IsEmpty)
        {
            if (black.Length < 20 || !black.StartsWith("XYZ "u8)) throw Invalid();
            Black = MatrixProfile.Fixed(black, 12);
        }
        else if (lookup != null)
        {
            Span<double> v = stackalloc double[4];
            v.Clear();
            if (Channels == 4) v[3] = 1;
            var forward = source ? lookup : Lookup(true);
            forward.Apply(v);
            DecodePcs(v, forward);
            Black = Math.Max(0, v[1]);
        }
        else if (curves != null) Black = curves[Channels == 1 ? 0 : 1][0];
        if (Black is < 0 or >= 1) throw Invalid();
    }

    private static double InverseLab(double f) => f > 6d / 29 ? f * f * f : (f - 4d / 29) * (108d / 841);
    private static double Lab(double t) => t > 216d / 24389 ? Math.Cbrt(t) : (841d / 108) * t + 4d / 29;

    private void DecodePcs(Span<double> v, IccLookup table)
    {
        if (!lab)
        {
            for (int i = 0; i < 3; i++) v[i] *= table.XyzScale;
            return;
        }
        double scale = table.LabScale;
        double fy = (100 * v[0] * scale + 16) / 116;
        double fx = fy + (255 * v[1] * scale - 128) / 500;
        double fz = fy - (255 * v[2] * scale - 128) / 200;
        v[0] = X * InverseLab(fx);
        v[1] = InverseLab(fy);
        v[2] = Z * InverseLab(fz);
    }

    private void EncodePcs(Span<double> v, IccLookup table)
    {
        if (!lab)
        {
            for (int i = 0; i < 3; i++) v[i] /= table.XyzScale;
            return;
        }
        double fx = Lab(v[0] / X), fy = Lab(v[1]), fz = Lab(v[2] / Z);
        v[0] = (116 * fy - 16) / (100 * table.LabScale);
        v[1] = (500 * (fx - fy) + 128) / (255 * table.LabScale);
        v[2] = (200 * (fy - fz) + 128) / (255 * table.LabScale);
    }

    private void Multiply(Span<double> v)
    {
        var m = matrix!;
        double x = v[0], y = v[1], z = v[2];
        for (int j = 0; j < 3; j++) v[j] = m[3 * j] * x + m[3 * j + 1] * y + m[3 * j + 2] * z;
    }

    internal void Decode(ReadOnlySpan<ushort> input, Span<double> v)
    {
        if (lookup != null)
        {
            for (int i = 0; i < Channels; i++) v[i] = input[i] / 65535d;
            lookup.Apply(v);
            DecodePcs(v, lookup);
            return;
        }
        for (int i = 0; i < Channels; i++) v[i] = curves![i][input[i]];
        if (Channels == 1)
        {
            v[1] = v[0];
            v[2] = Z * v[0];
            v[0] *= X;
        }
        else Multiply(v);
    }

    internal void Encode(Span<double> v, Span<ushort> output, IccIntent intent)
    {
        if (lookup != null)
        {
            EncodePcs(v, lookup);
            lookup.Apply(v);
            for (int i = 0; i < Channels; i++) output[i] = (ushort)(Math.Clamp(v[i], 0, 1) * 65535 + .5);
            return;
        }
        if (Channels == 1) v[0] = v[1];
        else
        {
            double y = Math.Clamp(v[1], 0, 1);
            Multiply(v);
            if (intent == IccIntent.Perceptual)
            {
                // Matrix profiles have no perceptual table. Compress out-of-gamut
                // chroma toward a neutral of equal luminance, keeping hue ratios.
                double scale = 1;
                for (int c = 0; c < 3; c++)
                {
                    if (v[c] < 0) scale = Math.Min(scale, y / (y - v[c]));
                    if (v[c] > 1) scale = Math.Min(scale, (1 - y) / (v[c] - y));
                }
                if (scale < 1)
                    for (int c = 0; c < 3; c++) v[c] = y + scale * (v[c] - y);
            }
        }
        for (int i = 0; i < Channels; i++) output[i] = encoders![i].Encode(v[i]);
    }
}
