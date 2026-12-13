// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class JpegXlFrameSettings
{
    private static readonly int[] SinglePass = [0];

    public static JpegXlFrameSettings Lossless { get; } = new() { IsModular = true };

    public bool IsModular { get; init; }

    public ulong Flags { get; init; }

    public bool IsYCbCr { get; init; }

    public (int First, int Second, int Third) ChromaSubsampling { get; init; }

    public int XqmScale { get; init; } = 3;

    public int BqmScale { get; init; } = 2;

    public int[] PassShifts { get; init; } = SinglePass;

    public int[] PassDownsampleShifts { get; init; } = [];

    public int[] PassDownsampleLastPasses { get; init; } = [];

    public int EpfIterations { get; init; }

    public float? EpfFirstPassSigmaScale { get; init; }
}
