// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal abstract class HeifPlanarImage : IDisposable
{
    public abstract HeifBitstreamFormat Format { get; }

    public abstract int Width { get; }

    public abstract int Height { get; }

    public int PlaneCount => Format.PlaneCount;

    public abstract Av1Plane GetPlane(int plane);

    public virtual Span<ushort> GetRow(int plane, int y) => GetPlane(plane).GetRow(y);

    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    protected abstract void Dispose(bool disposing);
}
