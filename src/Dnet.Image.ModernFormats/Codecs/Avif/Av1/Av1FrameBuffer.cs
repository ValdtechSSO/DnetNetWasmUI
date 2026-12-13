// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class Av1FrameBuffer
{
    private readonly Av1Plane?[] _planes = new Av1Plane?[3];
    private Av1PooledArray<ushort>? _cdfs;
    private Av1PooledArray<byte>? _segmentIds;
    private Av1PooledArray<sbyte>? _motionFieldRefFrames;
    private Av1PooledArray<short>? _motionFieldMvs;
    private int _referenceCount = 1;

    public Av1FrameBuffer(Av1SequenceHeader sequence, Av1FrameHeader header)
    {
        Sequence = sequence;
        Header = header;
    }

    public Av1SequenceHeader Sequence { get; }

    public Av1FrameHeader Header { get; }

    public int PlaneCount => Sequence.PlaneCount;

    public int DecodedMiRows { get; private set; }

    public int DecodedHeight => Math.Min(Header.FrameHeight, DecodedMiRows * Av1Constants.MiSize);

    public Av1Plane GetPlane(int index) => _planes[index] ?? throw new ObjectDisposedException(nameof(Av1FrameBuffer));

    public Span<ushort> Cdfs => (_cdfs ?? throw new ObjectDisposedException(nameof(Av1FrameBuffer))).Span;

    public ReadOnlySpan<byte> SegmentIds => _segmentIds is null ? default : _segmentIds.Span;

    public ReadOnlySpan<sbyte> MotionFieldRefFrames => _motionFieldRefFrames is null ? default : _motionFieldRefFrames.Span;

    public ReadOnlySpan<short> MotionFieldMvs => _motionFieldMvs is null ? default : _motionFieldMvs.Span;

    public void SaveSegmentIds(AllocationScope scope, ReadOnlySpan<byte> segmentIds)
    {
        _segmentIds ??= Av1PooledArray<byte>.Rent(scope, segmentIds.Length, clear: false);
        segmentIds.CopyTo(_segmentIds.Span);
    }

    public void SaveMotionField(AllocationScope scope, ReadOnlySpan<sbyte> refFrames, ReadOnlySpan<short> mvs)
    {
        var count = (long)(Header.MiCols >> 1) * (Header.MiRows >> 1);
        _motionFieldRefFrames ??= Av1PooledArray<sbyte>.Rent(scope, count, clear: false);
        _motionFieldMvs ??= Av1PooledArray<short>.Rent(scope, 2 * count, clear: false);
        Av1MotionField.Store(Sequence, Header, refFrames, mvs, _motionFieldRefFrames.Span, _motionFieldMvs.Span);
    }

    public void Allocate(AllocationScope scope, int? decodedMiRows = null)
    {
        DecodedMiRows = Math.Min(decodedMiRows ?? Header.MiRows, Header.MiRows);
        var alignment = Sequence.Use128x128Superblock ? 128 : 64;
        var width = Math.Max(Header.UpscaledWidth, Header.FrameWidth);
        var height = DecodedHeight;
        try
        {
            _cdfs = Av1PooledArray<ushort>.Rent(scope, Av1CdfLayout.TotalLength, clear: false);
            for (var plane = 0; plane < PlaneCount; plane++)
            {
                var subX = plane > 0 ? Sequence.SubsamplingX : 0;
                var subY = plane > 0 ? Sequence.SubsamplingY : 0;
                _planes[plane] = Av1Plane.Create(scope, (width + subX) >> subX, (height + subY) >> subY, alignment);
            }
        }
        catch
        {
            ReleaseBuffers();
            throw;
        }
    }

    public void AddReference() => _referenceCount++;

    public void Release()
    {
        if (--_referenceCount is 0)
            ReleaseBuffers();
    }

    private void ReleaseBuffers()
    {
        for (var i = 0; i < _planes.Length; i++)
        {
            _planes[i]?.Dispose();
            _planes[i] = null;
        }

        _cdfs?.Dispose();
        _cdfs = null;
        _segmentIds?.Dispose();
        _segmentIds = null;
        _motionFieldRefFrames?.Dispose();
        _motionFieldRefFrames = null;
        _motionFieldMvs?.Dispose();
        _motionFieldMvs = null;
    }
}
