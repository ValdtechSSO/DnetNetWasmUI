// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Runtime.InteropServices;

namespace Dnet.Image.ModernFormats.Codecs;

[StructLayout(LayoutKind.Auto)]
internal readonly record struct JpegXlChannelBlending(int Mode, int AlphaChannel, bool Clamp)
{
    public const int ModeNone = 0;

    public const int ModeReplace = 1;

    public const int ModeAdd = 2;

    public const int ModeMultiply = 3;

    public const int ModeBlendAbove = 4;

    public const int ModeBlendBelow = 5;

    public const int ModeAddWeightedAbove = 6;

    public const int ModeAddWeightedBelow = 7;

    public const int ModeCount = 8;

    public bool UsesAlpha => Mode is ModeBlendAbove or ModeBlendBelow or ModeAddWeightedAbove or ModeAddWeightedBelow;

    public static JpegXlChannelBlending FromFrame(JpegXlBlendingInfo info)
    {
        var mode = info.Mode switch
        {
            JpegXlBlendingInfo.ModeAdd => ModeAdd,
            JpegXlBlendingInfo.ModeBlend => ModeBlendAbove,
            JpegXlBlendingInfo.ModeMulAdd => ModeAddWeightedAbove,
            JpegXlBlendingInfo.ModeMul => ModeMultiply,
            _ => ModeReplace,
        };

        return new JpegXlChannelBlending(mode, info.AlphaChannel, info.Clamp);
    }
}
