// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal readonly ref struct Av1Scan
{
    private readonly ReadOnlySpan<byte> _narrow;
    private readonly ReadOnlySpan<ushort> _wide;

    public Av1Scan(ReadOnlySpan<byte> positions) => _narrow = positions;

    public Av1Scan(ReadOnlySpan<ushort> positions) => _wide = positions;

    public bool IsWide => !_wide.IsEmpty;

    public ReadOnlySpan<byte> Narrow => _narrow;

    public ReadOnlySpan<ushort> Wide => _wide;

    public int this[int index] => _wide.IsEmpty ? _narrow[index] : _wide[index];
}
