// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Runtime.InteropServices;

namespace Dnet.Image.ModernFormats.Codecs;

[StructLayout(LayoutKind.Auto)]
internal readonly record struct Av1SequenceParameters(
    int Width,
    int Height,
    int BitDepth,
    bool Monochrome,
    int SubsamplingX,
    int SubsamplingY,
    int ColorPrimaries,
    int TransferCharacteristics,
    int MatrixCoefficients,
    bool FullRange,
    int ChromaSamplePosition,
    bool StillPicture,
    bool Use128x128Superblock,
    bool EnableCdef,
    bool EnableRestoration,
    int LevelIndex)
{
    public const int OrderHintBits = 7;

    public int Profile
    {
        get
        {
            if (BitDepth is 12)
                return 2;

            if (Monochrome)
                return 0;

            if (SubsamplingX is 0)
                return 1;

            return SubsamplingY is 1 ? 0 : 2;
        }
    }
}
