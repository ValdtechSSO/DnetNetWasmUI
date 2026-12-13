// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class Av1PooledArray<T> : IDisposable
    where T : unmanaged
{
    private PooledBuffer? _buffer;

    // The array of the buffer, which does not change until the buffer is returned: the decoder reads the spans of its
    // arrays for every block
    private byte[]? _array;

    private Av1PooledArray(PooledBuffer buffer, int length)
    {
        _buffer = buffer;
        _array = buffer.RawBuffer;
        Length = length;
    }

    public int Length { get; }

    public Span<T> Span
    {
        get
        {
            // The array holds at least Length elements: it was rented for them
            var array = _array ?? throw new ObjectDisposedException(nameof(Av1PooledArray<>));
            return MemoryMarshal.CreateSpan(ref Unsafe.As<byte, T>(ref MemoryMarshal.GetArrayDataReference(array)), Length);
        }
    }

    public static Av1PooledArray<T> Rent(AllocationScope scope, long length, bool clear = true, AllocationKind kind = AllocationKind.DecoderState)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        // The size of the elements of the span over the buffer (Marshal.SizeOf is the marshaled size, and is slow)
        var bytes = length * Unsafe.SizeOf<T>();
        if (bytes > CheckedSizes.MaxBufferLength)
            throw CheckedSizes.CreateOverflowException(scope.Limits);

        return new Av1PooledArray<T>(scope.Rent((int)bytes, kind, clear), (int)length);
    }

    public void Dispose()
    {
        _array = null;
        _buffer?.Dispose();
        _buffer = null;
    }
}
