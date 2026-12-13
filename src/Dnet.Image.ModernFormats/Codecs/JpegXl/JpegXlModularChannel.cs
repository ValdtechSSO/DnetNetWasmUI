// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class JpegXlModularChannel : IDisposable
{
    private Av1PooledArray<int>? _data;

    public JpegXlModularChannel(int width, int height, int horizontalShift, int verticalShift)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(width);
        ArgumentOutOfRangeException.ThrowIfNegative(height);
        Width = width;
        Height = height;
        HorizontalShift = horizontalShift;
        VerticalShift = verticalShift;
    }

    public int Width { get; private set; }

    public int Height { get; private set; }

    public int HorizontalShift { get; set; }

    public int VerticalShift { get; set; }

    public bool IsEmpty => Width == 0 || Height == 0;

    public Span<int> Samples => _data is null ? default : _data.Span;

    public Span<int> GetRow(int y) => Samples.Slice(y * Width, Width);

    public void Resize(int width, int height)
    {
        if (_data is not null)
            throw new InvalidOperationException("The channel is already allocated.");

        Width = width;
        Height = height;
    }

    public void Allocate(AllocationScope scope)
    {
        _data ??= Av1PooledArray<int>.Rent(scope, (long)Width * Height, clear: true);
    }

    public void TakeFrom(JpegXlModularChannel other)
    {
        ArgumentNullException.ThrowIfNull(other);
        _data?.Dispose();
        _data = other._data;
        other._data = null;
        Width = other.Width;
        Height = other.Height;
        HorizontalShift = other.HorizontalShift;
        VerticalShift = other.VerticalShift;
    }

    public void Dispose()
    {
        _data?.Dispose();
        _data = null;
    }
}
