// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal enum ImageResourceLimitKind
{
    Unknown = 0,

    Width = 1,

    Height = 2,

    FramePixels = 3,

    Frames = 4,

    TotalPixels = 5,

    EncodedBytes = 6,

    MetadataBytes = 7,

    LiveAllocationBytes = 8,

    FontBytes = 9,

    GlyphComplexity = 10,

    TextLength = 11,

    TextGlyphs = 12,

    TextLines = 13,

    FontCollectionFaces = 14,
}
