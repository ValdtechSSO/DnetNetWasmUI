// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Dnet.Image.ModernFormats.Codecs;

[StructLayout(LayoutKind.Auto)]
internal struct Av1LoopFilterDeltas
{
    public InlineArray8<sbyte> RefDeltas;
    public InlineArray2<sbyte> ModeDeltas;

    public static Av1LoopFilterDeltas Default
    {
        get
        {
            var deltas = default(Av1LoopFilterDeltas);
            deltas.RefDeltas[Av1Constants.IntraFrame] = 1;
            deltas.RefDeltas[Av1Constants.GoldenFrame] = -1;
            deltas.RefDeltas[Av1Constants.AltrefFrame] = -1;
            deltas.RefDeltas[Av1Constants.Altref2Frame] = -1;
            return deltas;
        }
    }
}
