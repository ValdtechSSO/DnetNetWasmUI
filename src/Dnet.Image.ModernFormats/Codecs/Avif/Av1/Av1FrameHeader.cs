// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Runtime.CompilerServices;

namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class Av1FrameHeader
{
    public bool ShowExistingFrame { get; set; }

    public int FrameToShowMapIdx { get; set; }

    public int FrameType { get; set; }

    public bool FrameIsIntra { get; set; }

    public bool ShowFrame { get; set; }

    public bool ShowableFrame { get; set; }

    public bool ErrorResilientMode { get; set; }

    public bool DisableCdfUpdate { get; set; }

    public bool AllowScreenContentTools { get; set; }

    public bool ForceIntegerMv { get; set; }

    public int CurrentFrameId { get; set; }

    public bool FrameSizeOverrideFlag { get; set; }

    public int OrderHint { get; set; }

    public int PrimaryRefFrame { get; set; }

    public int RefreshFrameFlags { get; set; }

    public bool AllowIntrabc { get; set; }

    public bool AllowHighPrecisionMv { get; set; }

    public bool UseRefFrameMvs { get; set; }

    public InlineArray8<sbyte> RefFrameIdx;

    public InlineArray8<int> OrderHints;

    public InlineArray8<bool> RefFrameSignBias;

    public int FrameWidth { get; set; }

    public int FrameHeight { get; set; }

    public int UpscaledWidth { get; set; }

    public int RenderWidth { get; set; }

    public int RenderHeight { get; set; }

    public bool UseSuperres { get; set; }

    public int SuperresDenom { get; set; }

    public int MiCols { get; set; }

    public int MiRows { get; set; }

    public int InterpolationFilter { get; set; }

    public bool IsMotionModeSwitchable { get; set; }

    public bool DisableFrameEndUpdateCdf { get; set; }

    public int TileCols { get; set; }

    public int TileRows { get; set; }

    public int TileColsLog2 { get; set; }

    public int TileRowsLog2 { get; set; }

    public int[] MiColStarts { get; set; } = [];

    public int[] MiRowStarts { get; set; } = [];

    public int ContextUpdateTileId { get; set; }

    public int TileSizeBytes { get; set; }

    public int BaseQIdx { get; set; }

    public int DeltaQYDc { get; set; }

    public int DeltaQUDc { get; set; }

    public int DeltaQUAc { get; set; }

    public int DeltaQVDc { get; set; }

    public int DeltaQVAc { get; set; }

    public bool UsingQmatrix { get; set; }

    public int QmY { get; set; }

    public int QmU { get; set; }

    public int QmV { get; set; }

    public bool SegmentationEnabled { get; set; }

    public bool SegmentationUpdateMap { get; set; }

    public bool SegmentationTemporalUpdate { get; set; }

    public bool SegmentationUpdateData { get; set; }

    public Av1SegmentationFeatures Segmentation;

    public bool SegIdPreSkip { get; set; }

    public int LastActiveSegId { get; set; }

    public bool DeltaQPresent { get; set; }

    public int DeltaQRes { get; set; }

    public bool DeltaLfPresent { get; set; }

    public int DeltaLfRes { get; set; }

    public bool DeltaLfMulti { get; set; }

    public bool CodedLossless { get; set; }

    public bool AllLossless { get; set; }

    public InlineArray8<bool> LosslessArray;

    public InlineArray4<byte> LoopFilterLevel;

    public int LoopFilterSharpness { get; set; }

    public bool LoopFilterDeltaEnabled { get; set; }

    public bool LoopFilterDeltaUpdate { get; set; }

    public Av1LoopFilterDeltas LoopFilterDeltas;

    public int CdefDamping { get; set; }

    public int CdefBits { get; set; }

    public InlineArray8<byte> CdefYPriStrength;

    public InlineArray8<byte> CdefYSecStrength;

    public InlineArray8<byte> CdefUvPriStrength;

    public InlineArray8<byte> CdefUvSecStrength;

    public InlineArray3<byte> FrameRestorationType;

    public bool UsesLr { get; set; }

    public InlineArray3<int> LoopRestorationSize;

    public int TxMode { get; set; }

    public bool ReferenceSelect { get; set; }

    public bool SkipModePresent { get; set; }

    public InlineArray2<byte> SkipModeFrame;

    public bool AllowWarpedMotion { get; set; }

    public bool ReducedTxSet { get; set; }

    public Av1GlobalMotion GlobalMotion;

    public Av1FilmGrainParameters? FilmGrain { get; set; }

    public int TemporalId { get; set; }

    public int SpatialId { get; set; }

    public int TileCount => TileCols * TileRows;

    public bool IsSegmentationFeatureActive(int segmentId, int feature) => SegmentationEnabled && Segmentation.IsEnabled(segmentId, feature);

    public int GetQIndex(int segmentId, int currentQIndex)
    {
        var useDelta = currentQIndex >= 0 && DeltaQPresent;
        if (IsSegmentationFeatureActive(segmentId, Av1Constants.SegLvlAltQ))
        {
            var data = Segmentation.GetData(segmentId, Av1Constants.SegLvlAltQ);
            return Math.Clamp((useDelta ? currentQIndex : BaseQIdx) + data, 0, 255);
        }

        return useDelta ? currentQIndex : BaseQIdx;
    }
}
