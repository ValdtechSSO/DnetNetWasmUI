// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class HevcSeiMessages
{
    public HevcDecodedPictureHash? DecodedPictureHash { get; set; }

    public HevcMasteringDisplayColourVolume? MasteringDisplayColourVolume { get; set; }

    public HevcContentLightLevel? ContentLightLevel { get; set; }

    public HevcAlphaChannelInfo? AlphaChannelInfo { get; set; }
}
