// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class HevcPicture
{
    private readonly Av1Plane?[] _planes = new Av1Plane?[3];
    private int _referenceCount = 1;
    private Av1PooledArray<HevcCollocatedMotion>? _collocatedMotion;

    public HevcPicture(HevcSequenceParameterSet sps)
    {
        Sps = sps;
    }

    public HevcSequenceParameterSet Sps { get; }

    public int PlaneCount => Sps.ComponentCount;

    public int PicOrderCntVal { get; set; }

    public int AccessUnitIndex { get; set; }

    public HevcDecodedPictureHash? DecodedPictureHash { get; set; }

    public bool PicOutputFlag { get; set; }

    public bool NeededForOutput { get; set; }

    public int PicLatencyCount { get; set; }

    public bool UsedForReference { get; set; }

    public int DecodedHeight { get; private set; }

    public Av1Plane GetPlane(int index) => _planes[index] ?? throw new ObjectDisposedException(nameof(HevcPicture));

    public void Allocate(AllocationScope scope, int? decodedHeight = null)
    {
        DecodedHeight = Math.Min(decodedHeight ?? Sps.PicHeightInLumaSamples, Sps.PicHeightInLumaSamples);
        try
        {
            for (var plane = 0; plane < PlaneCount; plane++)
            {
                var subWidth = plane > 0 ? Sps.SubWidthC : 1;
                var subHeight = plane > 0 ? Sps.SubHeightC : 1;
                _planes[plane] = Av1Plane.Create(scope, Sps.PicWidthInLumaSamples / subWidth, DecodedHeight / subHeight, Sps.CtbSizeY / subWidth);
            }
        }
        catch
        {
            ReleaseBuffers();
            throw;
        }
    }

    public bool IsLongTermReference { get; set; }

    public bool IsInReferencePictureSet { get; set; }

    public int CollocatedMotionStride => (Sps.PicWidthInLumaSamples + 15) >> 4;

    public ReadOnlySpan<HevcCollocatedMotion> CollocatedMotion => _collocatedMotion is null ? default : _collocatedMotion.Span;

    public Span<HevcCollocatedMotion> AllocateCollocatedMotion(AllocationScope scope)
    {
        _collocatedMotion ??= Av1PooledArray<HevcCollocatedMotion>.Rent(scope, (long)CollocatedMotionStride * ((Sps.PicHeightInLumaSamples + 15) >> 4));
        return _collocatedMotion.Span;
    }

    public void AddReference() => _referenceCount++;

    public void Release()
    {
        if (--_referenceCount is 0)
        {
            ReleaseBuffers();
        }
    }

    private void ReleaseBuffers()
    {
        _collocatedMotion?.Dispose();
        _collocatedMotion = null;
        for (var i = 0; i < _planes.Length; i++)
        {
            _planes[i]?.Dispose();
            _planes[i] = null;
        }
    }
}
