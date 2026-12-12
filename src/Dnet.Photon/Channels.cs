// C# adaptation of photon-rs 0.3.3 channels.rs. Copyright 2023 Silvia O'Dwyer. Apache-2.0.
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Wasm;

namespace Dnet.Photon;

/// <summary>In-place RGB channel operations on a Photon image. Selective hue, shade and greyscale operations make affected pixels opaque.</summary>
public static partial class Channels
{
    /// <summary>Add a signed amount to the specified RGB channel and saturate the result.</summary>
    public static void AlterChannel(PhotonImage image, int channel, short amount)
    {
        ValidateChannel(channel);
        ValidateAmount(amount);
        var pixels = image.Buffer;
        var start = PixelMath.Adjust(pixels, channel == 0 ? amount : 0, channel == 1 ? amount : 0, channel == 2 ? amount : 0);
        for (var i = start + channel; i < pixels.Length; i += 4)
            pixels[i] = Adjust(pixels[i], amount);
    }

    /// <summary>Adjust the red channel.</summary>
    public static void AlterRedChannel(PhotonImage image, short amount) => AlterChannel(image, 0, amount);

    /// <summary>Adjust the green channel.</summary>
    public static void AlterGreenChannel(PhotonImage image, short amount) => AlterChannel(image, 1, amount);

    /// <summary>Adjust the blue channel.</summary>
    public static void AlterBlueChannel(PhotonImage image, short amount) => AlterChannel(image, 2, amount);

    /// <summary>Adjust two channels. Both amounts apply to the original pixel.</summary>
    public static void AlterTwoChannels(PhotonImage image, int first, short firstAmount, int second, short secondAmount)
    {
        ValidateChannel(first);
        ValidateChannel(second);
        ValidateAmount(firstAmount);
        ValidateAmount(secondAmount);
        // A repeated channel uses the second amount against the original value.
        AlterChannels(image,
            second == 0 ? secondAmount : first == 0 ? firstAmount : (short)0,
            second == 1 ? secondAmount : first == 1 ? firstAmount : (short)0,
            second == 2 ? secondAmount : first == 2 ? firstAmount : (short)0);
    }

    /// <summary>Adjust each RGB channel by its own signed amount.</summary>
    public static void AlterChannels(PhotonImage image, short red, short green, short blue)
    {
        ValidateAmount(red);
        ValidateAmount(green);
        ValidateAmount(blue);
        var pixels = image.Buffer;
        var start = PixelMath.Adjust(pixels, red, green, blue);
        for (var i = start; i < pixels.Length; i += 4)
        {
            pixels[i] = Adjust(pixels[i], red);
            pixels[i + 1] = Adjust(pixels[i + 1], green);
            pixels[i + 2] = Adjust(pixels[i + 2], blue);
        }
    }

    /// <summary>Zero the specified channel wherever it is strictly below the threshold.</summary>
    public static void RemoveChannel(PhotonImage image, int channel, byte minimum)
    {
        ValidateChannel(channel);
        var pixels = image.Buffer;
        var start = 0;
        if (PackedSimd.IsSupported)
        {
            var threshold = Vector128.Create((uint)minimum << (channel * 8)).AsByte();
            var blocks = MemoryMarshal.Cast<byte, Vector128<byte>>(pixels.AsSpan());
            for (var i = 0; i < blocks.Length; i++)
                blocks[i] &= PackedSimd.CompareGreaterThanOrEqual(blocks[i], threshold);
            start = blocks.Length * 16;
        }
        for (var i = start + channel; i < pixels.Length; i += 4)
            if (pixels[i] < minimum) pixels[i] = 0;
    }

    /// <summary>Remove red values below the threshold.</summary>
    public static void RemoveRedChannel(PhotonImage image, byte minimum) => RemoveChannel(image, 0, minimum);

    /// <summary>Remove green values below the threshold.</summary>
    public static void RemoveGreenChannel(PhotonImage image, byte minimum) => RemoveChannel(image, 1, minimum);

    /// <summary>Remove blue values below the threshold.</summary>
    public static void RemoveBlueChannel(PhotonImage image, byte minimum) => RemoveChannel(image, 2, minimum);

    /// <summary>Exchange two RGB channels.</summary>
    public static void SwapChannels(PhotonImage image, int first, int second)
    {
        ValidateChannel(first);
        ValidateChannel(second);
        if (first == second) return;
        var pixels = image.Buffer;
        var start = 0;
        if (PackedSimd.IsSupported)
        {
            // XOR the two channel indices into the identity permutation.
            var change = (uint)(first ^ second);
            var order = 0x03020100u ^ (change << (first * 8)) ^ (change << (second * 8));
            var indices = Vector128.Create(order, order + 0x04040404, order + 0x08080808, order + 0x0c0c0c0c).AsByte();
            var blocks = MemoryMarshal.Cast<byte, Vector128<byte>>(pixels.AsSpan());
            for (var i = 0; i < blocks.Length; i++) blocks[i] = PackedSimd.Swizzle(blocks[i], indices);
            start = blocks.Length * 16;
        }
        for (var i = start; i < pixels.Length; i += 4)
            (pixels[i + first], pixels[i + second]) = (pixels[i + second], pixels[i + first]);
    }

    /// <summary>Invert each RGB component.</summary>
    public static void Invert(PhotonImage image)
    {
        var pixels = MemoryMarshal.Cast<byte, uint>(image.Buffer.AsSpan());
        var mask = BitConverter.IsLittleEndian ? 0x00ffffffu : 0xffffff00u;
        var start = 0;
        if (PackedSimd.IsSupported)
        {
            var blocks = MemoryMarshal.Cast<uint, Vector128<uint>>(pixels);
            var rgb = Vector128.Create(mask);
            for (var i = 0; i < blocks.Length; i++) blocks[i] ^= rgb;
            start = blocks.Length * 4;
        }
        for (var i = start; i < pixels.Length; i++) pixels[i] ^= mask;
    }

    private static void ValidateChannel(int channel)
    {
        if ((uint)channel > 2) throw new ArgumentOutOfRangeException(nameof(channel));
    }

    // Photon 0.3.3 accepts the entire negative i16 range.
    private static void ValidateAmount(short amount)
    {
        if (amount > 255) throw new ArgumentOutOfRangeException(nameof(amount));
    }

    private static byte Adjust(byte value, short amount) => (byte)Math.Clamp(value + amount, 0, 255);
}
