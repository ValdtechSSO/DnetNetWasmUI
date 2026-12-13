// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Runtime.InteropServices;

namespace Dnet.Image.ModernFormats.Codecs;

[StructLayout(LayoutKind.Sequential, Pack = 4)]
internal struct HevcCollocatedMotion
{
    public const int LongTermShift = 2;

    public int RefPoc0;
    public int RefPoc1;
    public short Mv0X;
    public short Mv0Y;
    public short Mv1X;
    public short Mv1Y;

    public byte Flags;
}
