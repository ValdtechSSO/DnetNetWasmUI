// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class HevcRbspBuffer : IDisposable
{
    private readonly AllocationScope _scope;
    private PooledBuffer? _bytes;
    private Av1PooledArray<int>? _removed;
    private int _removedCount;
    private byte[] _array = [];
    private int _offset;
    private int _length;

    public HevcRbspBuffer(AllocationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        _scope = scope;
    }

    private static ReadOnlySpan<byte> EmulationPrevention => [0, 0, 3];

    public byte[] Array => _array;

    public int Offset => _offset;

    public int Length => _length;

    public int EmulationPreventionByteCount => _removedCount;

    public ReadOnlySpan<byte> Span => _array.AsSpan(_offset, _length);

    public void Load(byte[] data, int offset, int length)
    {
        ArgumentNullException.ThrowIfNull(data);
        var payload = data.AsSpan(offset, length);
        _removedCount = CountEmulationPreventionBytes(payload);
        if (_removedCount is 0)
        {
            _array = data;
            _offset = offset;
            _length = length;
            return;
        }

        var buffer = Unescape(payload);
        _array = buffer.RawBuffer;
        _offset = 0;
        _length = length - _removedCount;
    }

    public ReadOnlySpan<byte> Load(ReadOnlySpan<byte> payload)
    {
        _array = [];
        _offset = 0;
        _length = 0;
        _removedCount = CountEmulationPreventionBytes(payload);
        if (_removedCount is 0)
            return payload;

        var buffer = Unescape(payload);
        return buffer.RawBuffer.AsSpan(0, payload.Length - _removedCount);
    }

    public int FromSourceOffset(int sourceOffset)
    {
        if (_removedCount is 0)
            return sourceOffset;

        // removed[i] is the number of payload bytes before the emulation prevention byte i, which is the byte
        // removed[i] + i of the source: the positions are increasing
        var removed = _removed!.Span[.._removedCount];
        var low = 0;
        var high = removed.Length;
        while (low < high)
        {
            var middle = (low + high) >>> 1;
            if (removed[middle] + middle < sourceOffset)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return sourceOffset - low;
    }

    public int ToSourceOffset(int offset)
    {
        if (_removedCount is 0)
            return offset;

        // The emulation prevention bytes that precede the byte of the payload: those with removed[i] <= offset
        var removed = _removed!.Span[.._removedCount];
        var low = 0;
        var high = removed.Length;
        while (low < high)
        {
            var middle = (low + high) >>> 1;
            if (removed[middle] <= offset)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return offset + low;
    }

    private static int CountEmulationPreventionBytes(ReadOnlySpan<byte> payload)
    {
        var count = 0;
        while (true)
        {
            var index = payload.IndexOf(EmulationPrevention);
            if (index < 0)
                return count;

            count++;
            payload = payload[(index + 3)..];
        }
    }

    private PooledBuffer Unescape(ReadOnlySpan<byte> payload)
    {
        var length = payload.Length - _removedCount;
        if (_bytes is null || _bytes.Length < length)
        {
            _bytes?.Dispose();
            _bytes = null;
            _bytes = _scope.Rent(length, AllocationKind.DecoderState, clear: false);
        }

        if (_removed is null || _removed.Length < _removedCount)
        {
            _removed?.Dispose();
            _removed = null;
            _removed = Av1PooledArray<int>.Rent(_scope, _removedCount, clear: false);
        }

        var destination = _bytes.RawBuffer.AsSpan(0, length);
        var removed = _removed.Span;
        var written = 0;
        for (var i = 0; i < _removedCount; i++)
        {
            // The two zero bytes are part of the payload; the byte equal to 3 that follows them is not
            var index = payload.IndexOf(EmulationPrevention);
            payload[..(index + 2)].CopyTo(destination[written..]);
            written += index + 2;
            removed[i] = written;
            payload = payload[(index + 3)..];
        }

        payload.CopyTo(destination[written..]);
        return _bytes;
    }

    public void Dispose()
    {
        _bytes?.Dispose();
        _bytes = null;
        _removed?.Dispose();
        _removed = null;
        _array = [];
        _offset = 0;
        _length = 0;
        _removedCount = 0;
    }
}
