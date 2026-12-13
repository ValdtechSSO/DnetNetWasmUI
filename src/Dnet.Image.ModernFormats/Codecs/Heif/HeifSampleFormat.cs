// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal readonly record struct HeifSampleFormat(int BitDepth, bool IsMonochrome, int SubsamplingX, int SubsamplingY);
