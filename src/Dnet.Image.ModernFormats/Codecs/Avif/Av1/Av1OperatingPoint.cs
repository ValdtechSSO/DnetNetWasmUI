// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal readonly record struct Av1OperatingPoint(int Idc, int LevelIndex, int Tier, bool DecoderModelPresent);
