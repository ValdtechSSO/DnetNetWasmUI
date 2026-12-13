// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal enum JpegXlCodestreamEvent
{
    None,

    ImageHeader,

    FrameHeader,

    FrameComplete,

    PayloadCheckpoint,
}
