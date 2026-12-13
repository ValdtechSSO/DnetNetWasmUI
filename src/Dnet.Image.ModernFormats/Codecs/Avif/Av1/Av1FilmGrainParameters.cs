// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class Av1FilmGrainParameters
{
    public const int MaxLumaPoints = 14;
    public const int MaxChromaPoints = 10;

    public int GrainSeed { get; set; }

    public int NumYPoints { get; init; }

    public byte[] PointYValue { get; init; } = [];

    public byte[] PointYScaling { get; init; } = [];

    public bool ChromaScalingFromLuma { get; init; }

    public int NumCbPoints { get; init; }

    public byte[] PointCbValue { get; init; } = [];

    public byte[] PointCbScaling { get; init; } = [];

    public int NumCrPoints { get; init; }

    public byte[] PointCrValue { get; init; } = [];

    public byte[] PointCrScaling { get; init; } = [];

    public int GrainScaling { get; init; }

    public int ArCoeffLag { get; init; }

    public sbyte[] ArCoeffsY { get; init; } = [];

    public sbyte[] ArCoeffsCb { get; init; } = [];

    public sbyte[] ArCoeffsCr { get; init; } = [];

    public int ArCoeffShift { get; init; }

    public int GrainScaleShift { get; init; }

    public int CbMult { get; init; }

    public int CbLumaMult { get; init; }

    public int CbOffset { get; init; }

    public int CrMult { get; init; }

    public int CrLumaMult { get; init; }

    public int CrOffset { get; init; }

    public bool OverlapFlag { get; init; }

    public bool ClipToRestrictedRange { get; init; }

    public Av1FilmGrainParameters WithSeed(int grainSeed)
    {
        var clone = (Av1FilmGrainParameters)MemberwiseClone();
        clone.GrainSeed = grainSeed;
        return clone;
    }
}
