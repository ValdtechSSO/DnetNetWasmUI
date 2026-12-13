// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class HevcVui
{
    public const int ExtendedSar = 255;

    private HevcVui()
    {
    }

    public int AspectRatioIdc { get; private init; }

    public int SarWidth { get; private init; }

    public int SarHeight { get; private init; }

    public bool VideoSignalTypePresentFlag { get; private init; }

    public int VideoFormat { get; private init; } = 5;

    public bool VideoFullRangeFlag { get; private init; }

    public bool ColourDescriptionPresentFlag { get; private init; }

    public int ColourPrimaries { get; private init; } = 2;

    public int TransferCharacteristics { get; private init; } = 2;

    public int MatrixCoeffs { get; private init; } = 2;

    public bool ChromaLocInfoPresentFlag { get; private init; }

    public int ChromaSampleLocTypeTopField { get; private init; }

    public int ChromaSampleLocTypeBottomField { get; private init; }

    public bool NeutralChromaIndicationFlag { get; private init; }

    public bool FieldSeqFlag { get; private init; }

    public bool FrameFieldInfoPresentFlag { get; private init; }

    public bool DefaultDisplayWindowFlag { get; private init; }

    public int DefDispWinLeftOffset { get; private init; }

    public int DefDispWinRightOffset { get; private init; }

    public int DefDispWinTopOffset { get; private init; }

    public int DefDispWinBottomOffset { get; private init; }

    public bool TimingInfoPresentFlag { get; private init; }

    public uint NumUnitsInTick { get; private init; }

    public uint TimeScale { get; private init; }

    public static HevcVui Parse(ref HevcBitReader reader, int maxSubLayersMinus1)
    {
        var aspectRatioIdc = 0;
        var sarWidth = 0;
        var sarHeight = 0;
        if (reader.ReadFlag())
        {
            aspectRatioIdc = (int)reader.ReadBits(8);
            if (aspectRatioIdc is ExtendedSar)
            {
                sarWidth = (int)reader.ReadBits(16);
                sarHeight = (int)reader.ReadBits(16);
            }
        }

        // overscan_info_present_flag, overscan_appropriate_flag
        if (reader.ReadFlag())
        {
            reader.Skip(1);
        }

        var videoSignalTypePresentFlag = reader.ReadFlag();
        var videoFormat = 5;
        var videoFullRangeFlag = false;
        var colourDescriptionPresentFlag = false;
        var colourPrimaries = 2;
        var transferCharacteristics = 2;
        var matrixCoeffs = 2;
        if (videoSignalTypePresentFlag)
        {
            videoFormat = (int)reader.ReadBits(3);
            videoFullRangeFlag = reader.ReadFlag();
            colourDescriptionPresentFlag = reader.ReadFlag();
            if (colourDescriptionPresentFlag)
            {
                colourPrimaries = (int)reader.ReadBits(8);
                transferCharacteristics = (int)reader.ReadBits(8);
                matrixCoeffs = (int)reader.ReadBits(8);
            }
        }

        var chromaLocInfoPresentFlag = reader.ReadFlag();
        var chromaSampleLocTypeTopField = 0;
        var chromaSampleLocTypeBottomField = 0;
        if (chromaLocInfoPresentFlag)
        {
            chromaSampleLocTypeTopField = reader.ReadUE(5, "chroma_sample_loc_type_top_field");
            chromaSampleLocTypeBottomField = reader.ReadUE(5, "chroma_sample_loc_type_bottom_field");
        }

        var neutralChromaIndicationFlag = reader.ReadFlag();
        var fieldSeqFlag = reader.ReadFlag();
        var frameFieldInfoPresentFlag = reader.ReadFlag();
        var defaultDisplayWindowFlag = reader.ReadFlag();
        var left = 0;
        var right = 0;
        var top = 0;
        var bottom = 0;
        if (defaultDisplayWindowFlag)
        {
            left = reader.ReadUE(ushort.MaxValue, "def_disp_win_left_offset");
            right = reader.ReadUE(ushort.MaxValue, "def_disp_win_right_offset");
            top = reader.ReadUE(ushort.MaxValue, "def_disp_win_top_offset");
            bottom = reader.ReadUE(ushort.MaxValue, "def_disp_win_bottom_offset");
        }

        var timingInfoPresentFlag = reader.ReadFlag();
        uint numUnitsInTick = 0;
        uint timeScale = 0;
        if (timingInfoPresentFlag)
        {
            numUnitsInTick = reader.ReadBits(32);
            timeScale = reader.ReadBits(32);

            // vui_poc_proportional_to_timing_flag, vui_num_ticks_poc_diff_one_minus1
            if (reader.ReadFlag())
            {
                reader.ReadUE();
            }

            // vui_hrd_parameters_present_flag
            if (reader.ReadFlag())
            {
                HevcHrdParameters.Skip(ref reader, commonInfPresentFlag: true, maxSubLayersMinus1);
            }
        }

        // bitstream_restriction_flag
        if (reader.ReadFlag())
        {
            // tiles_fixed_structure_flag, motion_vectors_over_pic_boundaries_flag, restricted_ref_pic_lists_flag
            reader.Skip(3);
            reader.ReadUE(4095, "min_spatial_segmentation_idc");
            reader.ReadUE(16, "max_bytes_per_pic_denom");
            reader.ReadUE(16, "max_bits_per_min_cu_denom");
            reader.ReadUE(15, "log2_max_mv_length_horizontal");
            reader.ReadUE(15, "log2_max_mv_length_vertical");
        }

        return new HevcVui
        {
            AspectRatioIdc = aspectRatioIdc,
            SarWidth = sarWidth,
            SarHeight = sarHeight,
            VideoSignalTypePresentFlag = videoSignalTypePresentFlag,
            VideoFormat = videoFormat,
            VideoFullRangeFlag = videoFullRangeFlag,
            ColourDescriptionPresentFlag = colourDescriptionPresentFlag,
            ColourPrimaries = colourPrimaries,
            TransferCharacteristics = transferCharacteristics,
            MatrixCoeffs = matrixCoeffs,
            ChromaLocInfoPresentFlag = chromaLocInfoPresentFlag,
            ChromaSampleLocTypeTopField = chromaSampleLocTypeTopField,
            ChromaSampleLocTypeBottomField = chromaSampleLocTypeBottomField,
            NeutralChromaIndicationFlag = neutralChromaIndicationFlag,
            FieldSeqFlag = fieldSeqFlag,
            FrameFieldInfoPresentFlag = frameFieldInfoPresentFlag,
            DefaultDisplayWindowFlag = defaultDisplayWindowFlag,
            DefDispWinLeftOffset = left,
            DefDispWinRightOffset = right,
            DefDispWinTopOffset = top,
            DefDispWinBottomOffset = bottom,
            TimingInfoPresentFlag = timingInfoPresentFlag,
            NumUnitsInTick = numUnitsInTick,
            TimeScale = timeScale,
        };
    }
}
