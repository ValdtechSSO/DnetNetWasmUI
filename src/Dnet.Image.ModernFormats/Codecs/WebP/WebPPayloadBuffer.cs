// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class WebPPayloadBuffer : IDisposable
{
    private const int InitialCapacity = 64 * 1024;

    private readonly AllocationScope _scope;
    private readonly long _declaredLength;
    private PooledBuffer? _buffer;

    public WebPPayloadBuffer(AllocationScope scope, long declaredLength)
    {
        ArgumentNullException.ThrowIfNull(scope);
        if (declaredLength > CheckedSizes.MaxBufferLength)
            throw CheckedSizes.CreateOverflowException(scope.Limits);

        _scope = scope;
        _declaredLength = declaredLength;
    }

    public int Length { get; private set; }

    public long DeclaredLength => _declaredLength;

    public bool IsComplete => Length == _declaredLength;

    public byte[] Data => _buffer?.RawBuffer ?? [];

    public ReadOnlySpan<byte> Span => Data.AsSpan(0, Length);

    public void Append(ReadOnlySpan<byte> data)
    {
        if (data.Length > _declaredLength - Length)
            throw new InvalidOperationException("The payload exceeds its declared length.");

        var required = Length + data.Length;
        if (_buffer is null || _buffer.Capacity < required)
        {
            var capacity = Math.Min(_declaredLength, Math.Max(required, Math.Max(InitialCapacity, (long)(_buffer?.Capacity ?? 0) * 2)));
            var larger = _scope.Rent((int)capacity, AllocationKind.DecoderState, clear: false);
            if (_buffer is not null)
            {
                _buffer.RawBuffer.AsSpan(0, Length).CopyTo(larger.RawBuffer);
                _buffer.Dispose();
            }

            _buffer = larger;
        }

        data.CopyTo(_buffer.RawBuffer.AsSpan(Length));
        Length = required;
    }

    public void Dispose()
    {
        _buffer?.Dispose();
        _buffer = null;
    }
}
