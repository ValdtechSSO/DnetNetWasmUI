// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class JpegXlTransformData
{
    private JpegXlTransformData()
    {
    }

    public static JpegXlTransformData Default { get; } = new();

    public float[] OpsinInverseMatrix { get; private init; } =
    [
        11.031566901960783f, -9.866943921568629f, -0.16462299647058826f,
        -3.254147380392157f, 4.418770392156863f, -0.16462299647058826f,
        -3.6588512862745097f, 2.7129230470588235f, 1.9459282392156863f,
    ];

    public float[] OpsinBias { get; private init; } = [-0.0037930732552754493f, -0.0037930732552754493f, -0.0037930732552754493f];

    public float[] QuantBias { get; private init; } = [1.0f - 0.05465007330715401f, 1.0f - 0.07005449891748593f, 1.0f - 0.049935103337343655f];

    public float QuantBiasNumerator { get; private init; } = 0.145f;

    public float[]? Upsampling2Weights { get; private init; }

    public float[]? Upsampling4Weights { get; private init; }

    public float[]? Upsampling8Weights { get; private init; }

    public static JpegXlTransformData Read(JpegXlBitReader reader, bool xybEncoded)
    {
        if (reader.ReadBool())
            return Default;

        var defaults = Default;
        var matrix = defaults.OpsinInverseMatrix;
        var opsinBias = defaults.OpsinBias;
        var quantBias = defaults.QuantBias;
        var quantBiasNumerator = defaults.QuantBiasNumerator;
        if (xybEncoded && !reader.ReadBool())
        {
            matrix = ReadArray(reader, 9);
            opsinBias = ReadArray(reader, 3);
            quantBias = ReadArray(reader, 3);
            quantBiasNumerator = reader.ReadF16();
        }

        var mask = reader.ReadBits(3);
        return new JpegXlTransformData
        {
            OpsinInverseMatrix = matrix,
            OpsinBias = opsinBias,
            QuantBias = quantBias,
            QuantBiasNumerator = quantBiasNumerator,
            Upsampling2Weights = (mask & 1) != 0 ? ReadArray(reader, 15) : null,
            Upsampling4Weights = (mask & 2) != 0 ? ReadArray(reader, 55) : null,
            Upsampling8Weights = (mask & 4) != 0 ? ReadArray(reader, 210) : null,
        };
    }

    private static float[] ReadArray(JpegXlBitReader reader, int count)
    {
        var values = new float[count];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = reader.ReadF16();
        }

        return values;
    }
}
