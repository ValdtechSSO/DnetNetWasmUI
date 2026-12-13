using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Wasm;

namespace Dnet.Image.ColorManagement;

/// <summary>Reusable media-relative RGB conversion for straight-alpha RGBA16 pixels.</summary>
public sealed class RgbTransform16 : IIccTransform16
{
    private readonly IccProfile source, destination;
    private readonly Tables? tables;

    /// <summary>Prepare the matrix and full-resolution channel tables once for a pair of profiles.</summary>
    public RgbTransform16(IccProfile source, IccProfile destination)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(destination);
        this.source = source;
        this.destination = destination;
        if (!source.Bytes.SequenceEqual(destination.Bytes)) tables = new Tables(source, destination);
    }

    /// <summary>Read the source ICC profile. Only an absent profile uses the fallback, which defaults to sRGB.</summary>
    public static RgbTransform16 FromMetadata(ImageMetadata metadata, IccProfile destination, IccProfile? untaggedSource = null) =>
        new(IccProfile.FromMetadata(metadata, untaggedSource), destination);

    /// <inheritdoc/>
    public ReadOnlySpan<byte> DestinationIcc => destination.Bytes;

    /// <summary>Require matching ICC bytes or compatible SDR CICP tags. PQ and HLG require explicit tone mapping.</summary>
    public void ValidateSource(ImageMetadata metadata, byte colorPrimaries, byte transferCharacteristics) =>
        ValidateTags(source.Bytes, metadata, colorPrimaries, transferCharacteristics);

    internal static void ValidateTags(ReadOnlySpan<byte> expected, ImageMetadata metadata, byte colorPrimaries, byte transferCharacteristics)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        if (transferCharacteristics is 16 or 18)
            throw new NotSupportedException("Tone map PQ or HLG before SDR ICC conversion.");
        var embedded = metadata.Icc;
        if (embedded.IsEmpty)
        {
            if (colorPrimaries == 2 && transferCharacteristics == 2) return;
            var declared = (colorPrimaries, transferCharacteristics) switch
            {
                (1, 13) => IccProfile.Srgb,
                (1, 8) => IccProfile.LinearSrgb,
                (12, 13) => IccProfile.DisplayP3,
                (9, 14 or 15) => IccProfile.Rec2020,
                _ => throw new NotSupportedException("Unsupported CICP colour description for ICC conversion.")
            };
            embedded = declared.Bytes;
        }
        if (!embedded.SequenceEqual(expected))
            throw new ArgumentException("Source colour description does not match the transform.", nameof(metadata));
    }

    /// <summary>Return an independent copy with converted RGB and unchanged alpha.</summary>
    public ushort[] Apply(ReadOnlySpan<ushort> rgba)
    {
        var result = rgba.ToArray();
        ApplyInPlace(result);
        return result;
    }

    /// <summary>Clip out-of-gamut channels and convert hidden RGB even at zero alpha.</summary>
    public void ApplyInPlace(Span<ushort> rgba)
    {
        if ((rgba.Length & 3) != 0) throw new ArgumentException("Expected four samples per pixel.", nameof(rgba));
        var t = tables;
        if (t == null) return;
        var m = t.Matrix;
        int p = 0;
#if IMAGE_ICC_SIMD
        if (PackedSimd.IsSupported)
        {
            // Transform two independent pixels per vector. Channel tables and
            // output rounding remain identical to the single-pixel path.
            for (; p <= rgba.Length - 8; p += 8)
            {
                var r = Vector128.Create(t.Red[rgba[p]], t.Red[rgba[p + 4]]);
                var g = Vector128.Create(t.Green[rgba[p + 1]], t.Green[rgba[p + 5]]);
                var b = Vector128.Create(t.Blue[rgba[p + 2]], t.Blue[rgba[p + 6]]);
                var red = Vector128.Create(m[0]) * r + Vector128.Create(m[1]) * g + Vector128.Create(m[2]) * b;
                var green = Vector128.Create(m[3]) * r + Vector128.Create(m[4]) * g + Vector128.Create(m[5]) * b;
                var blue = Vector128.Create(m[6]) * r + Vector128.Create(m[7]) * g + Vector128.Create(m[8]) * b;
                rgba[p] = t.OutRed.Encode(red.GetElement(0));
                rgba[p + 1] = t.OutGreen.Encode(green.GetElement(0));
                rgba[p + 2] = t.OutBlue.Encode(blue.GetElement(0));
                rgba[p + 4] = t.OutRed.Encode(red.GetElement(1));
                rgba[p + 5] = t.OutGreen.Encode(green.GetElement(1));
                rgba[p + 6] = t.OutBlue.Encode(blue.GetElement(1));
            }
        }
#endif
        for (; p < rgba.Length; p += 4)
        {
            double r = t.Red[rgba[p]], g = t.Green[rgba[p + 1]], b = t.Blue[rgba[p + 2]];
            rgba[p] = t.OutRed.Encode(m[0] * r + m[1] * g + m[2] * b);
            rgba[p + 1] = t.OutGreen.Encode(m[3] * r + m[4] * g + m[5] * b);
            rgba[p + 2] = t.OutBlue.Encode(m[6] * r + m[7] * g + m[8] * b);
        }
    }

    private sealed class Tables
    {
        internal readonly double[] Matrix = new double[9];
        internal readonly double[] Red, Green, Blue;
        internal readonly CurveEncoder16 OutRed, OutGreen, OutBlue;

        internal Tables(IccProfile src, IccProfile dst)
        {
            var a = dst.Inverse;
            var b = src.Matrix;
            if (b.AsSpan().SequenceEqual(dst.Matrix)) Matrix[0] = Matrix[4] = Matrix[8] = 1;
            else
                for (int row = 0; row < 9; row += 3)
                    for (int col = 0; col < 3; col++)
                        Matrix[row + col] = a[row] * b[col] + a[row + 1] * b[col + 3] + a[row + 2] * b[col + 6];

            Red = src.Red.Decode16();
            Green = src.Green == src.Red ? Red : src.Green.Decode16();
            Blue = src.Blue == src.Red ? Red : src.Blue == src.Green ? Green : src.Blue.Decode16();
            OutRed = new CurveEncoder16(dst.Red);
            OutGreen = dst.Green == dst.Red ? OutRed : new CurveEncoder16(dst.Green);
            OutBlue = dst.Blue == dst.Red ? OutRed : dst.Blue == dst.Green ? OutGreen : new CurveEncoder16(dst.Blue);
        }
    }
}
