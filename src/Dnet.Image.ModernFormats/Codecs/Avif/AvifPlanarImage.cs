// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class AvifPlanarImage : HeifPlanarImage
{
    private readonly Av1Plane?[] _planes = new Av1Plane?[3];
    private Av1FrameBuffer? _frame;

    private AvifPlanarImage(Av1SequenceHeader sequence, int width, int height)
    {
        Sequence = sequence;
        Format = AvifBinding.ToBitstreamFormat(sequence);
        Width = width;
        Height = height;
    }

    public Av1SequenceHeader Sequence { get; }

    public override HeifBitstreamFormat Format { get; }

    public override int Width { get; }

    public override int Height { get; }

    public static AvifPlanarImage FromFrame(Av1FrameBuffer frame)
    {
        var plane = frame.GetPlane(0);
        var image = new AvifPlanarImage(frame.Sequence, plane.Width, plane.Height) { _frame = frame };
        frame.AddReference();
        return image;
    }

    public static AvifPlanarImage Create(AllocationScope scope, Av1SequenceHeader sequence, int width, int height)
    {
        var image = new AvifPlanarImage(sequence, width, height);
        try
        {
            for (var plane = 0; plane < sequence.PlaneCount; plane++)
            {
                var subX = plane > 0 ? sequence.SubsamplingX : 0;
                var subY = plane > 0 ? sequence.SubsamplingY : 0;
                image._planes[plane] = Av1Plane.Create(scope, (width + subX) >> subX, (height + subY) >> subY, alignment: 1);
            }
        }
        catch
        {
            image.Dispose();
            throw;
        }

        return image;
    }

    public override Av1Plane GetPlane(int plane) => _frame?.GetPlane(plane) ?? _planes[plane] ?? throw new ObjectDisposedException(nameof(AvifPlanarImage));

    protected override void Dispose(bool disposing)
    {
        if (!disposing)
            return;

        _frame?.Release();
        _frame = null;
        for (var i = 0; i < _planes.Length; i++)
        {
            _planes[i]?.Dispose();
            _planes[i] = null;
        }
    }
}
