// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal static class Av1ObuWriter
{
    public static void Write(PooledPayloadWriter output, int type, ReadOnlySpan<byte> payload)
    {
        WriteHeader(output, type, payload.Length);
        output.Write(payload);
    }

    public static void WriteHeader(PooledPayloadWriter output, int type, int payloadLength)
    {
        var writer = new Av1BitWriter(output);
        writer.WriteBits(0, 1); // obu_forbidden_bit
        writer.WriteBits((uint)type, 4);
        writer.WriteBits(0, 1); // obu_extension_flag
        writer.WriteBits(1, 1); // obu_has_size_field
        writer.WriteBits(0, 1); // obu_reserved_1bit
        writer.WriteLeb128((uint)payloadLength);
    }

    public static void WriteTemporalDelimiter(PooledPayloadWriter output) => WriteHeader(output, Av1Constants.ObuTemporalDelimiter, 0);
}
