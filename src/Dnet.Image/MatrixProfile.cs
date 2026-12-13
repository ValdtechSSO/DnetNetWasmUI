using static System.Buffers.Binary.BinaryPrimitives;

namespace Dnet.Image;

/// <summary>An immutable ICC v2 or v4 RGB matrix profile with a D50 XYZ connection space.</summary>
internal sealed class MatrixProfile
{
    private readonly byte[] data;
    internal readonly double[] Matrix;
    internal readonly double[] Inverse;
    internal readonly ToneCurve Red, Green, Blue;

    /// <summary>The original profile payload, ready to embed in an image.</summary>
    public ReadOnlySpan<byte> Bytes => data;

    /// <summary>ICC major version, either 2 or 4.</summary>
    public int MajorVersion => data[8];

    /// <summary>First profile description, or an empty string if none can be read.</summary>
    public string Description { get; }

    /// <summary>Copy and parse a standalone RGB matrix profile of up to 4 MiB.</summary>
    public static MatrixProfile Load(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length is < 132 or > 4194304 || ReadInt32BigEndian(bytes) != bytes.Length ||
            !bytes.Slice(36, 4).SequenceEqual("acsp"u8)) throw Invalid();
        return new MatrixProfile(bytes.ToArray());
    }

    internal static InvalidDataException Invalid() => new("Invalid or incomplete ICC RGB matrix profile.");

    private MatrixProfile(byte[] data)
    {
        this.data = data;
        if (MajorVersion is not (2 or 4) || !Bytes.Slice(16, 8).SequenceEqual("RGB XYZ "u8) ||
            ReadUInt32BigEndian(Bytes[12..]) is not (0x6D6E7472 or 0x73636E72 or 0x73706163))
            throw new NotSupportedException("Expected an ICC v2/v4 RGB display, input or colour space profile with XYZ PCS.");
        if (Math.Abs(Fixed(Bytes, 68) - .9642) > .001 || Math.Abs(Fixed(Bytes, 72) - 1) > .001 ||
            Math.Abs(Fixed(Bytes, 76) - .8249) > .001) throw Invalid();

        int count = Number(Bytes, 128);
        if (count < 7 || count > 1024 || count > (data.Length - 132) / 12) throw Invalid();
        var tags = new Dictionary<uint, (int Start, int Size)>();
        for (int i = 0; i < count; i++)
        {
            int p = 132 + i * 12;
            uint tag = ReadUInt32BigEndian(Bytes[p..]);
            int start = Number(Bytes, p + 4), size = Number(Bytes, p + 8);
            if ((start & 3) != 0 || start < 132 + 12 * count || size < 8 || size > data.Length - start)
                throw Invalid();
            // The ICC directory may share a whole payload, never a partial one.
            foreach (var other in tags.Values)
                if (start < other.Start + other.Size && other.Start < start + size &&
                    (start != other.Start || size != other.Size)) throw Invalid();
            if (!tags.TryAdd(tag, (start, size))) throw Invalid();
            // A2B, B2A, D2B and B2D transforms can override matrix tags.
            if ((tag >> 8) is 0x413242 or 0x423241 or 0x443242 or 0x423244)
                throw new NotSupportedException("ICC lookup table transforms are unsupported.");
        }

        ReadOnlyMemory<byte> Tag(ReadOnlySpan<byte> name)
        {
            if (!tags.TryGetValue(ReadUInt32BigEndian(name), out var entry)) throw Invalid();
            return data.AsMemory(entry.Start, entry.Size);
        }
        Description = tags.ContainsKey(0x64657363) ? ReadDescription(Tag("desc"u8).Span) : "";
        var white = Xyz(Tag("wtpt"u8).Span);
        if (white.X <= 0 || white.Y <= 0 || white.Z <= 0) throw Invalid();
        var r = Xyz(Tag("rXYZ"u8).Span);
        var g = Xyz(Tag("gXYZ"u8).Span);
        var b = Xyz(Tag("bXYZ"u8).Span);
        // ICC matrix columns are already chromatically adapted to PCS white.
        Matrix = [r.X, g.X, b.X, r.Y, g.Y, b.Y, r.Z, g.Z, b.Z];
        Inverse = Invert(Matrix);
        var red = Tag("rTRC"u8);
        var green = Tag("gTRC"u8);
        var blue = Tag("bTRC"u8);
        Red = new ToneCurve(red);
        Green = green.Span.SequenceEqual(red.Span) ? Red : new ToneCurve(green);
        Blue = blue.Span.SequenceEqual(red.Span) ? Red : blue.Span.SequenceEqual(green.Span) ? Green : new ToneCurve(blue);
    }

    private static string ReadDescription(ReadOnlySpan<byte> tag)
    {
        if (tag.Length < 12) return "";
        int n = Number(tag, 8);
        if (tag.StartsWith("desc"u8) && n > 0 && n <= tag.Length - 12)
        {
            var chars = new char[Math.Min(n - 1, 1024)];
            for (int i = 0; i < chars.Length; i++) chars[i] = (char)tag[12 + i];
            return new string(chars);
        }
        if (tag.StartsWith("mluc"u8) && tag.Length >= 28 && n > 0 && Number(tag, 12) == 12)
        {
            int length = Number(tag, 20), start = Number(tag, 24);
            if (start < 28 || length < 0 || (length & 1) != 0 || length > tag.Length - start) return "";
            var chars = new char[Math.Min(length / 2, 1024)];
            for (int i = 0; i < chars.Length; i++) chars[i] = (char)ReadUInt16BigEndian(tag[(start + i * 2)..]);
            return new string(chars);
        }
        return "";
    }

    private static (double X, double Y, double Z) Xyz(ReadOnlySpan<byte> tag)
    {
        if (tag.Length < 20 || !tag.StartsWith("XYZ "u8)) throw Invalid();
        return (Fixed(tag, 8), Fixed(tag, 12), Fixed(tag, 16));
    }

    private static int Number(ReadOnlySpan<byte> bytes, int p) => ReadInt32BigEndian(bytes[p..]);
    internal static double Fixed(ReadOnlySpan<byte> bytes, int p) => Number(bytes, p) / 65536d;

    private static double[] Invert(double[] m)
    {
        double a = m[0], b = m[1], c = m[2], d = m[3], e = m[4], f = m[5], g = m[6], h = m[7], i = m[8];
        double det = a * (e * i - f * h) - b * (d * i - f * g) + c * (d * h - e * g);
        if (Math.Abs(det) < 1e-10) throw Invalid();
        return [
            (e*i-f*h)/det, (c*h-b*i)/det, (b*f-c*e)/det,
            (f*g-d*i)/det, (a*i-c*g)/det, (c*d-a*f)/det,
            (d*h-e*g)/det, (b*g-a*h)/det, (a*e-b*d)/det
        ];
    }
}
