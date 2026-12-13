// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal abstract class HeifCodecBinding
{
    public abstract ImageFormat Format { get; }

    public abstract string Name { get; }

    public abstract string CodecName { get; }

    public abstract uint ConfigurationBoxType { get; }

    public virtual HeifContainerFeatures ContainerFeatures => HeifContainerFeatures.None;

    public bool Supports(HeifContainerFeatures feature) => (ContainerFeatures & feature) == feature;

    public virtual int MaxReorderedSamples => 0;

    public virtual bool HasCositedChromaColumns => false;

    public InvalidImageContentException Invalid(string message) => new($"The {Name} file is invalid: " + message, Format);

    public UnsupportedImageFeatureException Unsupported(string message, string feature) => new(message, Format, feature);

    public abstract bool IsImageBrand(uint brand);

    public abstract bool IsSequenceBrand(uint brand);

    public abstract bool IsCodedItemType(uint type);

    public abstract bool IsSampleEntryType(uint type);

    public abstract bool IsAlphaAuxiliaryType(ReadOnlySpan<byte> auxiliaryType);

    public abstract PixelFormat GetDefaultPixelFormat(bool isMonochrome, bool hasAlpha, int bitDepth);

    public abstract HeifSampleFormat ReadConfigurationRecord(ref HeifBoxReader reader);

    public abstract bool TryReadItemProperty(uint type, ref HeifBoxReader reader, bool isCodedItem, HeifCodedImage image);

    public virtual bool NeedsConfigurationRecord => false;

    public abstract bool? TryLocateBitstreamHeader(ReadOnlySpan<byte> configuration, ReadOnlySpan<byte> data, out int end);

    public abstract HeifBitstreamFormat ReadBitstreamFormat(AllocationScope scope, ReadOnlySpan<byte> configuration, ReadOnlySpan<byte> data, int operatingPoint);

    public abstract HeifDecodeObserver CreateDecodeObserver(ImageDecodeRequest request, ImageCodecContext context);
}
