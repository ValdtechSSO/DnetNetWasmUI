// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class Av1PostFilter : IDisposable
{
    private const int BoundaryRows = 4;

    private static readonly AsyncLocal<bool> TestIgnoreMinimumSizeValue = new();

    private Av1PooledArray<ushort>? _rows;
    private Av1PooledArray<ushort>? _boundaries;
    private Av1PooledArray<int>? _scratch;
    private Av1PooledArray<int>? _cdefDirections;

    internal static bool TestIgnoreMinimumSize
    {
        get => TestIgnoreMinimumSizeValue.Value;
        set => TestIgnoreMinimumSizeValue.Value = value;
    }

    public void Apply(AllocationScope scope, Av1FrameBuffer frame, Av1FrameState state, Av1InLoopFilters filters, CancellationToken cancellationToken, bool boundariesSaved = false, int maxDegreeOfParallelism = 1)
    {
        var header = frame.Header;
        var sequence = frame.Sequence;
        var workers = TestIgnoreMinimumSize
            ? Math.Clamp((frame.DecodedMiRows + 3) / 4, 1, maxDegreeOfParallelism)
            : RowBands.GetWorkerCount(new Size(header.UpscaledWidth, frame.DecodedHeight), maxDegreeOfParallelism);
        if (filters.HasFlag(Av1InLoopFilters.Deblock) && (header.LoopFilterLevel[0] is not 0 || header.LoopFilterLevel[1] is not 0))
            Av1LoopFilter.Apply(frame, state, workers, cancellationToken);

        var useCdef = filters.HasFlag(Av1InLoopFilters.Cdef) && !header.CodedLossless && !header.AllowIntrabc && sequence.EnableCdef;
        var useRestoration = filters.HasFlag(Av1InLoopFilters.Restoration) && header.UsesLr;
        if (!useCdef && !header.UseSuperres && !useRestoration)
            return;

        EnsureRows(scope, frame);
        if (useRestoration && !boundariesSaved)
            SaveBoundaries(scope, frame);

        if (useRestoration)
            _scratch ??= Av1PooledArray<int>.Rent(scope, Av1LoopRestoration.ScratchLength, clear: false);

        // The saved rows do not depend on the stages that modify the frame: they are upscaled first
        if (header.UseSuperres && useRestoration)
            UpscaleBoundaries(frame, cancellationToken);

        if (workers is 1)
        {
            if (useCdef)
                Av1Cdef.Apply(frame, state, _rows!.Span, cancellationToken, _cdefDirections is null ? default : _cdefDirections.Span);

            if (header.UseSuperres)
                Upscale(frame, _rows!.Span, 0, 1, cancellationToken);

            if (useRestoration)
                Restore(frame, state, _rows!.Span, _scratch!.Span, 0, 1, cancellationToken);
        }
        else
        {
            ApplyParallel(scope, frame, state, useCdef, useRestoration, workers, cancellationToken);
        }
    }

    internal static int GetBandRow(int miRows, int band, int workers) => Math.Min(miRows, 4 * RowBands.GetBandStart((miRows + 3) / 4, band, workers));

    // CDEF, the upscaling and the loop restoration by several workers. The first worker uses the rows and the scratch of the
    // filter, the other ones rent their own
    private void ApplyParallel(AllocationScope scope, Av1FrameBuffer frame, Av1FrameState state, bool useCdef, bool useRestoration, int workers, CancellationToken cancellationToken)
    {
        var header = frame.Header;
        var rows = new Av1PooledArray<ushort>?[workers];
        var scratch = new Av1PooledArray<int>?[workers];
        Av1PooledArray<ushort>? edges = null;
        try
        {
            rows[0] = _rows;
            scratch[0] = _scratch;
            for (var i = 1; i < workers; i++)
            {
                rows[i] = Av1PooledArray<ushort>.Rent(scope, _rows!.Length, clear: false);
                if (useRestoration)
                    scratch[i] = Av1PooledArray<int>.Rent(scope, Av1LoopRestoration.ScratchLength, clear: false);
            }

            if (useCdef)
            {
                // The unfiltered rows around the edges of the bands, which the bands on both sides read
                var edgeLength = Av1Cdef.GetBandEdgeLength(frame);
                var edgeBuffer = Av1PooledArray<ushort>.Rent(scope, (long)(workers - 1) * edgeLength, clear: false);
                edges = edgeBuffer;
                for (var band = 1; band < workers; band++)
                {
                    Av1Cdef.SaveBandEdge(frame, GetBandRow(frame.DecodedMiRows, band, workers), edgeBuffer.Span.Slice((band - 1) * edgeLength, edgeLength));
                }

                var directions = _cdefDirections;
                RowBands.RunParallel(workers, band =>
                {
                    var edgeSpan = edgeBuffer.Span;
                    var above = band is 0 ? default : edgeSpan.Slice((band - 1) * edgeLength, edgeLength);
                    var below = band == workers - 1 ? default : edgeSpan.Slice(band * edgeLength, edgeLength);
                    Av1Cdef.ApplyRows(frame, state, rows[band]!.Span, above, below, GetBandRow(frame.DecodedMiRows, band, workers), GetBandRow(frame.DecodedMiRows, band + 1, workers), cancellationToken, directions is null ? default : directions.Span);
                });
            }

            if (header.UseSuperres)
                RowBands.RunParallel(workers, band => Upscale(frame, rows[band]!.Span, band, workers, cancellationToken));

            if (useRestoration)
                RowBands.RunParallel(workers, band => Restore(frame, state, rows[band]!.Span, scratch[band]!.Span, band, workers, cancellationToken));
        }
        finally
        {
            edges?.Dispose();
            for (var i = 1; i < workers; i++)
            {
                rows[i]?.Dispose();
                scratch[i]?.Dispose();
            }
        }
    }

    public void BeginCdefSearch(AllocationScope scope, Av1FrameBuffer frame)
    {
        EndCdefSearch();
        _cdefDirections = Av1PooledArray<int>.Rent(scope, Av1Cdef.GetDirectionCacheLength(frame.Header), clear: false);
        _cdefDirections.Span.Fill(-1);
    }

    public void EndCdefSearch()
    {
        _cdefDirections?.Dispose();
        _cdefDirections = null;
    }

    public void SaveRestorationBoundaries(AllocationScope scope, Av1FrameBuffer frame) => SaveBoundaries(scope, frame);

    public void PrepareRestoration(AllocationScope scope, Av1FrameBuffer frame)
    {
        EnsureRows(scope, frame);
        _scratch ??= Av1PooledArray<int>.Rent(scope, Av1LoopRestoration.ScratchLength, clear: false);
    }

    public Span<int> RestorationScratch => _scratch!.Span;

    public static int GetRestorationStripeCount(Av1FrameBuffer frame, int plane) => GetStripeCount(frame.GetPlane(plane).Height, plane > 0 ? frame.Sequence.SubsamplingY : 0);

    public bool TryGetRestorationStripe(Av1FrameBuffer frame, int plane, int stripe, out ReadOnlySpan<ushort> source, out int sourceStride, out int y0, out int height)
        => TryGetStripe(frame, plane, stripe, _rows!.Span, out source, out sourceStride, out y0, out height);

    // TryGetRestorationStripe, in the rows of a worker
    private bool TryGetStripe(Av1FrameBuffer frame, int plane, int stripe, Span<ushort> rows, out ReadOnlySpan<ushort> source, out int sourceStride, out int y0, out int height)
    {
        var header = frame.Header;
        var sequence = frame.Sequence;
        var subX = plane > 0 ? sequence.SubsamplingX : 0;
        var subY = plane > 0 ? sequence.SubsamplingY : 0;
        var buffer = frame.GetPlane(plane);
        var stride = buffer.Stride;
        var planeWidth = (header.UpscaledWidth + subX) >> subX;
        var planeEndX = planeWidth - 1;
        var planeEndY = buffer.Height - 1;
        var samples = buffer.Samples;
        sourceStride = planeWidth + (2 * Av1LoopRestoration.Padding);
        var stripeStartY = (-8 + (stripe * 64)) >> subY;
        var stripeEndY = stripeStartY + (64 >> subY) - 1;
        y0 = Math.Max(0, stripeStartY);
        var y1 = Math.Min(planeEndY, stripeEndY);
        height = y1 - y0 + 1;
        source = default;
        if (height <= 0)
            return false;

        // The saved rows of the planes that precede this one
        var boundaryOffset = 0;
        for (var i = 0; i < plane; i++)
        {
            var other = frame.GetPlane(i);
            boundaryOffset += GetStripeCount(other.Height, i > 0 ? sequence.SubsamplingY : 0) * BoundaryRows * other.Stride;
        }

        var boundaries = _boundaries!.Span.Slice(boundaryOffset, GetStripeCount(buffer.Height, subY) * BoundaryRows * stride);
        for (var i = 0; i < height + (2 * Av1LoopRestoration.Padding); i++)
        {
            var y = Math.Clamp(y0 - Av1LoopRestoration.Padding + i, 0, planeEndY);
            ReadOnlySpan<ushort> row;
            if (y < stripeStartY)
            {
                y = Math.Max(stripeStartY - 2, y);
                row = boundaries.Slice(((stripe * BoundaryRows) + (y - (stripeStartY - 2))) * stride, planeWidth);
            }
            else if (y > stripeEndY)
            {
                y = Math.Min(stripeEndY + 2, y);
                row = boundaries.Slice((((stripe + 1) * BoundaryRows) + 2 + (y - (stripeEndY + 1))) * stride, planeWidth);
            }
            else
            {
                row = samples.Slice(y * stride, planeWidth);
            }

            var destination = rows.Slice(i * sourceStride, sourceStride);
            destination[..Av1LoopRestoration.Padding].Fill(row[0]);
            row.CopyTo(destination[Av1LoopRestoration.Padding..]);
            destination[(Av1LoopRestoration.Padding + planeWidth)..].Fill(row[planeEndX]);
        }

        source = rows[..((height + (2 * Av1LoopRestoration.Padding)) * sourceStride)];
        return true;
    }

    private void EnsureRows(AllocationScope scope, Av1FrameBuffer frame)
    {
        var lumaStride = frame.GetPlane(0).Stride;
        var stripeLength = (Av1LoopRestoration.MaxBlockHeight + (2 * Av1LoopRestoration.Padding)) * (lumaStride + (2 * Av1LoopRestoration.Padding));
        var rowsLength = Math.Max(3 * Av1Cdef.SourceRows * lumaStride, stripeLength);
        if (_rows is null || _rows.Length < rowsLength)
        {
            _rows?.Dispose();
            _rows = null;
            _rows = Av1PooledArray<ushort>.Rent(scope, rowsLength, clear: false);
        }
    }

    private static int GetStripeCount(int planeHeight, int subY) => ((((planeHeight - 1) << subY) + 8) / 64) + 1;

    // The rows of the deblocked frame around each stripe boundary: the loop restoration of a stripe reads them instead of the
    // rows that CDEF modified (section 7.17.6)
    private void SaveBoundaries(AllocationScope scope, Av1FrameBuffer frame)
    {
        long length = 0;
        for (var plane = 0; plane < frame.PlaneCount; plane++)
        {
            var buffer = frame.GetPlane(plane);
            length += (long)GetStripeCount(buffer.Height, plane > 0 ? frame.Sequence.SubsamplingY : 0) * BoundaryRows * buffer.Stride;
        }

        if (_boundaries is null || _boundaries.Length < length)
        {
            _boundaries?.Dispose();
            _boundaries = null;
            _boundaries = Av1PooledArray<ushort>.Rent(scope, length, clear: false);
        }

        var boundaries = _boundaries.Span;
        var offset = 0;
        for (var plane = 0; plane < frame.PlaneCount; plane++)
        {
            var subY = plane > 0 ? frame.Sequence.SubsamplingY : 0;
            var buffer = frame.GetPlane(plane);
            var stride = buffer.Stride;
            var samples = buffer.Samples;
            var stripeCount = GetStripeCount(buffer.Height, subY);
            for (var stripe = 1; stripe < stripeCount; stripe++)
            {
                var boundaryY = (-8 + (64 * stripe)) >> subY;
                for (var i = 0; i < BoundaryRows; i++)
                {
                    var y = Math.Min(boundaryY - 2 + i, buffer.Height - 1);
                    samples.Slice(y * stride, stride).CopyTo(boundaries[(offset + (((stripe * BoundaryRows) + i) * stride))..]);
                }
            }

            offset += stripeCount * BoundaryRows * stride;
        }
    }

    // Section 7.16 "Upscaling process", for the rows of a band of each plane (the band of workers), with a copy of each row
    // in scratch
    private static void Upscale(Av1FrameBuffer frame, Span<ushort> scratch, int band, int workers, CancellationToken cancellationToken)
    {
        var header = frame.Header;
        var sequence = frame.Sequence;
        for (var plane = 0; plane < frame.PlaneCount; plane++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var subX = plane > 0 ? sequence.SubsamplingX : 0;
            var buffer = frame.GetPlane(plane);
            var stride = buffer.Stride;
            var downscaledWidth = (header.FrameWidth + subX) >> subX;
            var upscaledWidth = (header.UpscaledWidth + subX) >> subX;
            var maxX = ((header.MiCols >> subX) * Av1Constants.MiSize) - 1;
            var samples = buffer.Samples;
            var row = scratch[..stride];
            var end = RowBands.GetBandStart(buffer.Height, band + 1, workers);
            for (var y = RowBands.GetBandStart(buffer.Height, band, workers); y < end; y++)
            {
                var destination = samples.Slice(y * stride, stride);
                destination.CopyTo(row);
                Av1SuperRes.UpscaleRow(row, destination, downscaledWidth, upscaledWidth, maxX, sequence.BitDepth);
            }
        }
    }

    // Section 7.16, for the saved rows of the deblocked frame that the loop restoration reads
    private void UpscaleBoundaries(Av1FrameBuffer frame, CancellationToken cancellationToken)
    {
        var header = frame.Header;
        var sequence = frame.Sequence;
        var row = _rows!.Span[..frame.GetPlane(0).Stride];
        var boundaryOffset = 0;
        for (var plane = 0; plane < frame.PlaneCount; plane++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var subX = plane > 0 ? sequence.SubsamplingX : 0;
            var subY = plane > 0 ? sequence.SubsamplingY : 0;
            var buffer = frame.GetPlane(plane);
            var stride = buffer.Stride;
            var downscaledWidth = (header.FrameWidth + subX) >> subX;
            var upscaledWidth = (header.UpscaledWidth + subX) >> subX;
            var maxX = ((header.MiCols >> subX) * Av1Constants.MiSize) - 1;
            var stripeCount = GetStripeCount(buffer.Height, subY);
            var boundaries = _boundaries!.Span.Slice(boundaryOffset, stripeCount * BoundaryRows * stride);
            for (var i = BoundaryRows; i < stripeCount * BoundaryRows; i++)
            {
                var destination = boundaries.Slice(i * stride, stride);
                destination.CopyTo(row[..stride]);
                Av1SuperRes.UpscaleRow(row[..stride], destination, downscaledWidth, upscaledWidth, maxX, sequence.BitDepth);
            }

            boundaryOffset += stripeCount * BoundaryRows * stride;
        }
    }

    // Section 7.17 "Loop restoration process", by stripes of 64 luma rows offset upwards by 8 rows: the stripes of a band of
    // each plane (the band of workers). A stripe reads the rows of the frame that it modifies, and the saved rows of the
    // deblocked frame beyond it, so the stripes do not depend on each other
    private void Restore(Av1FrameBuffer frame, Av1FrameState state, Span<ushort> rows, Span<int> scratch, int band, int workers, CancellationToken cancellationToken)
    {
        var header = frame.Header;
        var sequence = frame.Sequence;
        for (var plane = 0; plane < frame.PlaneCount; plane++)
        {
            if (header.FrameRestorationType[plane] is Av1Constants.RestoreNone)
                continue;

            var subX = plane > 0 ? sequence.SubsamplingX : 0;
            var subY = plane > 0 ? sequence.SubsamplingY : 0;
            var buffer = frame.GetPlane(plane);
            var stride = buffer.Stride;
            var stripeCount = GetStripeCount(buffer.Height, subY);
            var planeWidth = (header.UpscaledWidth + subX) >> subX;
            var unitSize = header.LoopRestorationSize[plane];
            var unitRows = state.GetLoopRestorationUnitRows(plane);
            var unitCols = state.GetLoopRestorationUnitCols(plane);
            var units = state.GetLoopRestorationUnits(plane);
            var samples = buffer.Samples;
            var stripeEnd = RowBands.GetBandStart(stripeCount, band + 1, workers);
            for (var stripe = RowBands.GetBandStart(stripeCount, band, workers); stripe < stripeEnd; stripe++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!TryGetStripe(frame, plane, stripe, rows, out var source, out var sourceStride, out var y0, out var h))
                    continue;

                var unitRow = Math.Min(unitRows - 1, (((y0 << subY) + 8) >> subY) / unitSize);
                for (var x = 0; x < planeWidth;)
                {
                    var unitCol = Math.Min(unitCols - 1, x / unitSize);
                    var unitEnd = unitCol == unitCols - 1 ? planeWidth : (unitCol + 1) * unitSize;
                    var w = Math.Min(Av1LoopRestoration.MaxBlockWidth, unitEnd - x);
                    var unit = units.Slice(((unitRow * unitCols) + unitCol) * Av1FrameState.LoopRestorationUnitLength, Av1FrameState.LoopRestorationUnitLength);
                    var sourceOffset = (Av1LoopRestoration.Padding * sourceStride) + Av1LoopRestoration.Padding + x;
                    var destination = samples[((y0 * stride) + x)..];
                    if (unit[0] is Av1Constants.RestoreWiener)
                    {
                        Av1LoopRestoration.ApplyWiener(source, sourceStride, sourceOffset, destination, stride, w, h, unit, sequence.BitDepth, scratch);
                    }
                    else if (unit[0] is Av1Constants.RestoreSgrproj)
                    {
                        Av1LoopRestoration.ApplySelfGuided(source, sourceStride, sourceOffset, destination, stride, w, h, unit, sequence.BitDepth, scratch);
                    }

                    x += w;
                }
            }
        }
    }

    public void Dispose()
    {
        _rows?.Dispose();
        _rows = null;
        _boundaries?.Dispose();
        _boundaries = null;
        _scratch?.Dispose();
        _scratch = null;
        EndCdefSearch();
    }
}
