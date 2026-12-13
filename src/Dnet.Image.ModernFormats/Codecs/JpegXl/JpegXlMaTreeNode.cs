// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Runtime.InteropServices;

namespace Dnet.Image.ModernFormats.Codecs;

[StructLayout(LayoutKind.Sequential)]
internal struct JpegXlMaTreeNode
{
    public int Property;

    public int ValueOrOffset;

    public int LeftOrContext;

    public int RightOrPredictor;

    public int Multiplier;

    public readonly bool IsLeaf => Property < 0;
}
