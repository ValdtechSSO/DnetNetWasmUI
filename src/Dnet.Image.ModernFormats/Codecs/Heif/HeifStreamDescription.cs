// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal abstract class HeifStreamDescription
{
    public abstract int PlaneCount { get; }

    public abstract int BitDepth { get; }

    public virtual Size? OutputSize => null;

    public virtual void RecordCodedPicture(int length)
    {
    }

    public abstract void WriteConfigurationBox(HeifBoxWriter writer);
}
