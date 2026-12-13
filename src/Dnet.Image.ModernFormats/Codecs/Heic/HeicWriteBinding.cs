// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class HeicWriteBinding : HeifWriteBinding
{
    public override string Name => "HEIC";

    public override uint CodedItemType => HeifFormat.Hvc1;

    public override uint SampleEntryType => HeifFormat.Hvc1;

    public override ReadOnlySpan<byte> AlphaAuxiliaryTypeToWrite => HeifFormat.HevcAlphaAuxiliaryType;

    public override void WriteFileTypeBrands(HeifBoxWriter writer, bool isSequence, HeifStreamDescription color, HeifStreamDescription? alpha)
    {
        var isMain = ((HeicStreamDescription)color).HasMainProfile;
        var imageBrand = isMain ? HeifFormat.Heic : HeifFormat.Heix;
        var sequenceBrand = isMain ? HeifFormat.Hevc : HeifFormat.Hevx;
        writer.WriteUInt32(isSequence ? sequenceBrand : imageBrand);
        writer.WriteUInt32(0);
        writer.WriteUInt32(imageBrand);
        if (isSequence)
        {
            writer.WriteUInt32(sequenceBrand);
            writer.WriteUInt32(HeifFormat.Msf1);
            writer.WriteUInt32(HeifFormat.Iso8);
        }

        writer.WriteUInt32(HeifFormat.Mif1);
        writer.WriteUInt32(HeifFormat.Miaf);
    }

    public override HeifPictureEncoder CreatePictureEncoder(AllocationScope scope, in HeifPictureSettings settings) => new HeicPictureEncoder(scope, settings);
}
