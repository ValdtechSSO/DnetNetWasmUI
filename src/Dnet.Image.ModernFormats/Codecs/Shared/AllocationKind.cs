// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal enum AllocationKind
{
    ImagePixels = 0,

    DecoderState = 1,

    CompositorState = 2,

    RestorePreviousState = 3,

    Temporary = 4,

    Metadata = 5,
}
