// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

[Flags]
internal enum HevcCodingTools
{
    None = 0,

    ScalingLists = 1 << 0,

    AsymmetricMotionPartitions = 1 << 1,

    SampleAdaptiveOffset = 1 << 2,

    Pcm = 1 << 3,

    TemporalMvp = 1 << 4,

    StrongIntraSmoothing = 1 << 5,

    TransformSkipRotation = 1 << 6,

    TransformSkipContext = 1 << 7,

    ImplicitRdpcm = 1 << 8,

    ExplicitRdpcm = 1 << 9,

    IntraSmoothingDisabled = 1 << 10,

    PersistentRiceAdaptation = 1 << 11,

    LargeTransformSkipBlocks = 1 << 12,

    ExtendedTools = TransformSkipRotation | TransformSkipContext | ImplicitRdpcm | ExplicitRdpcm | IntraSmoothingDisabled | PersistentRiceAdaptation | LargeTransformSkipBlocks,
}
