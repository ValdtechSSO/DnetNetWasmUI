// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Runtime.InteropServices;

namespace Dnet.Image.ModernFormats.Codecs;

[StructLayout(LayoutKind.Auto)]
internal record struct HevcMotionChoice(bool MergeFlag, int MergeIdx, int MvdX, int MvdY, int MvpFlag);
