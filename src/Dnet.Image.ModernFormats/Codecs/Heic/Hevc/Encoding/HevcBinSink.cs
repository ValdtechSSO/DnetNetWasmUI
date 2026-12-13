// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class HevcBinSink
{
    public HevcCabacEncoder Encoder { get; } = new();

    public HevcBinSinkMode Mode { get; set; }

    public long Rate { get; set; }

    public bool AdaptsContexts { get; set; } = true;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void EncodeDecision(ref byte context, int binVal)
    {
        switch (Mode)
        {
            case HevcBinSinkMode.Cost:
                Rate += HevcCost.GetBinCost(context, binVal);
                if (AdaptsContexts)
                {
                    HevcCabacEncoder.UpdateContext(ref context, binVal);
                }

                break;

            case HevcBinSinkMode.Encode:
                Encoder.EncodeDecision(ref context, binVal);
                break;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void EncodeBypass(int binVal)
    {
        switch (Mode)
        {
            case HevcBinSinkMode.Cost:
                Rate += HevcCost.Scale;
                break;

            case HevcBinSinkMode.Encode:
                Encoder.EncodeBypass(binVal);
                break;
        }
    }

    public void EncodeBypassBits(uint value, int count)
    {
        switch (Mode)
        {
            case HevcBinSinkMode.Cost:
                Rate += HevcCost.GetBypassCost(count);
                break;

            case HevcBinSinkMode.Encode:
                Encoder.EncodeBypassBits(value, count);
                break;
        }
    }

    public void EncodeExpGolomb(uint value, int k)
    {
        Debug.Assert(k is >= 0 and < 31 && value < 1u << 31);
        switch (Mode)
        {
            case HevcBinSinkMode.Cost:
                Rate += HevcCost.GetExpGolombCost(value, k);
                break;

            case HevcBinSinkMode.Encode:
                // Equation 9-13
                while (value >= 1u << k)
                {
                    Encoder.EncodeBypass(1);
                    value -= 1u << k;
                    k++;
                }

                Encoder.EncodeBypass(0);
                Encoder.EncodeBypassBits(value, k);
                break;
        }
    }

    public void EncodeTerminate(int binVal)
    {
        switch (Mode)
        {
            case HevcBinSinkMode.Cost:
                Rate += HevcCost.GetTerminateCost(binVal);
                break;

            case HevcBinSinkMode.Encode:
                Encoder.EncodeTerminate(binVal);
                break;
        }
    }
}
