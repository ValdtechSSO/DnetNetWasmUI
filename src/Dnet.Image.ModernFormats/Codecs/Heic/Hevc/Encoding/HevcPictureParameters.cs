// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Runtime.InteropServices;

namespace Dnet.Image.ModernFormats.Codecs;

[StructLayout(LayoutKind.Auto)]
internal readonly record struct HevcPictureParameters(int InitQp)
{
    public int PicParameterSetId { get; init; }

    public bool SignDataHidingEnabled { get; init; }

    public bool CabacInitPresent { get; init; }

    public bool ConstrainedIntraPred { get; init; }

    public bool TransformSkipEnabled { get; init; }

    public int Log2MaxTransformSkipBlockSizeMinus2 { get; init; }

    public bool CuQpDeltaEnabled { get; init; }

    public int DiffCuQpDeltaDepth { get; init; }

    public int CbQpOffset { get; init; }

    public int CrQpOffset { get; init; }

    public bool SliceChromaQpOffsetsPresent { get; init; }

    public bool TransquantBypassEnabled { get; init; }

    public bool EntropyCodingSyncEnabled { get; init; }

    public bool DeblockingFilterOverrideEnabled { get; init; }

    public bool DeblockingFilterDisabled { get; init; }

    public int BetaOffsetDiv2 { get; init; }

    public int TcOffsetDiv2 { get; init; }

    public bool CrossComponentPredictionEnabled { get; init; }

    public int Log2SaoOffsetScaleLuma { get; init; }

    public int Log2SaoOffsetScaleChroma { get; init; }

    public bool DeblockingFilterControlPresent => DeblockingFilterOverrideEnabled || DeblockingFilterDisabled || BetaOffsetDiv2 is not 0 || TcOffsetDiv2 is not 0;

    public bool HasRangeExtension => Log2MaxTransformSkipBlockSizeMinus2 is not 0 || CrossComponentPredictionEnabled || Log2SaoOffsetScaleLuma is not 0 || Log2SaoOffsetScaleChroma is not 0;
}
