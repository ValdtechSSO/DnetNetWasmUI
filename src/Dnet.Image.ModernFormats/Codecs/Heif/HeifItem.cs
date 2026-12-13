// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class HeifItem
{
    public HeifItem(uint id)
    {
        Id = id;
    }

    public uint Id { get; }

    public uint Type { get; set; }

    public bool IsHidden { get; set; }

    public bool IsXmp { get; set; }

    public int ConstructionMethod { get; set; }

    public bool HasLocation { get; set; }

    public List<(long Offset, long Length)> Extents { get; } = [];

    public List<(int Index, bool IsEssential)> Properties { get; } = [];

    public long DataLength
    {
        get
        {
            long length = 0;
            foreach (var extent in Extents)
            {
                length += extent.Length;
            }

            return length;
        }
    }
}
