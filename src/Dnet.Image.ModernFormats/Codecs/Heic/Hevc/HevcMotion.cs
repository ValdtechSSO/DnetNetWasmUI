// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Runtime.InteropServices;

namespace Dnet.Image.ModernFormats.Codecs;

[StructLayout(LayoutKind.Sequential, Pack = 2)]
internal struct HevcMotion
{
    public const byte L0 = 1;

    public const byte L1 = 2;

    public const byte Bi = L0 | L1;

    public short Mv0X;
    public short Mv0Y;
    public short Mv1X;
    public short Mv1Y;
    public sbyte RefIdx0;
    public sbyte RefIdx1;
    public byte PredFlags;

    public readonly bool Uses(int list) => (PredFlags & (1 << list)) is not 0;

    public readonly int GetRefIdx(int list) => list is 0 ? RefIdx0 : RefIdx1;

    public readonly short GetMvX(int list) => list is 0 ? Mv0X : Mv1X;

    public readonly short GetMvY(int list) => list is 0 ? Mv0Y : Mv1Y;

    public void Set(int list, int refIdx, short mvX, short mvY)
    {
        PredFlags |= (byte)(1 << list);
        if (list is 0)
        {
            RefIdx0 = (sbyte)refIdx;
            Mv0X = mvX;
            Mv0Y = mvY;
        }
        else
        {
            RefIdx1 = (sbyte)refIdx;
            Mv1X = mvX;
            Mv1Y = mvY;
        }
    }

    public void Clear(int list)
    {
        PredFlags &= (byte)~(1 << list);
        if (list is 0)
        {
            RefIdx0 = 0;
            Mv0X = 0;
            Mv0Y = 0;
        }
        else
        {
            RefIdx1 = 0;
            Mv1X = 0;
            Mv1Y = 0;
        }
    }

    public static bool AreSame(in HevcMotion a, in HevcMotion b)
    {
        return a.PredFlags == b.PredFlags && a.RefIdx0 == b.RefIdx0 && a.RefIdx1 == b.RefIdx1 && a.Mv0X == b.Mv0X && a.Mv0Y == b.Mv0Y && a.Mv1X == b.Mv1X && a.Mv1Y == b.Mv1Y;
    }
}
