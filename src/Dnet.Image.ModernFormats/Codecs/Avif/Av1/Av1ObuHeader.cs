// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal readonly record struct Av1ObuHeader(int Type, bool HasExtension, int TemporalId, int SpatialId, int HeaderLength, int PayloadLength)
{
    public const int MaxSpatialId = 3;

    public int TotalLength => HeaderLength + PayloadLength;

    public static Av1ObuHeader Read(ReadOnlySpan<byte> data)
    {
        var reader = new Av1BitReader(data);
        if (reader.ReadFlag())
            throw Av1Errors.Invalid("the forbidden bit of an OBU header is set.");

        var type = (int)reader.ReadBits(4);
        var hasExtension = reader.ReadFlag();
        var hasSizeField = reader.ReadFlag();
        reader.ReadBits(1); // obu_reserved_1bit: ignored by decoders

        var temporalId = 0;
        var spatialId = 0;
        if (hasExtension)
        {
            temporalId = (int)reader.ReadBits(3);
            spatialId = (int)reader.ReadBits(2);
            reader.ReadBits(3); // extension_header_reserved_3bits: ignored by decoders
        }

        long payloadLength;
        if (hasSizeField)
        {
            payloadLength = reader.ReadLeb128();
        }
        else
        {
            payloadLength = data.Length - reader.BytePosition;
        }

        var headerLength = reader.BytePosition;
        if (payloadLength > data.Length - headerLength)
            throw Av1Errors.Truncated();

        return new Av1ObuHeader(type, hasExtension, temporalId, spatialId, headerLength, (int)payloadLength);
    }

    public bool IsOutsideOperatingPoint(int operatingPointIdc, int maxSpatialLayer = MaxSpatialId)
    {
        if (Type is Av1Constants.ObuSequenceHeader or Av1Constants.ObuTemporalDelimiter || operatingPointIdc is 0 || !HasExtension)
            return false;

        var inTemporalLayer = ((operatingPointIdc >> TemporalId) & 1) is not 0;
        var inSpatialLayer = ((operatingPointIdc >> (SpatialId + 8)) & 1) is not 0;
        return !inTemporalLayer || !inSpatialLayer || SpatialId > maxSpatialLayer;
    }
}
