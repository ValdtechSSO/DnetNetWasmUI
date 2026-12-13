// Adapted from Dnet.Image and photon-rs 0.3.3 channels.rs. Copyright 2023 Silvia O'Dwyer. Apache-2.0.
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Wasm;

namespace Dnet.Image.ModernFormats;

public sealed partial class ImageDocument16
{
    private static void CheckRgbChannel(int channel)
    {
        if ((uint)channel > 2) throw new ArgumentOutOfRangeException(nameof(channel));
    }

    private static void CheckOffset(int amount)
    {
        if (amount is < -65535 or > 65535) throw new ArgumentOutOfRangeException(nameof(amount));
    }

    /// <summary>Add a signed 16-bit sample offset to RGB channel 0, 1 or 2, saturating at both ends.</summary>
    public ImageDocument16 AlterChannel(int channel, int amount)
    {
        CheckRgbChannel(channel);
        CheckOffset(amount);
        if (amount == 0) return this;
        return ProcessFrames(Width, Height, 16, (src, dst) =>
        {
            AdjustChannels(src, dst, channel == 0 ? amount : 0, channel == 1 ? amount : 0, channel == 2 ? amount : 0);
        });
    }

    /// <summary>Adjust red in full-range sample units.</summary>
    public ImageDocument16 AlterRedChannel(int amount) => AlterChannel(0, amount);

    /// <summary>Adjust green in full-range sample units.</summary>
    public ImageDocument16 AlterGreenChannel(int amount) => AlterChannel(1, amount);

    /// <summary>Adjust blue in full-range sample units.</summary>
    public ImageDocument16 AlterBlueChannel(int amount) => AlterChannel(2, amount);

    /// <summary>Adjust two RGB channels. A repeated channel uses only the second offset.</summary>
    public ImageDocument16 AlterTwoChannels(int first, int firstAmount, int second, int secondAmount)
    {
        CheckRgbChannel(first);
        CheckRgbChannel(second);
        CheckOffset(firstAmount);
        CheckOffset(secondAmount);
        Span<int> offsets = stackalloc int[3];
        offsets.Clear();
        offsets[first] = firstAmount;
        offsets[second] = secondAmount;
        return AlterChannels(offsets[0], offsets[1], offsets[2]);
    }

    /// <summary>Add independent RGB offsets in the range −65,535 to 65,535. Preserve alpha.</summary>
    public ImageDocument16 AlterChannels(int red, int green, int blue)
    {
        CheckOffset(red);
        CheckOffset(green);
        CheckOffset(blue);
        if ((red | green | blue) == 0) return this;
        return ProcessFrames(Width, Height, 16, (src, dst) => AdjustChannels(src, dst, red, green, blue));
    }

    private static void AdjustChannels(ReadOnlySpan<ushort> src, Span<ushort> dst, int red, int green, int blue)
    {
        int i = 0;
        if (PackedSimd.IsSupported)
        {
            // Two straight-alpha pixels per vector. Only one of the positive
            // and negative masks is nonzero for any lane, including the extremes.
            var input = MemoryMarshal.Cast<ushort, Vector128<ushort>>(src);
            var output = MemoryMarshal.Cast<ushort, Vector128<ushort>>(dst);
            var add = Vector128.Create(Positive(red, green, blue)).AsUInt16();
            var sub = Vector128.Create(Positive(-red, -green, -blue)).AsUInt16();
            for (int j = 0; j < input.Length; j++)
                output[j] = PackedSimd.SubtractSaturate(PackedSimd.AddSaturate(input[j], add), sub);
            i = input.Length * 8;
        }
        for (; i < src.Length; i += 4)
        {
            dst[i] = ClampSample(src[i] + red);
            dst[i + 1] = ClampSample(src[i + 1] + green);
            dst[i + 2] = ClampSample(src[i + 2] + blue);
            dst[i + 3] = src[i + 3];
        }

        static ulong Positive(int r, int g, int b) =>
            (uint)Math.Max(r, 0) | ((ulong)Math.Max(g, 0) << 16) | ((ulong)Math.Max(b, 0) << 32);
    }

    /// <summary>Zero the selected RGB channel strictly below the supplied value.</summary>
    public ImageDocument16 RemoveChannel(int channel, ushort minimum)
    {
        CheckRgbChannel(channel);
        if (minimum == 0) return this;
        return ProcessFrames(Width, Height, BitDepth, (src, dst) =>
        {
            int start = 0;
            if (PackedSimd.IsSupported)
            {
                var threshold = Vector128.Create((ulong)minimum << (channel * 16)).AsUInt16();
                var input = MemoryMarshal.Cast<ushort, Vector128<ushort>>(src);
                var output = MemoryMarshal.Cast<ushort, Vector128<ushort>>(dst);
                for (int i = 0; i < input.Length; i++)
                    output[i] = input[i] & PackedSimd.CompareGreaterThanOrEqual(input[i], threshold);
                start = input.Length * 8;
            }
            src[start..].CopyTo(dst[start..]);
            for (int i = start + channel; i < src.Length; i += 4)
                if (src[i] < minimum) dst[i] = 0;
        });
    }

    /// <summary>Remove red values below the threshold.</summary>
    public ImageDocument16 RemoveRedChannel(ushort minimum) => RemoveChannel(0, minimum);

    /// <summary>Remove green values below the threshold.</summary>
    public ImageDocument16 RemoveGreenChannel(ushort minimum) => RemoveChannel(1, minimum);

    /// <summary>Remove blue values below the threshold.</summary>
    public ImageDocument16 RemoveBlueChannel(ushort minimum) => RemoveChannel(2, minimum);

    /// <summary>Exchange two RGB channels, preserving alpha.</summary>
    public ImageDocument16 SwapChannels(int first, int second)
    {
        CheckRgbChannel(first);
        CheckRgbChannel(second);
        if (first == second) return this;
        return ProcessFrames(Width, Height, BitDepth, (src, dst) =>
        {
            int start = 0;
            if (PackedSimd.IsSupported)
            {
                // Both bytes of a component move together.
                ulong change = (ulong)(first ^ second) * 0x0202;
                ulong order = 0x0706050403020100UL ^ (change << (first * 16)) ^ (change << (second * 16));
                var indices = PairOrder(order);
                var input = MemoryMarshal.Cast<ushort, Vector128<byte>>(src);
                var output = MemoryMarshal.Cast<ushort, Vector128<byte>>(dst);
                for (int i = 0; i < input.Length; i++) output[i] = PackedSimd.Swizzle(input[i], indices);
                start = input.Length * 8;
            }
            src[start..].CopyTo(dst[start..]);
            for (int i = start; i < src.Length; i += 4)
            {
                dst[i + first] = src[i + second];
                dst[i + second] = src[i + first];
            }
        });
    }

    private static Vector128<byte> PairOrder(ulong order) =>
        Vector128.Create(order, order + 0x0808080808080808UL).AsByte();

    /// <summary>Complement each RGB sample, preserving alpha.</summary>
    public ImageDocument16 Invert() => ProcessFrames(Width, Height, BitDepth, (src, dst) =>
    {
        ulong mask = BitConverter.IsLittleEndian ? 0x0000ffffffffffffUL : 0xffffffffffff0000UL;
        var input = MemoryMarshal.Cast<ushort, ulong>(src);
        var output = MemoryMarshal.Cast<ushort, ulong>(dst);
        int i = 0;
        if (PackedSimd.IsSupported)
        {
            var values = MemoryMarshal.Cast<ulong, Vector128<ulong>>(input);
            var result = MemoryMarshal.Cast<ulong, Vector128<ulong>>(output);
            var pair = Vector128.Create(mask);
            for (int j = 0; j < values.Length; j++) result[j] = values[j] ^ pair;
            i = values.Length * 2;
        }
        for (; i < input.Length; i++) output[i] = input[i] ^ mask;
    });
}
