// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal static class Av1FilterSearch
{
    private static ReadOnlySpan<byte> LoopFilterLevels => [1, 2, 3, 4, 6, 8, 10, 12, 16, 20, 24, 32, 40, 48, 63];

    private static ReadOnlySpan<byte> FastLoopFilterLevels => [2, 4, 8, 16, 32];

    private static ReadOnlySpan<byte> CdefPrimaryStrengths => [1, 2, 3, 4, 6, 8, 10, 12, 15];

    private static ReadOnlySpan<byte> FastCdefPrimaryStrengths => [2, 4, 8, 12];

    private static ReadOnlySpan<byte> CdefSecondaryStrengths => [1, 2, 4];

    private static ReadOnlySpan<byte> FastCdefSecondaryStrengths => [2];

    private enum Stage
    {
        LoopFilter,
        CdefPrimary,
        CdefSecondary,
    }

    public static void Run(AllocationScope scope, Av1PostFilter postFilter, Av1FrameBuffer frame, Av1FrameState state, Av1EncoderWorkspace workspace, Av1FrameHeader syntax, in Av1EncoderDecisions decisions, CancellationToken cancellationToken)
    {
        var thoroughness = decisions.FilterSearch;
        var header = frame.Header;
        var search = new Search(scope, postFilter, frame, state, workspace, thoroughness >= 2, cancellationToken);
        Span<long> best = stackalloc long[3];
        Span<int> value = stackalloc int[3];

        // The loop filter: one level for both directions of the luma plane, and one for each chroma plane
        Save(frame, workspace);
        MeasureError(frame, workspace, best);
        value.Clear();
        search.Run(Stage.LoopFilter, thoroughness is 0 ? FastLoopFilterLevels : LoopFilterLevels, best, value);

        // The chroma levels are only coded when the luma plane is filtered
        if (value[0] is 0)
            value.Clear();

        header.LoopFilterLevel[0] = header.LoopFilterLevel[1] = (byte)value[0];
        header.LoopFilterLevel[2] = (byte)value[1];
        header.LoopFilterLevel[3] = (byte)value[2];
        for (var i = 0; i < 4; i++)
        {
            syntax.LoopFilterLevel[i] = header.LoopFilterLevel[i];
        }

        postFilter.Apply(scope, frame, state, Av1InLoopFilters.Deblock, cancellationToken);

        // The loop restoration reads rows of the frame as it is now, around the boundaries of its stripes
        if (header.UsesLr)
            postFilter.SaveRestorationBoundaries(scope, frame);

        if (!frame.Sequence.EnableCdef)
            return;

        // CDEF: one pair of strengths for the luma plane and one for the chroma planes, for the whole frame unless each 64x64
        // block chooses its own. The primary strengths first, then the secondary strengths that go with them. Every candidate filters the same deblocked
        // frame, so the directions of the blocks are found once
        Save(frame, workspace);
        postFilter.BeginCdefSearch(scope, frame);
        try
        {
            if (decisions.BlockCdefStrengths && !header.AllowIntrabc)
            {
                Av1CdefSearch.Run(scope, postFilter, frame, state, workspace, decisions, cancellationToken);
                syntax.CdefDamping = header.CdefDamping;
                syntax.CdefBits = header.CdefBits;
                for (var i = 0; i < (1 << header.CdefBits); i++)
                {
                    syntax.CdefYPriStrength[i] = header.CdefYPriStrength[i];
                    syntax.CdefYSecStrength[i] = header.CdefYSecStrength[i];
                    syntax.CdefUvPriStrength[i] = header.CdefUvPriStrength[i];
                    syntax.CdefUvSecStrength[i] = header.CdefUvSecStrength[i];
                }
            }
            else
            {
                SearchCdef(search, frame, workspace, syntax, thoroughness, best, value);
            }

            if (header.CdefBits is not 0 || header.CdefYPriStrength[0] is not 0 || header.CdefYSecStrength[0] is not 0 || header.CdefUvPriStrength[0] is not 0 || header.CdefUvSecStrength[0] is not 0)
                postFilter.Apply(scope, frame, state, Av1InLoopFilters.Cdef, cancellationToken);
        }
        finally
        {
            postFilter.EndCdefSearch();
        }
    }

    private static void SearchCdef(Search search, Av1FrameBuffer frame, Av1EncoderWorkspace workspace, Av1FrameHeader syntax, int thoroughness, Span<long> best, Span<int> value)
    {
        var header = frame.Header;
        MeasureError(frame, workspace, best);
        best[1] += best[2];
        header.CdefBits = 0;
        header.CdefYPriStrength[0] = header.CdefUvPriStrength[0] = 0;
        header.CdefYSecStrength[0] = header.CdefUvSecStrength[0] = 0;
        value.Clear();
        search.Run(Stage.CdefPrimary, thoroughness is 0 ? FastCdefPrimaryStrengths : CdefPrimaryStrengths, best, value);
        var lumaPrimary = value[0];
        var chromaPrimary = value[1];
        header.CdefYPriStrength[0] = (byte)lumaPrimary;
        header.CdefUvPriStrength[0] = (byte)chromaPrimary;
        value.Clear();
        search.Run(Stage.CdefSecondary, thoroughness is 0 ? FastCdefSecondaryStrengths : CdefSecondaryStrengths, best, value);
        var lumaSecondary = value[0];
        var chromaSecondary = value[1];
        header.CdefYSecStrength[0] = (byte)lumaSecondary;
        header.CdefUvSecStrength[0] = (byte)chromaSecondary;
        syntax.CdefDamping = header.CdefDamping;
        syntax.CdefBits = 0;
        syntax.CdefYPriStrength[0] = header.CdefYPriStrength[0];
        syntax.CdefYSecStrength[0] = header.CdefYSecStrength[0];
        syntax.CdefUvPriStrength[0] = header.CdefUvPriStrength[0];
        syntax.CdefUvSecStrength[0] = header.CdefUvSecStrength[0];
    }

    // The search of the value of a parameter. A pass of the filter gives the error of a value for every plane: the search
    // follows the error of the luma plane, and the chroma planes take the best of the values that were evaluated
    private readonly struct Search(AllocationScope scope, Av1PostFilter postFilter, Av1FrameBuffer frame, Av1FrameState state, Av1EncoderWorkspace workspace, bool exhaustive, CancellationToken cancellationToken)
    {
        // The largest number of values of a parameter
        private const int MaxValues = 16;

        public void Run(Stage stage, ReadOnlySpan<byte> values, Span<long> best, Span<int> chosen)
        {
            Span<long> errors = stackalloc long[MaxValues];
            Span<bool> evaluated = stackalloc bool[MaxValues];
            if (exhaustive || values.Length <= 2)
            {
                for (var i = 0; i < values.Length; i++)
                {
                    Evaluate(stage, values, i, errors, evaluated, best, chosen);
                }

                return;
            }

            // From the middle value, towards the neighbor with the smallest error: first by a quarter of the values, then
            // by half as many, and by one value until no neighbor is better
            var center = values.Length / 2;
            Evaluate(stage, values, center, errors, evaluated, best, chosen);
            for (var step = Math.Max(1, (values.Length + 1) / 4); step >= 1; step /= 2)
            {
                bool moved;
                do
                {
                    moved = false;
                    var low = Math.Max(0, center - step);
                    var high = Math.Min(values.Length - 1, center + step);
                    Evaluate(stage, values, low, errors, evaluated, best, chosen);
                    Evaluate(stage, values, high, errors, evaluated, best, chosen);
                    var next = errors[low] < errors[center] ? low : center;
                    if (errors[high] < errors[next])
                        next = high;

                    if (next != center)
                    {
                        center = next;
                        moved = true;
                    }
                }
                while (moved && step is 1);
            }
        }

        private void Evaluate(Stage stage, ReadOnlySpan<byte> values, int index, Span<long> errors, Span<bool> evaluated, Span<long> best, Span<int> chosen)
        {
            if (evaluated[index])
                return;

            cancellationToken.ThrowIfCancellationRequested();
            var header = frame.Header;
            var value = values[index];
            switch (stage)
            {
                case Stage.LoopFilter:
                    header.LoopFilterLevel[0] = header.LoopFilterLevel[1] = header.LoopFilterLevel[2] = header.LoopFilterLevel[3] = value;
                    break;
                case Stage.CdefPrimary:
                    header.CdefYPriStrength[0] = header.CdefUvPriStrength[0] = value;
                    break;
                default:
                    header.CdefYSecStrength[0] = header.CdefUvSecStrength[0] = value;
                    break;
            }

            Span<long> error = stackalloc long[3];
            postFilter.Apply(scope, frame, state, stage is Stage.LoopFilter ? Av1InLoopFilters.Deblock : Av1InLoopFilters.Cdef, cancellationToken);
            MeasureError(frame, workspace, error);
            Restore(frame, workspace);
            if (stage is not Stage.LoopFilter)
            {
                // The strengths of the chroma planes are the same
                error[1] += error[2];
                error[2] = long.MaxValue;
            }

            evaluated[index] = true;
            errors[index] = error[0];
            for (var group = 0; group < frame.PlaneCount; group++)
            {
                if (error[group] < best[group])
                {
                    best[group] = error[group];
                    chosen[group] = value;
                }
            }
        }
    }

    private static void Save(Av1FrameBuffer frame, Av1EncoderWorkspace workspace)
    {
        for (var plane = 0; plane < frame.PlaneCount; plane++)
        {
            frame.GetPlane(plane).Samples.CopyTo(workspace.GetSavedPlane(plane).Samples);
        }
    }

    internal static void Restore(Av1FrameBuffer frame, Av1EncoderWorkspace workspace)
    {
        for (var plane = 0; plane < frame.PlaneCount; plane++)
        {
            workspace.GetSavedPlane(plane).Samples.CopyTo(frame.GetPlane(plane).Samples);
        }
    }

    // The squared error of the samples of each plane that are part of the frame
    private static void MeasureError(Av1FrameBuffer frame, Av1EncoderWorkspace workspace, Span<long> error)
    {
        error.Clear();
        for (var plane = 0; plane < frame.PlaneCount; plane++)
        {
            var reconstructed = frame.GetPlane(plane);
            var source = workspace.GetSource(plane);
            long sum = 0;
            for (var y = 0; y < reconstructed.Height; y++)
            {
                sum += Av1EncoderKernels.SumOfSquaredDifferences(source.GetRow(y), reconstructed.GetRow(y));
            }

            error[plane] = sum;
        }
    }
}
