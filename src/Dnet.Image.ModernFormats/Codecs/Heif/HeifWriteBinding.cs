// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal abstract class HeifWriteBinding
{
    public abstract string Name { get; }

    public NotSupportedException Unsupported(string message, string feature) => new(message);

    public abstract uint CodedItemType { get; }

    public abstract uint SampleEntryType { get; }

    public abstract ReadOnlySpan<byte> AlphaAuxiliaryTypeToWrite { get; }

    public abstract void WriteFileTypeBrands(HeifBoxWriter writer, bool isSequence, HeifStreamDescription color, HeifStreamDescription? alpha);

    public abstract HeifPictureEncoder CreatePictureEncoder(AllocationScope scope, in HeifPictureSettings settings);
}
