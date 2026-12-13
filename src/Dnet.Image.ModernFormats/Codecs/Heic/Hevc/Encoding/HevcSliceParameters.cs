// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Runtime.InteropServices;

namespace Dnet.Image.ModernFormats.Codecs;

[StructLayout(LayoutKind.Auto)]
internal readonly record struct HevcSliceParameters(int NalUnitType, int SliceType, int PicOrderCnt, int SliceQp)
{
    public bool SliceSaoLuma { get; init; }

    public bool SliceSaoChroma { get; init; }

    public bool SliceTemporalMvpEnabled { get; init; }

    public bool CabacInit { get; init; }

    public int FiveMinusMaxNumMergeCand { get; init; }

    public int SliceCbQpOffset { get; init; }

    public int SliceCrQpOffset { get; init; }

    public bool DeblockingFilterOverride { get; init; }

    public bool SliceDeblockingFilterDisabled { get; init; }

    public int SliceBetaOffsetDiv2 { get; init; }

    public int SliceTcOffsetDiv2 { get; init; }

    public static HevcSliceParameters CreateKeyFrame(int sliceQp) => new(HevcConstants.NalIdrNLp, HevcConstants.SliceI, PicOrderCnt: 0, sliceQp);

    public static HevcSliceParameters CreateInterFrame(int picOrderCnt, int sliceQp) => new(HevcConstants.NalTrailR, HevcConstants.SliceP, picOrderCnt, sliceQp);
}
