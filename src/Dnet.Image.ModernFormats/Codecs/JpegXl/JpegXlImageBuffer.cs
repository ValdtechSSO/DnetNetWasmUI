// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class JpegXlImageBuffer : IDisposable
{
    private readonly Av1PooledArray<float>?[] _planes;
    private readonly int[] _strides;

    public JpegXlImageBuffer(int width, int height, int colorChannelCount, int extraChannelCount)
    {
        Width = width;
        Height = height;
        ColorChannelCount = colorChannelCount;
        _planes = new Av1PooledArray<float>?[colorChannelCount + extraChannelCount];
        _strides = new int[_planes.Length];
    }

    public int Width { get; }

    public int Height { get; }

    public int ColorChannelCount { get; }

    public int ChannelCount => _planes.Length;

    public bool IsBeforeColorTransform { get; set; }

    public void Allocate(int channel, AllocationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        _planes[channel]?.Dispose();
        _planes[channel] = null;
        _planes[channel] = Av1PooledArray<float>.Rent(scope, (long)Width * Height, clear: false);
        _strides[channel] = Width;
    }

    public void Adopt(int channel, Av1PooledArray<float> samples, int stride)
    {
        ArgumentNullException.ThrowIfNull(samples);
        ArgumentOutOfRangeException.ThrowIfLessThan(stride, Width);
        _planes[channel]?.Dispose();
        _planes[channel] = samples;
        _strides[channel] = stride;
    }

    public Span<float> GetRow(int channel, int y, int rowCount)
    {
        if (_strides[channel] != Width)
            throw new InvalidOperationException("The rows of the channel do not follow each other.");

        return _planes[channel]!.Span.Slice(y * Width, rowCount * Width);
    }

    public Span<float> GetRow(int channel, int y) => _planes[channel]!.Span.Slice(y * _strides[channel], Width);

    public ReadOnlySpan<float> GetPlane(int channel) => _planes[channel]!.Span;

    public int GetStride(int channel) => _strides[channel];

    public void Release(int channel)
    {
        _planes[channel]?.Dispose();
        _planes[channel] = null;
    }

    public JpegXlImageBuffer Clone(AllocationScope scope)
    {
        JpegXlImageBuffer? owned = null;
        try
        {
            var result = owned = new JpegXlImageBuffer(Width, Height, ColorChannelCount, ChannelCount - ColorChannelCount) { IsBeforeColorTransform = IsBeforeColorTransform };
            for (var c = 0; c < _planes.Length; c++)
            {
                result.Allocate(c, scope);
                for (var y = 0; y < Height; y++)
                {
                    GetRow(c, y).CopyTo(result.GetRow(c, y));
                }
            }

            owned = null;
            return result;
        }
        finally
        {
            owned?.Dispose();
        }
    }

    public void Dispose()
    {
        for (var i = 0; i < _planes.Length; i++)
        {
            _planes[i]?.Dispose();
            _planes[i] = null;
        }
    }
}
