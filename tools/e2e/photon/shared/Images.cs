using System;
using System.Runtime.InteropServices.JavaScript;
using Dnet.Photon;

namespace PhotonBench;

// The same resident buffers, codecs and operations drive Photon Lab and the parity benchmark.
public static partial class Exports
{
    private static PhotonImage image = new([], 0, 0);

    [JSExport("load")]
    public static void Load(byte[] rgba, int width, int height) => image = PhotonImage.TakeOwnership(rgba, width, height);

    [JSImport("snapshot", "canvas")]
    private static extern void Snapshot([JSMarshalAs<JSType.MemoryView>] ReadOnlySpan<byte> pixels);

    [JSExport("read_pixels")]
    public static void ReadPixels() => Snapshot(image.Pixels);

    [JSExport("encode")]
    public static byte[] Encode(int format, int quality) => EncodeImage(image, format, quality);

    private static byte[] EncodeImage(PhotonImage source, int format, int quality) => format switch
    {
        0 => source.GetBytes(),
        1 => source.GetBytesJpeg(quality),
        2 => source.GetBytesWebP(),
        _ => throw new System.ArgumentOutOfRangeException(nameof(format))
    };

    [JSExport("alter_channel")]
    public static void Alter(int channel, int amount) => Channels.AlterChannel(image, channel, (short)amount);

    [JSExport("alter_red_channel")]
    public static void AlterRed(int amount) => Channels.AlterRedChannel(image, (short)amount);

    [JSExport("alter_green_channel")]
    public static void AlterGreen(int amount) => Channels.AlterGreenChannel(image, (short)amount);

    [JSExport("alter_blue_channel")]
    public static void AlterBlue(int amount) => Channels.AlterBlueChannel(image, (short)amount);

    [JSExport("alter_two_channels")]
    public static void AlterTwo(int first, int a, int second, int b) => Channels.AlterTwoChannels(image, first, (short)a, second, (short)b);

    [JSExport("alter_channels")]
    public static void AlterRgb(int r, int g, int b) => Channels.AlterChannels(image, (short)r, (short)g, (short)b);

    [JSExport("remove_channel")]
    public static void Remove(int channel, int minimum) => Channels.RemoveChannel(image, channel, (byte)minimum);

    [JSExport("remove_red_channel")]
    public static void RemoveRed(int minimum) => Channels.RemoveRedChannel(image, (byte)minimum);

    [JSExport("remove_green_channel")]
    public static void RemoveGreen(int minimum) => Channels.RemoveGreenChannel(image, (byte)minimum);

    [JSExport("remove_blue_channel")]
    public static void RemoveBlue(int minimum) => Channels.RemoveBlueChannel(image, (byte)minimum);

    [JSExport("swap_channels")]
    public static void Swap(int first, int second) => Channels.SwapChannels(image, first, second);

    [JSExport("invert")]
    public static void Invert() => Channels.Invert(image);

    [JSExport("box_blur")]
    public static void Blur() => Convolution.BoxBlur(image);

    [JSExport("resize")]
    public static void Resize(int width, int height, int filter) => image = Transform.Resize(image, width, height, (SamplingFilter)filter);
}
