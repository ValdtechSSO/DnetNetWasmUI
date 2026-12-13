// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Buffers.Binary;

namespace Dnet.Image.ModernFormats.Codecs;

internal ref struct HeifBoxReader
{
    private readonly ReadOnlySpan<byte> _data;
    private int _position;

    public HeifBoxReader(ReadOnlySpan<byte> data, HeifCodecBinding binding)
    {
        _data = data;
        Binding = binding;
    }

    public HeifCodecBinding Binding { get; }

    public readonly ReadOnlySpan<byte> Data => _data;

    public readonly int Position => _position;

    public readonly int Remaining => _data.Length - _position;

    public readonly bool IsEnd => _position >= _data.Length;

    public byte ReadByte() => ReadBytes(1)[0];

    public ushort ReadUInt16() => BinaryPrimitives.ReadUInt16BigEndian(ReadBytes(2));

    public uint ReadUInt32() => BinaryPrimitives.ReadUInt32BigEndian(ReadBytes(4));

    public int ReadInt32() => BinaryPrimitives.ReadInt32BigEndian(ReadBytes(4));

    public ulong ReadUInt64() => BinaryPrimitives.ReadUInt64BigEndian(ReadBytes(8));

    public ulong ReadUInt(int size) => size switch
    {
        0 => 0,
        2 => ReadUInt16(),
        4 => ReadUInt32(),
        8 => ReadUInt64(),
        _ => throw Binding.Invalid("a field has a size that is not allowed."),
    };

    public ReadOnlySpan<byte> ReadBytes(int count)
    {
        if (count < 0 || count > Remaining)
            throw Binding.Invalid("a box is too short for its content.");

        var result = _data.Slice(_position, count);
        _position += count;
        return result;
    }

    public ReadOnlySpan<byte> ReadCString()
    {
        var remaining = _data[_position..];
        var length = remaining.IndexOf((byte)0);
        if (length < 0)
            throw Binding.Invalid("a string is not terminated.");

        _position += length + 1;
        return remaining[..length];
    }

    public (int Version, uint Flags) ReadFullBoxHeader()
    {
        var value = ReadUInt32();
        return ((int)(value >> 24), value & 0xFFFFFF);
    }

    public bool TryReadBox(out uint type, out int payloadOffset, out HeifBoxReader payload)
    {
        if (IsEnd)
        {
            type = 0;
            payloadOffset = 0;
            payload = default;
            return false;
        }

        var start = _position;
        ulong size = ReadUInt32();
        type = ReadUInt32();
        if (size is 1)
        {
            size = ReadUInt64();
        }
        else if (size is 0)
        {
            // The box extends to the end of its container
            size = (ulong)(_data.Length - start);
        }

        if (type is HeifFormat.Uuid)
            ReadBytes(16);

        var headerLength = _position - start;
        if (size < (ulong)headerLength || size > (ulong)(_data.Length - start))
            throw Binding.Invalid($"the box '{HeifFormat.ToText(type)}' has a size that is not valid.");

        payloadOffset = _position;
        var payloadLength = (int)size - headerLength;
        payload = new HeifBoxReader(_data.Slice(_position, payloadLength), Binding);
        _position += payloadLength;
        return true;
    }
}
