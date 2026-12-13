// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed record HevcAlphaChannelInfo(bool CancelFlag, int UseIdc, int BitDepth, int TransparentValue, int OpaqueValue, bool IncrFlag, bool ClipFlag, bool ClipTypeFlag);
