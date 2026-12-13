// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Dnet.Image.ModernFormats.Codecs;

[StructLayout(LayoutKind.Auto)]
internal struct Av1SegmentationFeatures
{
    private InlineArray8<byte> _enabled;
    private InlineArray8<InlineArray8<short>> _data;

    public readonly bool IsEnabled(int segmentId, int feature) => ((_enabled[segmentId] >> feature) & 1) is not 0;

    public readonly int GetData(int segmentId, int feature) => _data[segmentId][feature];

    public void Set(int segmentId, int feature, bool enabled, int data)
    {
        _enabled[segmentId] = (byte)(enabled ? _enabled[segmentId] | (1 << feature) : _enabled[segmentId] & ~(1 << feature));
        _data[segmentId][feature] = (short)data;
    }
}
