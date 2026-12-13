// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed record HevcMasteringDisplayColourVolume(
    ushort DisplayPrimariesX0,
    ushort DisplayPrimariesY0,
    ushort DisplayPrimariesX1,
    ushort DisplayPrimariesY1,
    ushort DisplayPrimariesX2,
    ushort DisplayPrimariesY2,
    ushort WhitePointX,
    ushort WhitePointY,
    uint MaxDisplayMasteringLuminance,
    uint MinDisplayMasteringLuminance);
