using Dnet.Image.ModernFormats.Codecs;

namespace Dnet.Image.ModernFormats;

public sealed partial class ImageDocument16
{
    /// <summary>Render a PQ or HLG preview in sRGB with a global Reinhard curve. Keeps timing and alpha and omits the original metadata.</summary>
    /// <param name="referenceWhiteNits">Luminance mapped to half the output's linear range.</param>
    /// <param name="hlgPeakNits">Display peak used for HLG with a fixed system gamma of 1.2.</param>
    public ImageDocument ToneMapToSrgb(double referenceWhiteNits = 203, double hlgPeakNits = 1000)
    {
        if (!IsHdr || !Metadata.Icc.IsEmpty)
            throw new NotSupportedException("Tone mapping requires PQ or HLG with CICP primaries and no embedded ICC profile.");
        if (!double.IsFinite(referenceWhiteNits) || referenceWhiteNits <= 0)
            throw new ArgumentOutOfRangeException(nameof(referenceWhiteNits));
        if (!double.IsFinite(hlgPeakNits) || hlgPeakNits <= 0)
            throw new ArgumentOutOfRangeException(nameof(hlgPeakNits));

        Span<double> xyz = stackalloc double[9];
        Span<double> rgb = stackalloc double[9];
        GetMatrices(Cicp!.ColorPrimaries, xyz, rgb);
        byte transfer = Cicp.TransferCharacteristics;
        var curve = CicpTransfer.GetDecode16(transfer);
        var result = new ImageFrame[FrameCount];
        for (int i = 0; i < result.Length; i++)
        {
            var frame = frames[i];
            var src = frame.Pixels;
            var bytes = new byte[src.Length];
            for (int p = 0; p < src.Length; p += 4)
            {
                double r = curve[src[p]], g = curve[src[p + 1]], b = curve[src[p + 2]];
                double y = Math.Max(0, xyz[3] * r + xyz[4] * g + xyz[5] * b);
                // PQ decodes to a fraction of 10,000 nits. HLG is relative to scene light.
                double scale = transfer == CicpTransfer.Pq ? 10000 : hlgPeakNits * Math.Pow(y, 0.2);
                double gain = scale / (referenceWhiteNits + scale * y);
                for (int c = 0; c < 3; c++)
                {
                    int j = 3 * c;
                    double linear = (rgb[j] * r + rgb[j + 1] * g + rgb[j + 2] * b) * gain;
                    bytes[p + c] = (byte)(SrgbTransfer.Encode(Math.Clamp(linear, 0, 1)) * 255 + 0.5);
                }
                bytes[p + 3] = (byte)((src[p + 3] + 128) / 257);
            }
            result[i] = new ImageFrame(RgbaImage.TakeOwnership(bytes, Width, Height), frame.Numerator, frame.Denominator);
        }
        return new ImageDocument(result, PlayCount);
    }

    internal static void GetMatrices(byte primaries, Span<double> xyz, Span<double> rgb)
    {
        Span<double> points = stackalloc double[6];
        Span<double> target = stackalloc double[9];
        Span<double> inverse = stackalloc double[9];
        if (!CicpPrimaries.TryGet(primaries, points, out double x, out double y)
            || !ChromaticityMath.TryGetRgbToXyz(points, x, y, xyz)
            || !CicpPrimaries.TryGet(CicpPrimaries.Bt709, points, out double tx, out double ty)
            || !ChromaticityMath.TryGetRgbToXyz(points, tx, ty, target)
            || !ChromaticityMath.TryInvert(target, inverse))
            throw new NotSupportedException("Unsupported CICP primaries.");

        if (x == tx && y == ty)
        {
            ChromaticityMath.Multiply(inverse, xyz, rgb);
            return;
        }
        Span<double> adaptation = stackalloc double[9];
        Span<double> adapted = stackalloc double[9];
        if (!ChromaticityMath.TryGetBradfordAdaptation(x, y, [tx / ty, 1, (1 - tx - ty) / ty], adaptation))
            throw new NotSupportedException("Unsupported source white point.");
        ChromaticityMath.Multiply(adaptation, xyz, adapted);
        ChromaticityMath.Multiply(inverse, adapted, rgb);
    }
}
