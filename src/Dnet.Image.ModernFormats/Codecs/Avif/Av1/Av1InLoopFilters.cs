// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

[Flags]
internal enum Av1InLoopFilters
{
    None = 0,

    Deblock = 1,

    Cdef = 2,

    Restoration = 4,

    All = Deblock | Cdef | Restoration,
}
