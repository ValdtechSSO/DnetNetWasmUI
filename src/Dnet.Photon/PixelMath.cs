using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Wasm;

namespace Dnet.Photon;

internal static class PixelMath
{
    // One vector covers four complete RGBA pixels. The caller handles the tail.
    internal static int Adjust(Span<byte> pixels, int red, int green, int blue)
    {
        if (!PackedSimd.IsSupported) return 0;
        var blocks = MemoryMarshal.Cast<byte, Vector128<byte>>(pixels);
        var add = Vector128.Create(Positive(red, green, blue)).AsByte();
        var subtract = Vector128.Create(Positive(-red, -green, -blue)).AsByte();
        for (var i = 0; i < blocks.Length; i++)
            blocks[i] = PackedSimd.SubtractSaturate(PackedSimd.AddSaturate(blocks[i], add), subtract);
        return blocks.Length * 16;
    }

    private static uint Positive(int r, int g, int b) =>
        (uint)(Math.Clamp(r, 0, 255) | Math.Clamp(g, 0, 255) << 8 | Math.Clamp(b, 0, 255) << 16);
}
