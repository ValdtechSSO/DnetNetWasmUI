// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Runtime.InteropServices;

namespace Dnet.Image.ModernFormats.Codecs;

[StructLayout(LayoutKind.Auto)]
internal readonly record struct Vp8FrameHeader(int Width, int Height, int FirstPartitionSize);
