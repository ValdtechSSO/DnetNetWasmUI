// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed record HevcContentLightLevel(ushort MaxContentLightLevel, ushort MaxPicAverageLightLevel);
