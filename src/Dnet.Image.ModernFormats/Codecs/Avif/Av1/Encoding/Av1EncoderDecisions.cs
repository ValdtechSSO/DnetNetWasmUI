// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Runtime.InteropServices;

namespace Dnet.Image.ModernFormats.Codecs;

[StructLayout(LayoutKind.Auto)]
internal struct Av1EncoderDecisions
{
    public int MaxBlockLevel;

    public int MinBlockLevel;

    public bool RectangularPartitions;

    public bool ExtendedPartitions;

    public bool PartitionPruning;

    public int LumaModeCandidates;

    public int ChromaModeCandidates;

    public bool AngleDeltas;

    public int LumaAngleModes;

    public int ChromaAngleModes;

    public bool FilterIntra;

    public bool ExhaustiveSearch;

    public bool IntraBlockCopy;

    public bool ChromaFromLuma;

    public int TransformTypeCandidates;

    public int TransformSizeDepth;

    public int TransformSearchModes;

    public bool SkippedIntraBlocks;

    public bool LargeSuperblocks;

    public bool LoopRestoration;

    public bool SelfGuidedRestoration;

    public bool BlockCdefStrengths;

    public int FilterSearch;

    public int MotionStep;

    public bool SubpelMotion;

    public int NearMvCandidates;

    public long Lambda;

    public long MotionLambda;

    public int QuantizerRounding;

    public bool OptimizeLevels;

    public bool ThoroughLevelOptimization;

    public readonly long GetCost(long distortion, long rate) => Lambda is 0 ? rate : (distortion << 8) + ((rate * Lambda) >> 10);

    public static Av1EncoderDecisions Create(int effort, bool isLossyStillPicture)
    {
        var decisions = Create(effort);
        if (effort >= 9 && isLossyStillPicture)
        {
            decisions.LoopRestoration = true;
            decisions.SelfGuidedRestoration = true;
            decisions.BlockCdefStrengths = true;
            decisions.LargeSuperblocks = true;
            decisions.SkippedIntraBlocks = true;
            decisions.LumaAngleModes = 2;
            decisions.ChromaAngleModes = 1;
            decisions.TransformSearchModes = 3;
            decisions.ThoroughLevelOptimization = true;
            decisions.PartitionPruning = true;
        }

        return decisions;
    }

    private static Av1EncoderDecisions Create(int effort)
    {
        return effort switch
        {
            <= 0 => new() { LoopRestoration = true, MaxBlockLevel = 2, MinBlockLevel = 2, LumaModeCandidates = 1, ChromaModeCandidates = 1, MotionStep = 4, NearMvCandidates = 1, TransformTypeCandidates = 1 },
            1 => new() { LoopRestoration = true, IntraBlockCopy = true, MaxBlockLevel = 3, MinBlockLevel = 1, LumaModeCandidates = 1, ChromaModeCandidates = 1, MotionStep = 8, NearMvCandidates = 1, TransformTypeCandidates = 1 },
            2 => new() { LoopRestoration = true, IntraBlockCopy = true, MaxBlockLevel = 3, MinBlockLevel = 1, LumaModeCandidates = 2, ChromaModeCandidates = 1, MotionStep = 8, SubpelMotion = true, NearMvCandidates = 1, TransformTypeCandidates = 2 },
            3 => new() { IntraBlockCopy = true, MaxBlockLevel = 4, MinBlockLevel = 1, LumaModeCandidates = 2, ChromaModeCandidates = 2, AngleDeltas = true, MotionStep = 8, SubpelMotion = true, NearMvCandidates = 1, TransformTypeCandidates = 2, ChromaFromLuma = true, TransformSizeDepth = 1, FilterSearch = 1 },
            4 => new() { IntraBlockCopy = true, MaxBlockLevel = 4, MinBlockLevel = 1, LumaModeCandidates = 2, ChromaModeCandidates = 2, AngleDeltas = true, RectangularPartitions = true, MotionStep = 8, SubpelMotion = true, NearMvCandidates = 1, TransformTypeCandidates = 2, ChromaFromLuma = true, TransformSizeDepth = 1, FilterSearch = 1 },
            5 => new() { IntraBlockCopy = true, MaxBlockLevel = 4, MinBlockLevel = 0, LumaModeCandidates = 3, ChromaModeCandidates = 2, AngleDeltas = true, RectangularPartitions = true, FilterIntra = true, MotionStep = 16, SubpelMotion = true, NearMvCandidates = 2, TransformTypeCandidates = 4, ChromaFromLuma = true, TransformSizeDepth = 1, FilterSearch = 1 },
            6 => new() { OptimizeLevels = true, IntraBlockCopy = true, MaxBlockLevel = 4, MinBlockLevel = 0, LumaModeCandidates = 4, ChromaModeCandidates = 3, AngleDeltas = true, RectangularPartitions = true, FilterIntra = true, MotionStep = 16, SubpelMotion = true, NearMvCandidates = 2, TransformTypeCandidates = 4, ChromaFromLuma = true, TransformSizeDepth = 2, FilterSearch = 1 },
            7 => new() { OptimizeLevels = true, IntraBlockCopy = true, MaxBlockLevel = 5, MinBlockLevel = 0, LumaModeCandidates = 6, ChromaModeCandidates = 4, AngleDeltas = true, RectangularPartitions = true, FilterIntra = true, MotionStep = 16, SubpelMotion = true, NearMvCandidates = 3, TransformTypeCandidates = 7, ChromaFromLuma = true, TransformSizeDepth = 2, FilterSearch = 1 },
            8 => new() { OptimizeLevels = true, IntraBlockCopy = true, MaxBlockLevel = 5, MinBlockLevel = 0, LumaModeCandidates = 13, ChromaModeCandidates = 6, AngleDeltas = true, RectangularPartitions = true, FilterIntra = true, MotionStep = 32, SubpelMotion = true, NearMvCandidates = 3, TransformTypeCandidates = 16, ChromaFromLuma = true, TransformSizeDepth = 2, ExhaustiveSearch = true, FilterSearch = 2 },
            _ => new() { OptimizeLevels = true, IntraBlockCopy = true, MaxBlockLevel = 5, MinBlockLevel = 0, LumaModeCandidates = 13, ChromaModeCandidates = 13, AngleDeltas = true, RectangularPartitions = true, FilterIntra = true, MotionStep = 32, SubpelMotion = true, NearMvCandidates = 3, TransformTypeCandidates = 16, ChromaFromLuma = true, TransformSizeDepth = 2, ExhaustiveSearch = true, FilterSearch = 2, ExtendedPartitions = true },
        };
    }
}
