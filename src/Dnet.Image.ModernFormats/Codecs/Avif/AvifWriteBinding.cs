// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class AvifWriteBinding : HeifWriteBinding
{
    public override string Name => "AVIF";

    public override uint CodedItemType => HeifFormat.Av01;

    public override uint SampleEntryType => HeifFormat.Av01;

    public override ReadOnlySpan<byte> AlphaAuxiliaryTypeToWrite => HeifFormat.AlphaAuxiliaryType;

    public override void WriteFileTypeBrands(HeifBoxWriter writer, bool isSequence, HeifStreamDescription color, HeifStreamDescription? alpha)
    {
        writer.WriteUInt32(isSequence ? HeifFormat.Avis : HeifFormat.Avif);
        writer.WriteUInt32(0);
        writer.WriteUInt32(HeifFormat.Avif);
        if (isSequence)
        {
            writer.WriteUInt32(HeifFormat.Avis);
            writer.WriteUInt32(HeifFormat.Msf1);
            writer.WriteUInt32(HeifFormat.Iso8);
        }

        writer.WriteUInt32(HeifFormat.Mif1);
        writer.WriteUInt32(HeifFormat.Miaf);
        if (GetProfileBrand(((AvifStreamDescription)color).Sequence, ((AvifStreamDescription?)alpha)?.Sequence) is { } brand)
            writer.WriteUInt32(brand);
    }

    public override HeifPictureEncoder CreatePictureEncoder(AllocationScope scope, in HeifPictureSettings settings) => new AvifPictureEncoder(scope, settings);

    // AV1 Image File Format specification, section 8 "Profiles": the Baseline profile holds AV1 Main profile images up to
    // level 5.1, the Advanced profile AV1 High profile images up to level 6.0
    private static uint? GetProfileBrand(Av1SequenceHeader color, Av1SequenceHeader? alpha)
    {
        var profile = Math.Max(color.Profile, alpha?.Profile ?? 0);
        var level = Math.Max(color.GetOperatingPoint(0).LevelIndex, alpha?.GetOperatingPoint(0).LevelIndex ?? 0);
        return profile switch
        {
            0 when level <= Av1Levels.Level51 => HeifFormat.MA1B,
            1 when level <= Av1Levels.Level60 => HeifFormat.MA1A,
            _ => null,
        };
    }
}
