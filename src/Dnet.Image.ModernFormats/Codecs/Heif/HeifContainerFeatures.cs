// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

[Flags]
internal enum HeifContainerFeatures
{
    None = 0,

    PremultipliedAlpha = 1,

    DerivedImages = 2,

    EditLists = 4,

    Fragments = 8,

    ExtendedMatrices = 16,

    SequenceOrientation = 32,

    DisplayMetadata = 64,
}
