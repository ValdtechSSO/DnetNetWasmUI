// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class Vp8Planes : IDisposable
{
    private PooledBuffer? _y;
    private PooledBuffer? _u;
    private PooledBuffer? _v;

    private Vp8Planes(int width, int height, int rows, PooledBuffer y, PooledBuffer u, PooledBuffer v)
    {
        Width = width;
        Height = height;
        Rows = rows;
        YStride = GetLumaStride(width);
        UVStride = YStride / 2;
        _y = y;
        _u = u;
        _v = v;
    }

    public int Width { get; }

    public int Height { get; }

    public int YStride { get; }

    public int UVStride { get; }

    public int Rows { get; }

    public Span<byte> Y => Get(_y).AsSpan(0, YStride * Rows);

    public Span<byte> U => Get(_u).AsSpan(0, UVStride * (Rows / 2));

    public Span<byte> V => Get(_v).AsSpan(0, UVStride * (Rows / 2));

    public int PaddedHeight => ((Height + 15) >> 4) * 16;

    public static Vp8Planes Create(AllocationScope scope, int width, int height)
        => Create(scope, width, height, ((height + 15) >> 4) * 16);

    public static Vp8Planes Create(AllocationScope scope, int width, int height, int rows)
    {
        ArgumentNullException.ThrowIfNull(scope);
        var stride = (long)GetLumaStride(width);
        var lumaLength = stride * rows;
        if (lumaLength > CheckedSizes.MaxBufferLength)
            throw CheckedSizes.CreateOverflowException(scope.Limits);

        var chromaLength = (int)(lumaLength / 4);
        PooledBuffer? y = null;
        PooledBuffer? u = null;
        try
        {
            y = scope.Rent((int)lumaLength, AllocationKind.DecoderState);
            u = scope.Rent(chromaLength, AllocationKind.DecoderState);
            var v = scope.Rent(chromaLength, AllocationKind.DecoderState);
            return new Vp8Planes(width, height, rows, y, u, v);
        }
        catch
        {
            y?.Dispose();
            u?.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        _y?.Dispose();
        _u?.Dispose();
        _v?.Dispose();
        _y = _u = _v = null;
    }

    // The width padded to whole macroblocks, plus 16 bytes when that is a multiple of 32: rows 2^k bytes apart map to the same
    // cache sets, and the window of Vp8Decoder.DecodeRows moves its rows by a multiple of 4096 bytes
    private static int GetLumaStride(int width)
    {
        var padded = ((width + 15) >> 4) * 16;
        return (padded & 31) == 0 ? padded + 16 : padded;
    }

    private static byte[] Get(PooledBuffer? buffer) => buffer?.RawBuffer ?? throw new ObjectDisposedException(nameof(Vp8Planes));
}
