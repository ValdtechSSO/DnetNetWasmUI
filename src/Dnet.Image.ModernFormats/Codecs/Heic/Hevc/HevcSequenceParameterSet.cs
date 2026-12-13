// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class HevcSequenceParameterSet
{
    public const int MaxPictureDimension = 65535;

    private readonly int[] _maxDecPicBufferingMinus1 = new int[7];
    private readonly int[] _maxNumReorderPics = new int[7];
    private readonly uint[] _maxLatencyIncreasePlus1 = new uint[7];
    private HevcShortTermRefPicSet[] _shortTermRefPicSets = [];
    private int[] _ltRefPicPocLsbSps = [];
    private bool[] _usedByCurrPicLtSpsFlag = [];

    private HevcSequenceParameterSet()
    {
    }

    public int VideoParameterSetId { get; private set; }

    public int MaxSubLayersMinus1 { get; private set; }

    public bool TemporalIdNestingFlag { get; private set; }

    public HevcProfileTierLevel ProfileTierLevel { get; private set; } = null!;

    public int SeqParameterSetId { get; private set; }

    public int ChromaFormatIdc { get; private set; }

    public int ChromaArrayType => ChromaFormatIdc;

    public int SubWidthC => ChromaFormatIdc is 1 or 2 ? 2 : 1;

    public int SubHeightC => ChromaFormatIdc is 1 ? 2 : 1;

    public int ComponentCount => ChromaFormatIdc is 0 ? 1 : 3;

    public int PicWidthInLumaSamples { get; private set; }

    public int PicHeightInLumaSamples { get; private set; }

    public bool ConformanceWindowFlag { get; private set; }

    public int ConfWinLeftOffset { get; private set; }

    public int ConfWinRightOffset { get; private set; }

    public int ConfWinTopOffset { get; private set; }

    public int ConfWinBottomOffset { get; private set; }

    public int OutputLeft => SubWidthC * ConfWinLeftOffset;

    public int OutputTop => SubHeightC * ConfWinTopOffset;

    public int OutputWidth => PicWidthInLumaSamples - (SubWidthC * (ConfWinLeftOffset + ConfWinRightOffset));

    public int OutputHeight => PicHeightInLumaSamples - (SubHeightC * (ConfWinTopOffset + ConfWinBottomOffset));

    public int BitDepth { get; private set; }

    public int QpBdOffset => 6 * (BitDepth - 8);

    public int Log2MaxPicOrderCntLsb { get; private set; }

    public ReadOnlySpan<int> MaxDecPicBufferingMinus1 => _maxDecPicBufferingMinus1;

    public ReadOnlySpan<int> MaxNumReorderPics => _maxNumReorderPics;

    public ReadOnlySpan<uint> MaxLatencyIncreasePlus1 => _maxLatencyIncreasePlus1;

    public int MinCbLog2SizeY { get; private set; }

    public int CtbLog2SizeY { get; private set; }

    public int CtbSizeY => 1 << CtbLog2SizeY;

    public int MinTbLog2SizeY { get; private set; }

    public int MaxTbLog2SizeY { get; private set; }

    public int MaxTransformHierarchyDepthInter { get; private set; }

    public int MaxTransformHierarchyDepthIntra { get; private set; }

    public bool ScalingListEnabledFlag { get; private set; }

    public HevcScalingList? ScalingList { get; private set; }

    public bool AmpEnabledFlag { get; private set; }

    public bool SampleAdaptiveOffsetEnabledFlag { get; private set; }

    public bool PcmEnabledFlag { get; private set; }

    public int PcmBitDepthY { get; private set; }

    public int PcmBitDepthC { get; private set; }

    public int Log2MinIpcmCbSizeY { get; private set; }

    public int Log2MaxIpcmCbSizeY { get; private set; }

    public bool PcmLoopFilterDisabledFlag { get; private set; }

    public ReadOnlySpan<HevcShortTermRefPicSet> ShortTermRefPicSets => _shortTermRefPicSets;

    public bool LongTermRefPicsPresentFlag { get; private set; }

    public ReadOnlySpan<int> LtRefPicPocLsbSps => _ltRefPicPocLsbSps;

    public ReadOnlySpan<bool> UsedByCurrPicLtSpsFlag => _usedByCurrPicLtSpsFlag;

    public bool SpsTemporalMvpEnabledFlag { get; private set; }

    public bool StrongIntraSmoothingEnabledFlag { get; private set; }

    public HevcVui? Vui { get; private set; }

    // sps_range_extension( )
    public bool TransformSkipRotationEnabledFlag { get; private set; }

    public bool TransformSkipContextEnabledFlag { get; private set; }

    public bool ImplicitRdpcmEnabledFlag { get; private set; }

    public bool ExplicitRdpcmEnabledFlag { get; private set; }

    public bool IntraSmoothingDisabledFlag { get; private set; }

    public bool HighPrecisionOffsetsEnabledFlag { get; private set; }

    public bool PersistentRiceAdaptationEnabledFlag { get; private set; }

    public int PicWidthInCtbsY { get; private set; }

    public int PicHeightInCtbsY { get; private set; }

    public int PicSizeInCtbsY => PicWidthInCtbsY * PicHeightInCtbsY;

    public int HighestTid => MaxSubLayersMinus1;

    public static HevcSequenceParameterSet Parse(AllocationScope scope, ReadOnlySpan<byte> nalUnit)
    {
        var header = HevcNalUnitHeader.Read(nalUnit);
        if (header.NalUnitType is not HevcConstants.NalSps)
            throw HevcErrors.Invalid("a NAL unit is not a sequence parameter set.");

        using var buffer = new HevcRbspBuffer(scope);
        return ParseRbsp(buffer.Load(nalUnit[HevcNalUnitHeader.Length..]));
    }

    public static bool TryReadBitDepths(ReadOnlySpan<byte> nalUnit, out int luma, out int chroma)
    {
        luma = chroma = 0;
        if (nalUnit.Length <= HevcNalUnitHeader.Length || HevcNalUnitHeader.Read(nalUnit).NalUnitType is not HevcConstants.NalSps)
            return false;

        // The fields before the bit depths take less than 256 bytes (a profile_tier_level of 7 sub-layers is 98 bytes)
        Span<byte> rbsp = stackalloc byte[256];
        var length = 0;
        var zeros = 0;
        foreach (var value in nalUnit[HevcNalUnitHeader.Length..])
        {
            if (length == rbsp.Length)
                break;

            if (zeros >= 2 && value is 3)
            {
                zeros = 0;
                continue;
            }

            zeros = value is 0 ? zeros + 1 : 0;
            rbsp[length++] = value;
        }

        try
        {
            var reader = new HevcBitReader(rbsp[..length]);
            reader.Skip(4);
            var maxSubLayersMinus1 = (int)reader.ReadBits(3);
            if (maxSubLayersMinus1 > 6)
                return false;

            reader.Skip(1);
            _ = HevcProfileTierLevel.Parse(ref reader, profilePresentFlag: true, maxSubLayersMinus1);
            _ = reader.ReadUE(HevcConstants.MaxSpsCount - 1, "sps_seq_parameter_set_id");
            if (reader.ReadUE(3, "chroma_format_idc") is 3)
            {
                reader.Skip(1);
            }

            _ = reader.ReadUE();
            _ = reader.ReadUE();
            if (reader.ReadFlag())
            {
                for (var i = 0; i < 4; i++)
                {
                    _ = reader.ReadUE();
                }
            }

            luma = reader.ReadUE(8, "bit_depth_luma_minus8") + 8;
            chroma = reader.ReadUE(8, "bit_depth_chroma_minus8") + 8;
            return true;
        }
        catch (ImageException)
        {
            return false;
        }
    }

    public static HevcSequenceParameterSet ParseRbsp(ReadOnlySpan<byte> rbsp)
    {
        var reader = new HevcBitReader(rbsp);
        var sps = new HevcSequenceParameterSet();
        sps.VideoParameterSetId = (int)reader.ReadBits(4);
        sps.MaxSubLayersMinus1 = (int)reader.ReadBits(3);
        if (sps.MaxSubLayersMinus1 > 6)
            throw HevcErrors.Invalid("sps_max_sub_layers_minus1 is out of range.");

        sps.TemporalIdNestingFlag = reader.ReadFlag();
        sps.ProfileTierLevel = HevcProfileTierLevel.Parse(ref reader, profilePresentFlag: true, sps.MaxSubLayersMinus1);
        sps.SeqParameterSetId = reader.ReadUE(HevcConstants.MaxSpsCount - 1, "sps_seq_parameter_set_id");
        sps.ChromaFormatIdc = reader.ReadUE(3, "chroma_format_idc");
        if (sps.ChromaFormatIdc is 3 && reader.ReadFlag())
            throw HevcErrors.Unsupported("separate colour planes");

        var width = reader.ReadUE();
        var height = reader.ReadUE();
        if (width is 0 || height is 0)
            throw HevcErrors.Invalid("the size of the pictures is zero.");

        if (width > MaxPictureDimension || height > MaxPictureDimension)
            throw HevcErrors.Unsupported("pictures of more than 65535 samples in a dimension");

        sps.PicWidthInLumaSamples = (int)width;
        sps.PicHeightInLumaSamples = (int)height;
        sps.ConformanceWindowFlag = reader.ReadFlag();
        if (sps.ConformanceWindowFlag)
        {
            sps.ConfWinLeftOffset = reader.ReadUE(MaxPictureDimension, "conf_win_left_offset");
            sps.ConfWinRightOffset = reader.ReadUE(MaxPictureDimension, "conf_win_right_offset");
            sps.ConfWinTopOffset = reader.ReadUE(MaxPictureDimension, "conf_win_top_offset");
            sps.ConfWinBottomOffset = reader.ReadUE(MaxPictureDimension, "conf_win_bottom_offset");

            // Clause 7.4.3.2.1: the window has at least one sample
            if (sps.OutputWidth <= 0 || sps.OutputHeight <= 0)
                throw HevcErrors.Invalid("the conformance cropping window is empty.");
        }

        // Clause 7.4.3.2.1: 8 to 16 bits (HevcConstants.MaxBitDepth)
        var bitDepthLumaMinus8 = reader.ReadUE(HevcConstants.MaxBitDepth - 8, "bit_depth_luma_minus8");
        var bitDepthChromaMinus8 = reader.ReadUE(HevcConstants.MaxBitDepth - 8, "bit_depth_chroma_minus8");

        if (sps.ChromaFormatIdc is not 0 && bitDepthLumaMinus8 != bitDepthChromaMinus8)
            throw HevcErrors.Unsupported("luma and chroma samples of different bit depths");

        sps.BitDepth = bitDepthLumaMinus8 + 8;
        sps.Log2MaxPicOrderCntLsb = reader.ReadUE(12, "log2_max_pic_order_cnt_lsb_minus4") + 4;
        var subLayerOrderingInfoPresentFlag = reader.ReadFlag();
        for (var i = subLayerOrderingInfoPresentFlag ? 0 : sps.MaxSubLayersMinus1; i <= sps.MaxSubLayersMinus1; i++)
        {
            sps._maxDecPicBufferingMinus1[i] = reader.ReadUE(HevcConstants.MaxDpbSize - 1, "sps_max_dec_pic_buffering_minus1");
            sps._maxNumReorderPics[i] = reader.ReadUE(sps._maxDecPicBufferingMinus1[i], "sps_max_num_reorder_pics");
            sps._maxLatencyIncreasePlus1[i] = reader.ReadUE();
        }

        if (!subLayerOrderingInfoPresentFlag)
        {
            // The values of the highest sub-layer apply to every sub-layer
            for (var i = 0; i < sps.MaxSubLayersMinus1; i++)
            {
                sps._maxDecPicBufferingMinus1[i] = sps._maxDecPicBufferingMinus1[sps.MaxSubLayersMinus1];
                sps._maxNumReorderPics[i] = sps._maxNumReorderPics[sps.MaxSubLayersMinus1];
                sps._maxLatencyIncreasePlus1[i] = sps._maxLatencyIncreasePlus1[sps.MaxSubLayersMinus1];
            }
        }

        // Equations 7-10 to 7-22
        sps.MinCbLog2SizeY = reader.ReadUE(3, "log2_min_luma_coding_block_size_minus3") + 3;
        sps.CtbLog2SizeY = sps.MinCbLog2SizeY + reader.ReadUE(3, "log2_diff_max_min_luma_coding_block_size");

        // Annex A: every profile limits the coding tree blocks to 16x16, 32x32 and 64x64 samples
        if (sps.CtbLog2SizeY is < 4 or > 6)
            throw HevcErrors.Unsupported("coding tree blocks of " + (1 << sps.CtbLog2SizeY).ToString(System.Globalization.CultureInfo.InvariantCulture) + " samples");

        var minCbSizeY = 1 << sps.MinCbLog2SizeY;
        if (sps.PicWidthInLumaSamples % minCbSizeY is not 0 || sps.PicHeightInLumaSamples % minCbSizeY is not 0)
            throw HevcErrors.Invalid("the size of the pictures is not a multiple of the minimum coding block size.");

        sps.MinTbLog2SizeY = reader.ReadUE(3, "log2_min_luma_transform_block_size_minus2") + 2;
        if (sps.MinTbLog2SizeY >= sps.MinCbLog2SizeY)
            throw HevcErrors.Invalid("the minimum transform block size is not less than the minimum coding block size.");

        sps.MaxTbLog2SizeY = sps.MinTbLog2SizeY + reader.ReadUE(3, "log2_diff_max_min_luma_transform_block_size");
        if (sps.MaxTbLog2SizeY > Math.Min(sps.CtbLog2SizeY, 5))
            throw HevcErrors.Invalid("the maximum transform block size is out of range.");

        sps.MaxTransformHierarchyDepthInter = reader.ReadUE(sps.CtbLog2SizeY - sps.MinTbLog2SizeY, "max_transform_hierarchy_depth_inter");
        sps.MaxTransformHierarchyDepthIntra = reader.ReadUE(sps.CtbLog2SizeY - sps.MinTbLog2SizeY, "max_transform_hierarchy_depth_intra");
        sps.ScalingListEnabledFlag = reader.ReadFlag();
        if (sps.ScalingListEnabledFlag && reader.ReadFlag())
        {
            sps.ScalingList = HevcScalingList.Parse(ref reader);
        }

        sps.AmpEnabledFlag = reader.ReadFlag();
        sps.SampleAdaptiveOffsetEnabledFlag = reader.ReadFlag();
        sps.PcmEnabledFlag = reader.ReadFlag();
        if (sps.PcmEnabledFlag)
        {
            sps.PcmBitDepthY = (int)reader.ReadBits(4) + 1;
            sps.PcmBitDepthC = (int)reader.ReadBits(4) + 1;
            if (sps.PcmBitDepthY > sps.BitDepth || sps.PcmBitDepthC > sps.BitDepth)
                throw HevcErrors.Invalid("the bit depth of the PCM samples is larger than the bit depth of the samples.");

            sps.Log2MinIpcmCbSizeY = reader.ReadUE(2, "log2_min_pcm_luma_coding_block_size_minus3") + 3;
            if (sps.Log2MinIpcmCbSizeY < Math.Min(sps.MinCbLog2SizeY, 5) || sps.Log2MinIpcmCbSizeY > Math.Min(sps.CtbLog2SizeY, 5))
                throw HevcErrors.Invalid("the minimum PCM coding block size is out of range.");

            sps.Log2MaxIpcmCbSizeY = sps.Log2MinIpcmCbSizeY + reader.ReadUE(2, "log2_diff_max_min_pcm_luma_coding_block_size");
            if (sps.Log2MaxIpcmCbSizeY > Math.Min(sps.CtbLog2SizeY, 5))
                throw HevcErrors.Invalid("the maximum PCM coding block size is out of range.");

            sps.PcmLoopFilterDisabledFlag = reader.ReadFlag();
        }

        var numShortTermRefPicSets = reader.ReadUE(HevcConstants.MaxShortTermRefPicSets, "num_short_term_ref_pic_sets");
        sps._shortTermRefPicSets = new HevcShortTermRefPicSet[numShortTermRefPicSets];
        for (var i = 0; i < numShortTermRefPicSets; i++)
        {
            sps._shortTermRefPicSets[i] = HevcShortTermRefPicSet.Parse(ref reader, i, numShortTermRefPicSets, sps._shortTermRefPicSets.AsSpan(0, i), sps._maxDecPicBufferingMinus1[sps.MaxSubLayersMinus1]);
        }

        sps.LongTermRefPicsPresentFlag = reader.ReadFlag();
        if (sps.LongTermRefPicsPresentFlag)
        {
            var numLongTermRefPicsSps = reader.ReadUE(HevcConstants.MaxLongTermRefPicsSps, "num_long_term_ref_pics_sps");
            sps._ltRefPicPocLsbSps = new int[numLongTermRefPicsSps];
            sps._usedByCurrPicLtSpsFlag = new bool[numLongTermRefPicsSps];
            for (var i = 0; i < numLongTermRefPicsSps; i++)
            {
                sps._ltRefPicPocLsbSps[i] = (int)reader.ReadBits(sps.Log2MaxPicOrderCntLsb);
                sps._usedByCurrPicLtSpsFlag[i] = reader.ReadFlag();
            }
        }

        sps.SpsTemporalMvpEnabledFlag = reader.ReadFlag();
        sps.StrongIntraSmoothingEnabledFlag = reader.ReadFlag();
        if (reader.ReadFlag())
        {
            sps.Vui = HevcVui.Parse(ref reader, sps.MaxSubLayersMinus1);
        }

        var spsRangeExtensionFlag = false;
        var spsExtension4Bits = 0u;
        if (reader.ReadFlag())
        {
            spsRangeExtensionFlag = reader.ReadFlag();
            if (reader.ReadFlag())
                throw HevcErrors.Unsupported("multilayer extension");

            if (reader.ReadFlag())
                throw HevcErrors.Unsupported("3D extension");

            if (reader.ReadFlag())
                throw HevcErrors.Unsupported("screen content coding extension");

            spsExtension4Bits = reader.ReadBits(4);
        }

        if (spsRangeExtensionFlag)
        {
            // Clause 7.3.2.2.2 "Sequence parameter set range extension syntax"
            sps.TransformSkipRotationEnabledFlag = reader.ReadFlag();
            sps.TransformSkipContextEnabledFlag = reader.ReadFlag();
            sps.ImplicitRdpcmEnabledFlag = reader.ReadFlag();
            sps.ExplicitRdpcmEnabledFlag = reader.ReadFlag();
            if (reader.ReadFlag())
                throw HevcErrors.Unsupported("extended precision processing");

            sps.IntraSmoothingDisabledFlag = reader.ReadFlag();
            sps.HighPrecisionOffsetsEnabledFlag = reader.ReadFlag();
            sps.PersistentRiceAdaptationEnabledFlag = reader.ReadFlag();
            if (reader.ReadFlag())
                throw HevcErrors.Unsupported("CABAC bypass alignment");
        }

        // sps_extension_data_flag: the data of the extensions that this version of the specification does not define
        if (spsExtension4Bits is not 0)
        {
            reader.SkipExtensionData();
        }

        reader.ReadRbspTrailingBits();

        // Equations 7-15 to 7-17
        var ctbSizeY = 1 << sps.CtbLog2SizeY;
        sps.PicWidthInCtbsY = (sps.PicWidthInLumaSamples + ctbSizeY - 1) >> sps.CtbLog2SizeY;
        sps.PicHeightInCtbsY = (sps.PicHeightInLumaSamples + ctbSizeY - 1) >> sps.CtbLog2SizeY;
        return sps;
    }
}
