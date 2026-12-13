// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class Av1EncoderWorkspace : IDisposable
{
    public const int Levels = 6;

    public const int ContextSnapshotLength = (3 * ((4 * 33) + (33 * 33))) + (2 * 2 * 32 * Av1Constants.PaletteColors * sizeof(ushort));

    private const int InitialRecordCapacity = 1 << 16;
    private const int PixelSnapshotKinds = 3;

    private readonly AllocationScope _scope;
    private readonly Av1Plane?[] _source = new Av1Plane?[3];
    private readonly Av1Plane?[] _saved = new Av1Plane?[3];
    private readonly Av1PooledArray<byte> _contexts;
    private readonly Av1PooledArray<ushort> _pixels;
    private readonly Av1PooledArray<int> _coefficients;
    private Av1PooledArray<int>? _records;
    private Av1PooledArray<int>? _tape;
    private int _tapeLength;
    private Av1PooledArray<ushort>? _restored;
    private Av1PooledArray<long>? _statistics;
    private Av1PooledArray<int>? _filtered;
    private Av1PooledArray<int>? _copyHeads;
    private Av1PooledArray<int>? _copyNext;
    private readonly byte[] _copyCells = new byte[16 * 16];
    private readonly bool _ownsSource = true;

    public Av1EncoderWorkspace(AllocationScope scope, Av1EncoderWorkspace shared)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(shared);
        _scope = scope;
        _ownsSource = false;
        shared._source.CopyTo(_source, 0);
        try
        {
            _contexts = Av1PooledArray<byte>.Rent(scope, (1 + (2 * Levels)) * ContextSnapshotLength, clear: false, AllocationKind.Temporary);
            _pixels = Av1PooledArray<ushort>.Rent(scope, PixelSnapshotKinds * GetPixelOffset(Levels), clear: false, AllocationKind.Temporary);
            _coefficients = Av1PooledArray<int>.Rent(scope, 2 * 64 * 64, clear: false, AllocationKind.Temporary);
            _records = Av1PooledArray<int>.Rent(scope, InitialRecordCapacity, clear: false, AllocationKind.Temporary);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public Av1EncoderWorkspace(AllocationScope scope, Av1SequenceHeader sequence, int width, int height, bool searchesFilters)
    {
        ArgumentNullException.ThrowIfNull(scope);
        _scope = scope;
        try
        {
            // The same geometry as the planes of the frame being reconstructed
            var alignment = sequence.Use128x128Superblock ? 128 : 64;
            for (var plane = 0; plane < sequence.PlaneCount; plane++)
            {
                var subX = plane > 0 ? sequence.SubsamplingX : 0;
                var subY = plane > 0 ? sequence.SubsamplingY : 0;
                _source[plane] = Av1Plane.Create(scope, (width + subX) >> subX, (height + subY) >> subY, alignment, AllocationKind.Temporary);
                if (searchesFilters)
                    _saved[plane] = Av1Plane.Create(scope, (width + subX) >> subX, (height + subY) >> subY, alignment, AllocationKind.Temporary);
            }

            // The superblock entry snapshot, then a partition and a block snapshot per level
            _contexts = Av1PooledArray<byte>.Rent(scope, (1 + (2 * Levels)) * ContextSnapshotLength, clear: false, AllocationKind.Temporary);
            _pixels = Av1PooledArray<ushort>.Rent(scope, PixelSnapshotKinds * GetPixelOffset(Levels), clear: false, AllocationKind.Temporary);
            _coefficients = Av1PooledArray<int>.Rent(scope, 2 * 64 * 64, clear: false, AllocationKind.Temporary);
            _records = Av1PooledArray<int>.Rent(scope, InitialRecordCapacity, clear: false, AllocationKind.Temporary);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public Av1CoefficientCosts CoefficientCosts { get; } = new();

    public int CurrentQIndex { get; set; }

    public int TapeLength => _tapeLength;

    public ReadOnlySpan<int> Tape => _tape is null ? default : _tape.Span[.._tapeLength];

    public void ResetTape() => _tapeLength = 0;

    public void AppendTape(int value)
    {
        if (_tape is null || _tapeLength == _tape.Length)
        {
            var larger = Av1PooledArray<int>.Rent(_scope, Math.Max(InitialRecordCapacity, 2L * _tapeLength), clear: false, AllocationKind.Temporary);
            if (_tape is not null)
            {
                _tape.Span[.._tapeLength].CopyTo(larger.Span);
                _tape.Dispose();
            }

            _tape = larger;
        }

        _tape.Span[_tapeLength++] = value;
    }

    public Span<ushort> GetRestoredBlock()
    {
        _restored ??= Av1PooledArray<ushort>.Rent(_scope, Av1LoopRestoration.MaxBlockWidth * Av1LoopRestoration.MaxBlockHeight, clear: false, AllocationKind.Temporary);
        return _restored.Span;
    }

    public Span<long> GetRestorationStatistics(int count)
    {
        if (_statistics is null || _statistics.Length < count)
        {
            _statistics?.Dispose();
            _statistics = null;
            _statistics = Av1PooledArray<long>.Rent(_scope, count, clear: false, AllocationKind.Temporary);
        }

        return _statistics.Span[..count];
    }

    public Span<int> GetFilteredRows(int count)
    {
        if (_filtered is null || _filtered.Length < count)
        {
            _filtered?.Dispose();
            _filtered = null;
            _filtered = Av1PooledArray<int>.Rent(_scope, count, clear: false, AllocationKind.Temporary);
        }

        return _filtered.Span[..count];
    }

    public const int BlockCopyBuckets = 1 << 16;

    public int BlockCopySuperblocks { get; set; }

    public Span<int> BlockCopyHeads => _copyHeads!.Span[..BlockCopyBuckets];

    public Span<int> BlockCopyNext => _copyNext!.Span;

    public Span<byte> BlockCopyCells => _copyCells;

    public void ResetBlockCopy(int width, int height)
    {
        _copyHeads ??= Av1PooledArray<int>.Rent(_scope, BlockCopyBuckets, clear: false, AllocationKind.Temporary);
        _copyNext ??= Av1PooledArray<int>.Rent(_scope, (long)width * height, clear: false, AllocationKind.Temporary);
        BlockCopyHeads.Fill(-1);
        BlockCopySuperblocks = 0;
    }

    public Span<int> Records => _records!.Span;

    public Span<int> Residual => _coefficients.Span[..(64 * 64)];

    public Span<int> Coefficients => _coefficients.Span.Slice(64 * 64, 64 * 64);

    public Span<byte> SuperblockContexts => _contexts.Span[..ContextSnapshotLength];

    public Av1Plane GetSource(int index) => _source[index] ?? throw new ObjectDisposedException(nameof(Av1EncoderWorkspace));

    public Av1Plane GetSavedPlane(int index) => _saved[index] ?? throw new ObjectDisposedException(nameof(Av1EncoderWorkspace));

    public Span<byte> GetContextSnapshot(int level, bool block) => _contexts.Span.Slice((1 + (2 * level) + (block ? 1 : 0)) * ContextSnapshotLength, ContextSnapshotLength);

    public Span<ushort> GetPixelSnapshot(int level, bool block) => GetPixelSnapshot(level, block ? 1 : 0);

    public Span<ushort> GetCandidatePixels(int level) => GetPixelSnapshot(level, kind: 2);

    private Span<ushort> GetPixelSnapshot(int level, int kind)
    {
        var offset = GetPixelOffset(level);
        var length = GetPixelOffset(level + 1) - offset;
        return _pixels.Span.Slice((PixelSnapshotKinds * offset) + (kind * length), length);
    }

    public void EnsureRecords(int position, int count)
    {
        var required = (long)position + count;
        var records = _records!;
        if (required <= records.Length)
            return;

        var larger = Av1PooledArray<int>.Rent(_scope, Math.Max(required, 2L * records.Length), clear: false, AllocationKind.Temporary);
        records.Span[..position].CopyTo(larger.Span);
        records.Dispose();
        _records = larger;
    }

    public void Dispose()
    {
        for (var i = 0; i < _source.Length; i++)
        {
            if (_ownsSource)
                _source[i]?.Dispose();

            _source[i] = null;
            _saved[i]?.Dispose();
            _saved[i] = null;
        }

        _contexts?.Dispose();
        _pixels?.Dispose();
        _coefficients?.Dispose();
        _records?.Dispose();
        _records = null;
        _tape?.Dispose();
        _tape = null;
        _restored?.Dispose();
        _restored = null;
        _statistics?.Dispose();
        _statistics = null;
        _filtered?.Dispose();
        _filtered = null;
        _copyHeads?.Dispose();
        _copyHeads = null;
        _copyNext?.Dispose();
        _copyNext = null;
    }

    // The samples of the 3 planes of the levels below: a level is a square of 4 << level luma samples
    private static int GetPixelOffset(int level)
    {
        var offset = 0;
        for (var i = 0; i < level; i++)
        {
            offset += 3 * (4 << i) * (4 << i);
        }

        return offset;
    }
}
