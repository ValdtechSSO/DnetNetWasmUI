// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Runtime.InteropServices;

namespace Dnet.Image.ModernFormats.Codecs;

[StructLayout(LayoutKind.Auto)]
internal readonly record struct HevcSequenceParameters(
    int Width,
    int Height,
    int BitDepth,
    int ChromaFormatIdc,
    int ColourPrimaries,
    int TransferCharacteristics,
    int MatrixCoeffs,
    bool FullRange,
    int ChromaSampleLocType,
    bool StillPicture,
    bool IntraOnly,
    HevcCodingTools Tools,
    int MinCbLog2SizeY,
    int CtbLog2SizeY,
    int MinTbLog2SizeY,
    int MaxTbLog2SizeY,
    int MaxTransformHierarchyDepthInter,
    int MaxTransformHierarchyDepthIntra)
{
    public const int Log2MaxPicOrderCntLsb = 8;

    public const int MaxNumReorderPics = 0;

    // Bits of general_progressive_source_flag to general_inbld_flag, the first one being the bit 47 (clause 7.3.3)
    private const int ProgressiveSourceBit = 47;
    private const int NonPackedConstraintBit = 45;
    private const int FrameOnlyConstraintBit = 44;
    private const int Max12BitConstraintBit = 43;
    private const int Max10BitConstraintBit = 42;
    private const int Max8BitConstraintBit = 41;
    private const int Max422ChromaConstraintBit = 40;
    private const int Max420ChromaConstraintBit = 39;
    private const int MaxMonochromeConstraintBit = 38;
    private const int IntraConstraintBit = 37;
    private const int OnePictureOnlyConstraintBit = 36;
    private const int LowerBitRateConstraintBit = 35;

    public int PcmBitDepth { get; init; }

    public int SubWidthC => ChromaFormatIdc is 1 or 2 ? 2 : 1;

    public int SubHeightC => ChromaFormatIdc is 1 ? 2 : 1;

    public int PicWidthInLumaSamples => ((Width + (1 << MinCbLog2SizeY) - 1) >> MinCbLog2SizeY) << MinCbLog2SizeY;

    public int PicHeightInLumaSamples => ((Height + (1 << MinCbLog2SizeY) - 1) >> MinCbLog2SizeY) << MinCbLog2SizeY;

    public int ConfWinRightOffset => (PicWidthInLumaSamples - Width) / SubWidthC;

    public int ConfWinBottomOffset => (PicHeightInLumaSamples - Height) / SubHeightC;

    public bool ConformanceWindowFlag => ConfWinRightOffset is not 0 || ConfWinBottomOffset is not 0;

    public int OutputWidth => PicWidthInLumaSamples - (SubWidthC * ConfWinRightOffset);

    public int OutputHeight => PicHeightInLumaSamples - (SubHeightC * ConfWinBottomOffset);

    public int EffectivePcmBitDepth => PcmBitDepth is 0 ? BitDepth : PcmBitDepth;

    public int Log2MinIpcmCbSizeY => Math.Min(MinCbLog2SizeY, 5);

    public int Log2MaxIpcmCbSizeY => Math.Min(CtbLog2SizeY, 5);

    public int MaxDecPicBufferingMinus1 => StillPicture || IntraOnly ? 0 : 1;

    public int NumShortTermRefPicSets => StillPicture || IntraOnly ? 0 : 1;

    public bool HasRangeExtension => (Tools & (HevcCodingTools.ExtendedTools & ~HevcCodingTools.LargeTransformSkipBlocks)) is not HevcCodingTools.None;

    public HevcProfile Profile
    {
        get
        {
            // The still picture profiles hold one picture; the intra profiles hold intra random access point pictures
            // only, output in decoding order (clause A.3.5), which is what a sequence of key frames is
            var intra = StillPicture || IntraOnly;
            if ((Tools & HevcCodingTools.ExtendedTools) is HevcCodingTools.None)
            {
                switch (ChromaFormatIdc)
                {
                    case 0:
                        // Table A.1: the Monochrome profiles have chroma_format_idc equal to 0. They have no intra or
                        // still picture variant
                        return BitDepth switch
                        {
                            8 => HevcProfile.Monochrome,
                            10 => HevcProfile.Monochrome10,
                            _ => HevcProfile.Monochrome12,
                        };

                    case 1:
                        // Clauses A.3.2 to A.3.4: the profiles of the first version hold 4:2:0 samples of 8 bits (Main,
                        // Main Still Picture) and of at most 10 bits (Main 10, Main 10 Still Picture)
                        return BitDepth switch
                        {
                            8 => StillPicture ? HevcProfile.MainStillPicture : HevcProfile.Main,
                            10 => StillPicture ? HevcProfile.Main10StillPicture : HevcProfile.Main10,
                            _ => intra ? HevcProfile.Main12Intra : HevcProfile.Main12,
                        };

                    case 2:
                        // Table A.1: no 4:2:2 profile is limited to 8 bits
                        return BitDepth is 12
                            ? (intra ? HevcProfile.Main42212Intra : HevcProfile.Main42212)
                            : (intra ? HevcProfile.Main42210Intra : HevcProfile.Main42210);
                }
            }

            // Table A.1: the 4:4:4 profiles do not constrain chroma_format_idc, and they are the only ones that do not
            // require the flags of the range extensions to be 0. Only the 8-bit one has a still picture variant
            return BitDepth switch
            {
                8 => StillPicture ? HevcProfile.Main444StillPicture : intra ? HevcProfile.Main444Intra : HevcProfile.Main444,
                10 => intra ? HevcProfile.Main44410Intra : HevcProfile.Main44410,
                _ => intra ? HevcProfile.Main44412Intra : HevcProfile.Main44412,
            };
        }
    }

    public int GeneralProfileIdc => Profile switch
    {
        HevcProfile.Main => 1,
        HevcProfile.Main10 or HevcProfile.Main10StillPicture => 2,
        HevcProfile.MainStillPicture => 3,
        _ => 4,
    };

    public uint GeneralProfileCompatibilityFlags => Profile switch
    {
        // Clause A.3.2, note: a bitstream of the Main profile is one of the Main 10 profile
        HevcProfile.Main => CompatibilityFlag(1) | CompatibilityFlag(2),
        HevcProfile.Main10 or HevcProfile.Main10StillPicture => CompatibilityFlag(2),

        // Clause A.3.4, note: a bitstream of the Main Still Picture profile is one of the Main and Main 10 profiles
        HevcProfile.MainStillPicture => CompatibilityFlag(1) | CompatibilityFlag(2) | CompatibilityFlag(3),
        _ => CompatibilityFlag(4),
    };

    public ulong GeneralConstraintIndicatorFlags
    {
        get
        {
            var source = Bit(ProgressiveSourceBit) | Bit(NonPackedConstraintBit) | Bit(FrameOnlyConstraintBit);
            return source | Profile switch
            {
                HevcProfile.Main or HevcProfile.Main10 or HevcProfile.MainStillPicture => 0,
                HevcProfile.Main10StillPicture => Bit(OnePictureOnlyConstraintBit),

                // Table A.2: max 12, 10 and 8 bits, max 4:2:2, 4:2:0 and monochrome, intra, one picture only
                HevcProfile.Monochrome => RangeExtensionFlags(true, true, true, true, true, true, intra: false, onePictureOnly: false),
                HevcProfile.Monochrome10 => RangeExtensionFlags(true, true, false, true, true, true, intra: false, onePictureOnly: false),
                HevcProfile.Monochrome12 => RangeExtensionFlags(true, false, false, true, true, true, intra: false, onePictureOnly: false),
                HevcProfile.Main12 => RangeExtensionFlags(true, false, false, true, true, false, intra: false, onePictureOnly: false),
                HevcProfile.Main42210 => RangeExtensionFlags(true, true, false, true, false, false, intra: false, onePictureOnly: false),
                HevcProfile.Main42212 => RangeExtensionFlags(true, false, false, true, false, false, intra: false, onePictureOnly: false),
                HevcProfile.Main444 => RangeExtensionFlags(true, true, true, false, false, false, intra: false, onePictureOnly: false),
                HevcProfile.Main44410 => RangeExtensionFlags(true, true, false, false, false, false, intra: false, onePictureOnly: false),
                HevcProfile.Main44412 => RangeExtensionFlags(true, false, false, false, false, false, intra: false, onePictureOnly: false),
                HevcProfile.Main12Intra => RangeExtensionFlags(true, false, false, true, true, false, intra: true, onePictureOnly: false),
                HevcProfile.Main42210Intra => RangeExtensionFlags(true, true, false, true, false, false, intra: true, onePictureOnly: false),
                HevcProfile.Main42212Intra => RangeExtensionFlags(true, false, false, true, false, false, intra: true, onePictureOnly: false),
                HevcProfile.Main444Intra => RangeExtensionFlags(true, true, true, false, false, false, intra: true, onePictureOnly: false),
                HevcProfile.Main44410Intra => RangeExtensionFlags(true, true, false, false, false, false, intra: true, onePictureOnly: false),
                HevcProfile.Main44412Intra => RangeExtensionFlags(true, false, false, false, false, false, intra: true, onePictureOnly: false),
                _ => RangeExtensionFlags(true, true, true, false, false, false, intra: true, onePictureOnly: true),
            };
        }
    }

    public long MaxPictureLength { get; init; }

    public int GeneralLevelIdc => HevcLevels.GetLevel(Profile, PicWidthInLumaSamples, PicHeightInLumaSamples, MaxPictureLength).LevelIdc;

    public bool GeneralTierFlag => HevcLevels.GetLevel(Profile, PicWidthInLumaSamples, PicHeightInLumaSamples, MaxPictureLength).TierFlag;

    public bool IsValid
    {
        get
        {
            if (Width <= 0 || Height <= 0 || BitDepth is not (8 or 10 or 12) || ChromaFormatIdc is < 0 or > 3 || ChromaSampleLocType is < 0 or > 5)
                return false;

            // Annex A: every profile limits the coding tree blocks to 16, 32 and 64 samples; clause 7.4.3.2.1 for the others
            if (CtbLog2SizeY is < 4 or > 6 || MinCbLog2SizeY < 3 || MinCbLog2SizeY > CtbLog2SizeY)
                return false;

            if (MinTbLog2SizeY < 2 || MinTbLog2SizeY >= MinCbLog2SizeY || MaxTbLog2SizeY < MinTbLog2SizeY || MaxTbLog2SizeY > Math.Min(CtbLog2SizeY, 5))
                return false;

            var maxDepth = CtbLog2SizeY - MinTbLog2SizeY;
            if (MaxTransformHierarchyDepthInter < 0 || MaxTransformHierarchyDepthInter > maxDepth || MaxTransformHierarchyDepthIntra < 0 || MaxTransformHierarchyDepthIntra > maxDepth)
                return false;

            if (PicWidthInLumaSamples > HevcSequenceParameterSet.MaxPictureDimension || PicHeightInLumaSamples > HevcSequenceParameterSet.MaxPictureDimension)
                return false;

            // Clause A.4.1, item d
            if (HevcLevels.RequiresLargeCodingTreeBlocks(GeneralLevelIdc) && CtbLog2SizeY < 5)
                return false;

            // A minimum coding block of 64 samples leaves no size for a PCM coding unit, which has at most 32 samples
            if ((Tools & HevcCodingTools.Pcm) is not HevcCodingTools.None && (MinCbLog2SizeY > 5 || EffectivePcmBitDepth < 1 || EffectivePcmBitDepth > BitDepth))
                return false;

            return !StillPicture || IntraOnly;
        }
    }

    public static HevcSequenceParameters Create(in HevcEncoderSettings settings, HevcCodingTools tools = HevcCodingTools.None)
    {
        return new HevcSequenceParameters(
            settings.Width,
            settings.Height,
            settings.BitDepth,
            settings.ChromaFormatIdc,
            settings.ColourPrimaries,
            settings.TransferCharacteristics,
            settings.MatrixCoeffs,
            settings.FullRange,
            settings.ChromaSampleLocType,
            settings.StillPicture,
            IntraOnly: settings.StillPicture || settings.KeyFrameInterval is 1,
            tools,
            MinCbLog2SizeY: 3,
            CtbLog2SizeY: 5,
            MinTbLog2SizeY: 2,
            MaxTbLog2SizeY: 5,
            MaxTransformHierarchyDepthInter: 3,
            MaxTransformHierarchyDepthIntra: 3);
    }

    private static uint CompatibilityFlag(int profileIdc) => 1u << (31 - profileIdc);

    private static ulong Bit(int position) => 1UL << position;

    private static ulong RangeExtensionFlags(bool max12Bit, bool max10Bit, bool max8Bit, bool max422Chroma, bool max420Chroma, bool maxMonochrome, bool intra, bool onePictureOnly)
    {
        return (max12Bit ? Bit(Max12BitConstraintBit) : 0)
            | (max10Bit ? Bit(Max10BitConstraintBit) : 0)
            | (max8Bit ? Bit(Max8BitConstraintBit) : 0)
            | (max422Chroma ? Bit(Max422ChromaConstraintBit) : 0)
            | (max420Chroma ? Bit(Max420ChromaConstraintBit) : 0)
            | (maxMonochrome ? Bit(MaxMonochromeConstraintBit) : 0)
            | (intra ? Bit(IntraConstraintBit) : 0)
            | (onePictureOnly ? Bit(OnePictureOnlyConstraintBit) : 0)
            | Bit(LowerBitRateConstraintBit);
    }
}
