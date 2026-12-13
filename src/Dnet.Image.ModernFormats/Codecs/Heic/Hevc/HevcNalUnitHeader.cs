// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace Dnet.Image.ModernFormats.Codecs;

[StructLayout(LayoutKind.Auto)]
internal readonly struct HevcNalUnitHeader
{
    public const int Length = 2;

    private HevcNalUnitHeader(int nalUnitType, int nuhLayerId, int temporalId)
    {
        NalUnitType = nalUnitType;
        NuhLayerId = nuhLayerId;
        TemporalId = temporalId;
    }

    public int NalUnitType { get; }

    public int NuhLayerId { get; }

    public int TemporalId { get; }

    public bool IsVcl => NalUnitType <= HevcConstants.NalRsvVcl31;

    public bool IsIrap => NalUnitType is >= HevcConstants.NalBlaWLp and <= HevcConstants.NalRsvIrapVcl23;

    public bool IsIdr => NalUnitType is HevcConstants.NalIdrWRadl or HevcConstants.NalIdrNLp;

    public bool IsRasl => NalUnitType is HevcConstants.NalRaslN or HevcConstants.NalRaslR;

    public bool IsRadl => NalUnitType is HevcConstants.NalRadlN or HevcConstants.NalRadlR;

    public bool IsSubLayerNonReference => NalUnitType <= HevcConstants.NalRsvVclR15 && (NalUnitType & 1) is 0;

    public static HevcNalUnitHeader Read(ReadOnlySpan<byte> nalUnit)
    {
        if (nalUnit.Length < Length)
            throw HevcErrors.Truncated();

        var header = BinaryPrimitives.ReadUInt16BigEndian(nalUnit);
        if ((header & 0x8000) is not 0)
            throw HevcErrors.Invalid("forbidden_zero_bit is not zero.");

        var temporalIdPlus1 = header & 7;
        if (temporalIdPlus1 is 0)
            throw HevcErrors.Invalid("nuh_temporal_id_plus1 is zero.");

        return new HevcNalUnitHeader((header >> 9) & 0x3F, (header >> 3) & 0x3F, temporalIdPlus1 - 1);
    }

    public static bool TryReadNext(ReadOnlySpan<byte> data, int nalLengthSize, ref int position, out int offset, out int length)
    {
        offset = 0;
        length = 0;
        if (position >= data.Length)
            return false;

        if (data.Length - position < nalLengthSize)
            throw HevcErrors.Truncated();

        uint value = 0;
        for (var i = 0; i < nalLengthSize; i++)
        {
            value = (value << 8) | data[position + i];
        }

        var start = position + nalLengthSize;
        if (value > (uint)(data.Length - start))
            throw HevcErrors.Truncated();

        if (value < Length)
            throw HevcErrors.Invalid("a NAL unit is shorter than its header.");

        offset = start;
        length = (int)value;
        position = start + length;
        return true;
    }
}
