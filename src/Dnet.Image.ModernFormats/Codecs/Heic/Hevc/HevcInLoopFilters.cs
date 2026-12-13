// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

[Flags]
internal enum HevcInLoopFilters
{
    None = 0,

    Deblocking = 1,

    Sao = 2,

    All = Deblocking | Sao,
}
