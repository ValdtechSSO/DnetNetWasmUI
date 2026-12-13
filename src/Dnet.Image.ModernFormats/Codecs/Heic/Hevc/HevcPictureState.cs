// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class HevcPictureState : IDisposable
{
    public const byte CuIntra = 1;

    public const byte CuSkip = 2;

    public const byte CuPcm = 4;

    public const byte CuTransquantBypass = 8;

    public const int CuDepthShift = 4;

    public const byte EdgeLeftTransform = 1;

    public const byte EdgeLeftPrediction = 2;

    public const byte EdgeTopTransform = 4;

    public const byte EdgeTopPrediction = 8;

    public const byte CodedLuma = 16;

    public const int SaoValuesPerCtb = 18;

    private readonly Av1PooledArray<byte> _cuFlags;
    private readonly Av1PooledArray<sbyte> _qpY;
    private readonly Av1PooledArray<byte> _intraPredModeY;
    private readonly Av1PooledArray<byte> _edgeFlags;
    private readonly Av1PooledArray<int> _sliceIndex;
    private readonly Av1PooledArray<sbyte> _sao;
    private readonly AllocationScope _scope;
    private Av1PooledArray<HevcMotion>? _motion;

    private HevcPictureState(AllocationScope scope, HevcSequenceParameterSet sps, Av1PooledArray<byte> cuFlags, Av1PooledArray<sbyte> qpY, Av1PooledArray<byte> intraPredModeY, Av1PooledArray<byte> edgeFlags, Av1PooledArray<int> sliceIndex, Av1PooledArray<sbyte> sao)
    {
        MinCbLog2SizeY = sps.MinCbLog2SizeY;
        WidthInMinCbs = sps.PicWidthInCtbsY << (sps.CtbLog2SizeY - sps.MinCbLog2SizeY);
        HeightInMinCbs = sps.PicHeightInCtbsY << (sps.CtbLog2SizeY - sps.MinCbLog2SizeY);
        WidthIn4x4 = sps.PicWidthInCtbsY << (sps.CtbLog2SizeY - 2);
        HeightIn4x4 = sps.PicHeightInCtbsY << (sps.CtbLog2SizeY - 2);
        _scope = scope;
        _cuFlags = cuFlags;
        _qpY = qpY;
        _intraPredModeY = intraPredModeY;
        _edgeFlags = edgeFlags;
        _sliceIndex = sliceIndex;
        _sao = sao;
    }

    public int MinCbLog2SizeY { get; }

    public int WidthInMinCbs { get; }

    public int HeightInMinCbs { get; }

    public int WidthIn4x4 { get; }

    public int HeightIn4x4 { get; }

    public Span<byte> CuFlags => _cuFlags.Span;

    public Span<sbyte> QpY => _qpY.Span;

    public Span<byte> IntraPredModeY => _intraPredModeY.Span;

    public Span<byte> EdgeFlags => _edgeFlags.Span;

    public Span<int> SliceIndex => _sliceIndex.Span;

    public Span<sbyte> Sao => _sao.Span;

    public Span<HevcMotion> Motion => _motion is null || !HasMotion ? default : _motion.Span;

    public bool HasMotion { get; private set; }

    public List<HevcReferencePictureLists?> SliceReferences { get; } = [];

    public void EnsureMotion()
    {
        if (HasMotion)
            return;

        _motion ??= Av1PooledArray<HevcMotion>.Rent(_scope, (long)WidthIn4x4 * HeightIn4x4, clear: false);
        _motion.Span.Clear();
        HasMotion = true;
    }

    public List<HevcSliceSegmentHeader> Slices { get; } = [];

    public int NextCtbAddrInTs { get; set; }

    public int LastQpY { get; set; }

    public byte[] ContextsWpp { get; } = new byte[HevcContextLayout.Count];

    public byte[] StatCoeffWpp { get; } = new byte[4];

    public byte[] ContextsDs { get; } = new byte[HevcContextLayout.Count];

    public byte[] StatCoeffDs { get; } = new byte[4];

    public HevcTools Tools { get; set; }

    public static HevcPictureState Create(AllocationScope scope, HevcSequenceParameterSet sps)
    {
        var minCbs = ((long)sps.PicWidthInCtbsY << (sps.CtbLog2SizeY - sps.MinCbLog2SizeY)) * ((long)sps.PicHeightInCtbsY << (sps.CtbLog2SizeY - sps.MinCbLog2SizeY));
        var blocks4x4 = ((long)sps.PicWidthInCtbsY << (sps.CtbLog2SizeY - 2)) * ((long)sps.PicHeightInCtbsY << (sps.CtbLog2SizeY - 2));
        var ctbs = (long)sps.PicWidthInCtbsY * sps.PicHeightInCtbsY;
        Av1PooledArray<byte>? cuFlags = null;
        Av1PooledArray<sbyte>? qpY = null;
        Av1PooledArray<byte>? intraPredModeY = null;
        Av1PooledArray<byte>? edgeFlags = null;
        Av1PooledArray<int>? sliceIndex = null;
        try
        {
            cuFlags = Av1PooledArray<byte>.Rent(scope, minCbs);
            qpY = Av1PooledArray<sbyte>.Rent(scope, minCbs);
            intraPredModeY = Av1PooledArray<byte>.Rent(scope, blocks4x4);
            edgeFlags = Av1PooledArray<byte>.Rent(scope, blocks4x4);
            sliceIndex = Av1PooledArray<int>.Rent(scope, ctbs);
            var sao = Av1PooledArray<sbyte>.Rent(scope, ctbs * SaoValuesPerCtb);
            return new HevcPictureState(scope, sps, cuFlags, qpY, intraPredModeY, edgeFlags, sliceIndex, sao);
        }
        catch
        {
            cuFlags?.Dispose();
            qpY?.Dispose();
            intraPredModeY?.Dispose();
            edgeFlags?.Dispose();
            sliceIndex?.Dispose();
            throw;
        }
    }

    public void StoreCollocatedMotion(HevcPicture picture, HevcSequenceParameterSet sps)
    {
        if (!HasMotion)
            return;

        var motion = _motion!.Span;
        var collocated = picture.AllocateCollocatedMotion(_scope);
        var stride = picture.CollocatedMotionStride;
        var sliceIndex = _sliceIndex.Span;
        for (var by = 0; by < HeightIn4x4; by += 4)
        {
            for (var bx = 0; bx < WidthIn4x4; bx += 4)
            {
                var m = motion[(by * WidthIn4x4) + bx];
                if (m.PredFlags is 0)
                    continue;

                var ctb = (((by << 2) >> sps.CtbLog2SizeY) * sps.PicWidthInCtbsY) + ((bx << 2) >> sps.CtbLog2SizeY);
                var references = SliceReferences[sliceIndex[ctb]];
                if (references is null)
                    continue;

                ref var target = ref collocated[((by >> 2) * stride) + (bx >> 2)];
                target.Flags = m.PredFlags;
                target.Mv0X = m.Mv0X;
                target.Mv0Y = m.Mv0Y;
                target.Mv1X = m.Mv1X;
                target.Mv1Y = m.Mv1Y;
                if (m.Uses(0))
                {
                    target.RefPoc0 = references.GetPoc(0, m.RefIdx0);
                    target.Flags |= (byte)(references.IsLongTerm(0, m.RefIdx0) ? 1 << HevcCollocatedMotion.LongTermShift : 0);
                }

                if (m.Uses(1))
                {
                    target.RefPoc1 = references.GetPoc(1, m.RefIdx1);
                    target.Flags |= (byte)(references.IsLongTerm(1, m.RefIdx1) ? 2 << HevcCollocatedMotion.LongTermShift : 0);
                }
            }
        }
    }

    public void BeginPicture()
    {
        _cuFlags.Span.Clear();
        _qpY.Span.Clear();
        _intraPredModeY.Span.Clear();
        _edgeFlags.Span.Clear();
        _sliceIndex.Span.Clear();
        _sao.Span.Clear();
        Slices.Clear();
        SliceReferences.Clear();
        HasMotion = false;
        NextCtbAddrInTs = 0;
        LastQpY = 0;
    }

    public void ClearCodingTreeBlocks(HevcPictureLayout layout, int first, int end)
    {
        var sps = layout.Sps;
        var minCbs = 1 << (sps.CtbLog2SizeY - MinCbLog2SizeY);
        var blocks = 1 << (sps.CtbLog2SizeY - 2);
        var ctbAddrTsToRs = layout.CtbAddrTsToRs;
        var cuFlags = _cuFlags.Span;
        var qpY = _qpY.Span;
        var intraPredModeY = _intraPredModeY.Span;
        var edgeFlags = _edgeFlags.Span;
        var motion = Motion;
        for (var ctbAddrInTs = first; ctbAddrInTs < end; ctbAddrInTs++)
        {
            var ctbAddrInRs = ctbAddrTsToRs[ctbAddrInTs];
            var rx = ctbAddrInRs % sps.PicWidthInCtbsY;
            var ry = ctbAddrInRs / sps.PicWidthInCtbsY;
            _sliceIndex.Span[ctbAddrInRs] = 0;
            _sao.Span.Slice(ctbAddrInRs * SaoValuesPerCtb, SaoValuesPerCtb).Clear();
            for (var y = 0; y < minCbs; y++)
            {
                var index = (((ry * minCbs) + y) * WidthInMinCbs) + (rx * minCbs);
                cuFlags.Slice(index, minCbs).Clear();
                qpY.Slice(index, minCbs).Clear();
            }

            for (var y = 0; y < blocks; y++)
            {
                var index = (((ry * blocks) + y) * WidthIn4x4) + (rx * blocks);
                intraPredModeY.Slice(index, blocks).Clear();
                edgeFlags.Slice(index, blocks).Clear();
                if (!motion.IsEmpty)
                {
                    motion.Slice(index, blocks).Clear();
                }
            }
        }
    }

    public void Dispose()
    {
        _cuFlags.Dispose();
        _qpY.Dispose();
        _intraPredModeY.Dispose();
        _edgeFlags.Dispose();
        _sliceIndex.Dispose();
        _sao.Dispose();
        _motion?.Dispose();
        _motion = null;
    }
}
