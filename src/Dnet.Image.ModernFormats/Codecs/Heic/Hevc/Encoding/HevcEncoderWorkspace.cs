// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class HevcEncoderWorkspace : IDisposable
{
    public const int CellStride = 16;

    public const int CellCount = CellStride * CellStride;

    public const int BlockStride = 64;

    public const int BlockLength = BlockStride * BlockStride;

    public const int MapTrafoDepth = 0;

    public const int MapCbfLuma = 1;

    public const int MapTransformSkipLuma = 2;

    public const int MapCbfChroma = 3;

    public const int MapTransformSkipChroma = 4;

    public const int MapCount = 5;

    // The snapshots of the context variables
    public const int ContextCtuStart = 0;
    public const int ContextCuStart = 1;
    public const int ContextCuBest = 2;
    public const int ContextLumaStart = 3;
    public const int ContextLumaBest = 4;
    public const int ContextPartStart = 5;
    public const int ContextChromaStart = 6;
    public const int ContextChromaBest = 7;
    public const int ContextBlock = 8;
    public const int ContextBlockBest = 9;
    public const int ContextCheck = 10;

    public const int ContextQuadtree = 11;

    public const int ContextTransform = ContextQuadtree + (2 * TreeDepths);

    private const int ContextSlots = ContextTransform + (2 * TreeDepths);

    // The snapshots of a part of the coding unit being searched: its samples, its levels and its maps
    public const int DraftLumaBest = 0;
    public const int DraftPartBest = 1;
    public const int DraftChromaBest = 2;

    public const int DraftMotionSearch = 3;

    public const int DraftTransform = 4;

    private const int DraftSlots = DraftTransform + TreeDepths;

    // The snapshots of the samples of a coding unit
    public const int SamplesCuBest = 0;

    public const int SamplesQuadtree = 1;

    public const int SamplesPrediction = SamplesQuadtree + TreeDepths;

    private const int SampleSlots = SamplesPrediction + 1;

    private const int TreeDepths = 4;
    private const int InitialRecordCapacity = 1 << 14;
    private const int ScratchBlocks = 7;
    private const int ScratchBlockLength = 32 * 32;
    private const int IntraScratchLength = (2 * HevcIntraPredictor.MaxNeighbourCount) + ScratchBlockLength;

    private readonly AllocationScope _scope;
    private readonly Av1Plane?[] _source = new Av1Plane?[3];
    private readonly Av1PooledArray<byte> _contexts;
    private readonly Av1PooledArray<byte> _maps;
    private readonly Av1PooledArray<short> _levels;
    private readonly Av1PooledArray<ushort> _samples;
    private readonly Av1PooledArray<int> _scratch;
    private readonly Av1PooledArray<ushort> _intraScratch;
    private Av1PooledArray<short>? _records;

    public HevcEncoderWorkspace(AllocationScope scope, HevcSequenceParameterSet sps, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(sps);
        _scope = scope;
        Av1PooledArray<byte>? contexts = null;
        Av1PooledArray<byte>? maps = null;
        Av1PooledArray<short>? levels = null;
        Av1PooledArray<ushort>? samples = null;
        Av1PooledArray<int>? scratch = null;
        Av1PooledArray<ushort>? intraScratch = null;
        try
        {
            // The planes of the source have the samples of the picture to encode, in buffers of the size of the planes
            // of the picture being reconstructed
            for (var plane = 0; plane < sps.ComponentCount; plane++)
            {
                var subWidth = plane > 0 ? sps.SubWidthC : 1;
                var subHeight = plane > 0 ? sps.SubHeightC : 1;
                _source[plane] = Av1Plane.Create(scope, (width + subWidth - 1) / subWidth, (height + subHeight - 1) / subHeight, sps.CtbSizeY / subWidth, AllocationKind.Temporary);
            }

            var components = sps.ComponentCount;
            contexts = Av1PooledArray<byte>.Rent(scope, ContextSlots * HevcContextLayout.Count, clear: true, AllocationKind.Temporary);
            maps = Av1PooledArray<byte>.Rent(scope, (1 + DraftSlots) * MapCount * CellCount, clear: true, AllocationKind.Temporary);
            levels = Av1PooledArray<short>.Rent(scope, (long)(1 + DraftSlots) * components * BlockLength, clear: true, AllocationKind.Temporary);
            samples = Av1PooledArray<ushort>.Rent(scope, (long)(DraftSlots + SampleSlots) * components * BlockLength, clear: true, AllocationKind.Temporary);
            scratch = Av1PooledArray<int>.Rent(scope, ScratchBlocks * ScratchBlockLength, clear: true, AllocationKind.Temporary);
            intraScratch = Av1PooledArray<ushort>.Rent(scope, IntraScratchLength, clear: true, AllocationKind.Temporary);
            _records = Av1PooledArray<short>.Rent(scope, InitialRecordCapacity, clear: false, AllocationKind.Temporary);
            _contexts = contexts;
            _maps = maps;
            _levels = levels;
            _samples = samples;
            _scratch = scratch;
            _intraScratch = intraScratch;
            ComponentCount = components;
        }
        catch
        {
            contexts?.Dispose();
            maps?.Dispose();
            levels?.Dispose();
            samples?.Dispose();
            scratch?.Dispose();
            intraScratch?.Dispose();
            foreach (var plane in _source)
            {
                plane?.Dispose();
            }

            throw;
        }
    }

    public int ComponentCount { get; }

    public int RecordCount { get; set; }

    public int RecordPosition { get; set; }

    public Span<short> Records => (_records ?? throw new ObjectDisposedException(nameof(HevcEncoderWorkspace))).Span;

    // The coding unit being searched: its prediction
    public bool Skip { get; set; }

    public int PartMode { get; set; }

    public bool RqtRootCbf { get; set; }

    public uint LumaModes { get; set; }

    public uint ChromaModes { get; set; }

    public HevcMotionChoice[] Motion { get; } = new HevcMotionChoice[2];

    public Av1Plane GetSourcePlane(int plane) => _source[plane] ?? throw new ObjectDisposedException(nameof(HevcEncoderWorkspace));

    public Span<byte> GetMap(int map) => _maps.Span.Slice(map * CellCount, CellCount);

    public Span<byte> GetSavedMap(int slot, int map) => _maps.Span.Slice((((1 + slot) * MapCount) + map) * CellCount, CellCount);

    public Span<short> GetLevels(int cIdx) => _levels.Span.Slice(cIdx * BlockLength, BlockLength);

    public Span<short> GetSavedLevels(int slot, int cIdx) => _levels.Span.Slice((((1 + slot) * ComponentCount) + cIdx) * BlockLength, BlockLength);

    public Span<ushort> GetDraftSamples(int slot, int cIdx) => _samples.Span.Slice(((slot * ComponentCount) + cIdx) * BlockLength, BlockLength);

    public Span<ushort> GetSavedSamples(int slot, int cIdx) => _samples.Span.Slice((((DraftSlots + slot) * ComponentCount) + cIdx) * BlockLength, BlockLength);

    public Span<byte> GetContexts(int slot) => _contexts.Span.Slice(slot * HevcContextLayout.Count, HevcContextLayout.Count);

    public Span<int> GetScratch(int index) => _scratch.Span.Slice(index * ScratchBlockLength, ScratchBlockLength);

    public Span<ushort> IntraScratch => _intraScratch.Span[..IntraScratchLength];

    public void ClearCodingUnit()
    {
        _maps.Span[..(MapCount * CellCount)].Clear();
        Skip = false;
        PartMode = HevcConstants.Part2Nx2N;
        RqtRootCbf = false;
        LumaModes = 0;
        ChromaModes = 0;
        Motion[0] = default;
        Motion[1] = default;
    }

    public void AppendRecord(int value)
    {
        var records = _records ?? throw new ObjectDisposedException(nameof(HevcEncoderWorkspace));
        if (RecordCount == records.Length)
        {
            EnsureRecords(1);
            records = _records;
        }

        records.Span[RecordCount++] = (short)value;
    }

    public Span<short> EnsureRecords(int count)
    {
        var records = _records ?? throw new ObjectDisposedException(nameof(HevcEncoderWorkspace));
        var required = (long)RecordCount + count;
        if (required > records.Length)
        {
            var grown = Av1PooledArray<short>.Rent(_scope, Math.Max(required, (long)records.Length * 2), clear: false, AllocationKind.Temporary);
            records.Span[..RecordCount].CopyTo(grown.Span);
            records.Dispose();
            _records = grown;
            records = grown;
        }

        return records.Span.Slice(RecordCount, count);
    }

    public void Dispose()
    {
        for (var i = 0; i < _source.Length; i++)
        {
            _source[i]?.Dispose();
            _source[i] = null;
        }

        _contexts.Dispose();
        _maps.Dispose();
        _levels.Dispose();
        _samples.Dispose();
        _scratch.Dispose();
        _intraScratch.Dispose();
        _records?.Dispose();
        _records = null;
    }
}
