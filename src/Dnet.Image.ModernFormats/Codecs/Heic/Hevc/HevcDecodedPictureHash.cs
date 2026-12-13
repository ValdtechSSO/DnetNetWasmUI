// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class HevcDecodedPictureHash
{
    public const int Md5 = 0;
    public const int Crc = 1;
    public const int Checksum = 2;

    private readonly byte[] _md5;
    private readonly uint[] _values;

    public HevcDecodedPictureHash(int hashType, int componentCount, byte[] md5, uint[] values)
    {
        HashType = hashType;
        ComponentCount = componentCount;
        _md5 = md5;
        _values = values;
    }

    public int HashType { get; }

    public int ComponentCount { get; }

    public ReadOnlySpan<byte> GetMd5(int cIdx) => _md5.AsSpan(cIdx * 16, 16);

    public uint GetValue(int cIdx) => _values[cIdx];
}
