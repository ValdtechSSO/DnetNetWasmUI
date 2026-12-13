// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class PooledPayloadWriter : IDisposable
{
    private const int InitialCapacity = 4096;

    private readonly AllocationScope _scope;
    private PooledBuffer? _buffer;
    private bool _disposed;

    public PooledPayloadWriter(AllocationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        _scope = scope;
    }

    public int Length { get; private set; }

    public ReadOnlyMemory<byte> WrittenMemory
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _buffer is null ? default : _buffer.RawBuffer.AsMemory(0, Length);
        }
    }

    public Span<byte> WrittenSpan
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _buffer is null ? default : _buffer.RawBuffer.AsSpan(0, Length);
        }
    }

    public void Write(byte value)
    {
        Ensure(1);
        _buffer!.RawBuffer[Length++] = value;
    }

    public void Write(ReadOnlySpan<byte> data)
    {
        Ensure(data.Length);
        data.CopyTo(_buffer!.RawBuffer.AsSpan(Length));
        Length += data.Length;
    }

    public void WriteZeros(int count)
    {
        Ensure(count);
        _buffer!.RawBuffer.AsSpan(Length, count).Clear();
        Length += count;
    }

    public void Reset()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        Length = 0;
    }

    public void Truncate(int length)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(length, Length);
        Length = length;
    }

    public void PropagateCarry(int index)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var data = _buffer!.RawBuffer;
        while (index >= 0 && data[index] == byte.MaxValue)
        {
            data[index] = 0;
            index--;
        }

        if (index >= 0)
        {
            data[index]++;
        }
    }

    public void Dispose()
    {
        _disposed = true;
        _buffer?.Dispose();
        _buffer = null;
    }

    private void Ensure(int count)
    {
        if (_buffer is not null && _buffer.Capacity - Length >= count)
            return;

        // A write after Dispose would rent a buffer that nothing returns
        ObjectDisposedException.ThrowIf(_disposed, this);

        var required = (long)Length + count;
        if (required > CheckedSizes.MaxBufferLength)
            throw CheckedSizes.CreateOverflowException(_scope.Limits);

        var capacity = Math.Min(CheckedSizes.MaxBufferLength, Math.Max(required, Math.Max(InitialCapacity, (long)(_buffer?.Capacity ?? 0) * 2)));
        var larger = _scope.Rent((int)capacity, AllocationKind.Temporary, clear: false);
        if (_buffer is not null)
        {
            _buffer.RawBuffer.AsSpan(0, Length).CopyTo(larger.RawBuffer);
            _buffer.Dispose();
        }

        _buffer = larger;
    }
}
