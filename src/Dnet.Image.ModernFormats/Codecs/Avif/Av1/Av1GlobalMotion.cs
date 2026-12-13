// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Dnet.Image.ModernFormats.Codecs;

[StructLayout(LayoutKind.Auto)]
internal struct Av1GlobalMotion
{
    public InlineArray8<InlineArray6<int>> Parameters;
    public InlineArray8<byte> Types;

    public static Av1GlobalMotion Identity
    {
        get
        {
            var result = default(Av1GlobalMotion);
            for (var reference = Av1Constants.LastFrame; reference <= Av1Constants.AltrefFrame; reference++)
            {
                result.Types[reference] = Av1Constants.Identity;
                result.Parameters[reference][2] = 1 << Av1Constants.WarpedmodelPrecBits;
                result.Parameters[reference][5] = 1 << Av1Constants.WarpedmodelPrecBits;
            }

            return result;
        }
    }
}
