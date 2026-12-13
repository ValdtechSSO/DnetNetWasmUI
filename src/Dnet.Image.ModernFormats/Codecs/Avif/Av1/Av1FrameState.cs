// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class Av1FrameState : IDisposable
{
    public const byte SkipFlag = 1;

    public const byte IsInterFlag = 2;

    public const byte SkipModeFlag = 4;

    public const int CompGroupIdxShift = 4;

    public const int CompoundIdxShift = 5;

    public const sbyte RefFrameNotWritten = sbyte.MinValue;

    public const int LoopRestorationUnitLength = 10;

    private readonly Av1PooledArray<byte>?[] _loopFilterTxSizes = new Av1PooledArray<byte>?[3];
    private readonly Av1PooledArray<sbyte>?[] _loopRestorationUnits = new Av1PooledArray<sbyte>?[3];
    private readonly int[] _loopRestorationUnitRows = new int[3];
    private readonly int[] _loopRestorationUnitCols = new int[3];
    private Av1PooledArray<byte>? _miSizes;
    private Av1PooledArray<byte>? _yModes;
    private Av1PooledArray<byte>? _uvModes;
    private Av1PooledArray<byte>? _flags;
    private Av1PooledArray<byte>? _paletteSizes;
    private Av1PooledArray<byte>? _segmentIds;
    private Av1PooledArray<byte>? _interTxSizes;
    private Av1PooledArray<sbyte>? _deltaLfs;
    private Av1PooledArray<sbyte>? _refFrames;
    private Av1PooledArray<short>? _mvs;
    private Av1PooledArray<byte>? _interInfo;
    private Av1PooledArray<short>? _motionFieldMvs;
    private Av1FrameBuffer? _segmentationSource;
    private Av1PooledArray<sbyte>? _cdefIdx;

    public int MiCols { get; private set; }

    public int MiRows { get; private set; }

    public int CdefCols { get; private set; }

    public Span<byte> MiSizes => Get(_miSizes);

    public Span<byte> YModes => Get(_yModes);

    public Span<byte> UvModes => Get(_uvModes);

    public Span<byte> Flags => Get(_flags);

    public Span<byte> PaletteSizes => Get(_paletteSizes);

    public Span<byte> SegmentIds => Get(_segmentIds);

    public Span<byte> InterTxSizes => Get(_interTxSizes);

    public Span<sbyte> DeltaLfs => Get(_deltaLfs);

    public Span<sbyte> RefFrames => Get(_refFrames);

    public Span<short> Mvs => Get(_mvs);

    public Span<byte> InterInfo => Get(_interInfo);

    public Span<short> MotionFieldMvs => Get(_motionFieldMvs);

    public ReadOnlySpan<byte> PrevSegmentIds => _segmentationSource is null ? default : _segmentationSource.SegmentIds;

    public Span<sbyte> CdefIdx => Get(_cdefIdx);

    public Span<byte> GetLoopFilterTxSizes(int plane) => Get(_loopFilterTxSizes[plane]);

    public Span<sbyte> GetLoopRestorationUnits(int plane) => Get(_loopRestorationUnits[plane]);

    public int GetLoopRestorationUnitRows(int plane) => _loopRestorationUnitRows[plane];

    public int GetLoopRestorationUnitCols(int plane) => _loopRestorationUnitCols[plane];

    public void Prepare(AllocationScope scope, Av1SequenceHeader sequence, Av1FrameHeader header, Av1FrameBuffer? segmentationSource)
    {
        var cdefCols = (header.MiCols + 15) >> 4;
        var cdefRows = (header.MiRows + 15) >> 4;
        if (header.MiCols != MiCols || header.MiRows != MiRows || _miSizes is null)
        {
            Dispose();
            MiCols = header.MiCols;
            MiRows = header.MiRows;
            CdefCols = cdefCols;
            var count = (long)MiCols * MiRows;
            _miSizes = Rent<byte>(scope, count);
            _yModes = Rent<byte>(scope, count);
            _uvModes = Rent<byte>(scope, count);
            _flags = Rent<byte>(scope, count);
            _paletteSizes = Rent<byte>(scope, count);
            _segmentIds = Rent<byte>(scope, count);
            _interTxSizes = Rent<byte>(scope, count);
            _cdefIdx = Rent<sbyte>(scope, (long)cdefCols * cdefRows);
            for (var plane = 0; plane < 3; plane++)
            {
                _loopFilterTxSizes[plane] = Rent<byte>(scope, count);
            }
        }

        _segmentationSource = segmentationSource;
        if (!header.FrameIsIntra || header.AllowIntrabc)
        {
            _refFrames ??= Rent<sbyte>(scope, 2L * MiCols * MiRows);
            _mvs ??= Rent<short>(scope, 4L * MiCols * MiRows);
            _interInfo ??= Rent<byte>(scope, (long)MiCols * MiRows);
            RefFrames.Fill(RefFrameNotWritten);
        }

        if (header.UseRefFrameMvs)
            _motionFieldMvs ??= Rent<short>(scope, 2L * Av1Constants.RefsPerFrame * (MiCols >> 1) * (MiRows >> 1));

        if (header.DeltaLfPresent && _deltaLfs is null)
            _deltaLfs = Rent<sbyte>(scope, (long)MiCols * MiRows * Av1Constants.FrameLfCount);

        // The segment of a block that is not coded is segment 0, and a 64x64 block without coded block has no CDEF index
        SegmentIds.Clear();
        CdefIdx.Fill(-1);

        for (var plane = 0; plane < sequence.PlaneCount; plane++)
        {
            if (header.FrameRestorationType[plane] is Av1Constants.RestoreNone)
                continue;

            var subX = plane > 0 ? sequence.SubsamplingX : 0;
            var subY = plane > 0 ? sequence.SubsamplingY : 0;
            var unitSize = header.LoopRestorationSize[plane];
            var unitRows = CountUnitsInFrame(unitSize, (header.FrameHeight + subY) >> subY);
            var unitCols = CountUnitsInFrame(unitSize, (header.UpscaledWidth + subX) >> subX);
            var length = (long)unitRows * unitCols * LoopRestorationUnitLength;
            if (_loopRestorationUnits[plane] is not { } units || units.Length < length)
            {
                _loopRestorationUnits[plane]?.Dispose();
                _loopRestorationUnits[plane] = null;
                _loopRestorationUnits[plane] = Rent<sbyte>(scope, length);
            }

            _loopRestorationUnitRows[plane] = unitRows;
            _loopRestorationUnitCols[plane] = unitCols;
            GetLoopRestorationUnits(plane).Clear();
        }
    }

    public static int CountUnitsInFrame(int unitSize, int frameSize) => Math.Max((frameSize + (unitSize >> 1)) / unitSize, 1);

    public void Dispose()
    {
        _miSizes?.Dispose();
        _yModes?.Dispose();
        _uvModes?.Dispose();
        _flags?.Dispose();
        _paletteSizes?.Dispose();
        _segmentIds?.Dispose();
        _interTxSizes?.Dispose();
        _deltaLfs?.Dispose();
        _refFrames?.Dispose();
        _mvs?.Dispose();
        _interInfo?.Dispose();
        _motionFieldMvs?.Dispose();
        _mvs = _motionFieldMvs = null;
        _interInfo = null;
        _segmentationSource = null;
        _cdefIdx?.Dispose();
        _miSizes = _yModes = _uvModes = _flags = _paletteSizes = _segmentIds = _interTxSizes = null;
        _deltaLfs = _cdefIdx = _refFrames = null;
        for (var plane = 0; plane < 3; plane++)
        {
            _loopFilterTxSizes[plane]?.Dispose();
            _loopRestorationUnits[plane]?.Dispose();
            _loopFilterTxSizes[plane] = null;
            _loopRestorationUnits[plane] = null;
        }

        MiCols = MiRows = CdefCols = 0;
    }

    private static Av1PooledArray<T> Rent<T>(AllocationScope scope, long length)
        where T : unmanaged
    {
        return Av1PooledArray<T>.Rent(scope, length);
    }

    private static Span<T> Get<T>(Av1PooledArray<T>? array)
        where T : unmanaged
    {
        return (array ?? throw new ObjectDisposedException(nameof(Av1FrameState))).Span;
    }
}
