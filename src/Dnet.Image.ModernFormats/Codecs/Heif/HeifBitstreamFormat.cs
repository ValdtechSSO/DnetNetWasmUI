// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal readonly record struct HeifBitstreamFormat(
    int BitDepth,
    bool IsMonochrome,
    int SubsamplingX,
    int SubsamplingY,
    int ChromaSamplePosition,
    int MatrixCoefficients,
    bool FullRange,
    bool ColorDescriptionPresent,
    int ColorPrimaries,
    int TransferCharacteristics)
{
    public bool IsRangeSignaled { get; init; } = true;

    public int PlaneCount => IsMonochrome ? 1 : 3;

    public bool HasSampleFormat(int bitDepth, bool isMonochrome, int subsamplingX, int subsamplingY)
        => BitDepth == bitDepth && IsMonochrome == isMonochrome && SubsamplingX == subsamplingX && SubsamplingY == subsamplingY;
}
