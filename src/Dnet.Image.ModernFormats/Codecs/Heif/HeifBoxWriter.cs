// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Buffers.Binary;

namespace Dnet.Image.ModernFormats.Codecs;

internal readonly struct HeifBoxWriter
{
    private readonly PooledPayloadWriter _output;

    public HeifBoxWriter(PooledPayloadWriter output)
    {
        ArgumentNullException.ThrowIfNull(output);
        _output = output;
    }

    public int Length => _output.Length;

    public int BeginBox(uint type)
    {
        var start = _output.Length;
        WriteUInt32(0);
        WriteUInt32(type);
        return start;
    }

    public int BeginFullBox(uint type, int version, int flags)
    {
        var start = BeginBox(type);
        WriteUInt32(((uint)version << 24) | (uint)flags);
        return start;
    }

    public void EndBox(int start) => PatchUInt32(start, (uint)(_output.Length - start));

    public void WriteByte(byte value) => _output.Write(value);

    public void WriteUInt16(int value)
    {
        Span<byte> bytes = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(bytes, checked((ushort)value));
        _output.Write(bytes);
    }

    public void WriteUInt32(uint value)
    {
        Span<byte> bytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
        _output.Write(bytes);
    }

    public void WriteUInt64(ulong value)
    {
        Span<byte> bytes = stackalloc byte[8];
        BinaryPrimitives.WriteUInt64BigEndian(bytes, value);
        _output.Write(bytes);
    }

    public void WriteBytes(ReadOnlySpan<byte> value) => _output.Write(value);

    public void WriteCString(ReadOnlySpan<byte> value)
    {
        _output.Write(value);
        _output.Write(0);
    }

    public void PatchUInt32(int offset, uint value) => BinaryPrimitives.WriteUInt32BigEndian(_output.WrittenSpan[offset..], value);
}
