// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class Av1Plane : IDisposable
{
    private readonly Av1PooledArray<ushort> _samples;

    private Av1Plane(Av1PooledArray<ushort> samples, int width, int height, int stride, int allocatedHeight)
    {
        _samples = samples;
        Width = width;
        Height = height;
        Stride = stride;
        AllocatedHeight = allocatedHeight;
    }

    public int Width { get; }

    public int Height { get; }

    public int Stride { get; }

    public int AllocatedHeight { get; }

    public Span<ushort> Samples => _samples.Span;

    public Span<ushort> GetRow(int y) => _samples.Span.Slice(y * Stride, Width);

    public static Av1Plane Create(AllocationScope scope, int width, int height, int alignment, AllocationKind kind = AllocationKind.DecoderState)
    {
        var stride = ((long)width + alignment - 1) / alignment * alignment;
        var allocatedHeight = ((long)height + alignment - 1) / alignment * alignment;
        var samples = Av1PooledArray<ushort>.Rent(scope, stride * allocatedHeight, clear: true, kind);
        return new Av1Plane(samples, width, height, (int)stride, (int)allocatedHeight);
    }

    public void Dispose() => _samples.Dispose();
}
