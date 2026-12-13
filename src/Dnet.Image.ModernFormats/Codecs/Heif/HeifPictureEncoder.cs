// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal abstract class HeifPictureEncoder : IDisposable
{
    public abstract HeifStreamDescription Description { get; }

    public abstract ReadOnlyMemory<byte> Payload { get; }

    public abstract bool IsKeyFrame { get; }

    public abstract Av1Plane GetSourcePlane(int plane);

    public abstract void BeginFrame();

    public abstract void Reset();

    public abstract bool Encode(CancellationToken cancellationToken);

    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    protected abstract void Dispose(bool disposing);
}
