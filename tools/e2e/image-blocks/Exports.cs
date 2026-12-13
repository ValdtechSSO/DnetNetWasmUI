using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;
using Dnet.Image;
using Dnet.Image.Advanced;
using Dnet.Image.ColorManagement;
using Dnet.Image.ModernFormats;
using ImagePrecision;

public static partial class Exports
{
    private static int scratchSize;
    private static byte[] input = [], result = [];
    private static RgbaImage? source8, result8;
    private static ImageDocument16? source16, result16;
    private static ImagePipeline8? chain8;
    private static ImagePipeline16? chain16;

    [JSExport("profile")]
    public static byte[] Profile(int mode) => mode switch
    {
        1 => LabProfiles.Cmyk(),
        2 => IccProfile.DisplayP3.Bytes.ToArray(),
        _ => IccProfile.Srgb.Bytes.ToArray()
    };

    [JSExport("fixture")]
    public static byte[] Fixture(int op, int width, int height)
    {
        if (op is 1 or 5)
        {
            var samples = new ushort[width * height * 4];
            for (int i = 0; i < samples.Length; i++) samples[i] = (ushort)(i * 193 + (i >> 10) * 347);
            if (op == 1) return MemoryMarshal.AsBytes(samples.AsSpan()).ToArray();
            return new ImageDocument16([ImageFrame16.TakeOwnership(samples, width, height)]).Encode(ImageFileFormat.Tiff);
        }
        byte[] bytes = new byte[width * height * 4];
        uint random = 1843;
        for (int i = 0; i < bytes.Length; i++)
        {
            random = unchecked(random * 1664525u + 1013904223);
            bytes[i] = (byte)((i * 7 >> 6) + (i / (4 * width)) + (random >> 28));
        }
        if (op == 0) return bytes;
        return new ImageDocument(RgbaImage.TakeOwnership(bytes, width, height)).Encode(Format(op), 87);
    }

    private static ImageFileFormat Format(int op) => op == 2 ? ImageFileFormat.Jpeg : op == 3 ? ImageFileFormat.WebP : ImageFileFormat.Tiff;

    [JSExport("prepare")]
    public static void Prepare(byte[] bytes, int op, int width, int height)
    {
        scratchSize = width * height * 4;
        if (op == 0) source8 = RgbaImage.TakeOwnership(bytes, width, height);
        else if (op == 1) source16 = new ImageDocument16([new ImageFrame16(MemoryMarshal.Cast<byte, ushort>(bytes.AsSpan()), width, height)]);
        else input = bytes;
    }

    [JSExport("configure")]
    public static void Configure(int op)
    {
        if (op is 1 or 5)
            chain16 = new ImagePipeline16().Exposure(-.5).Temperature(15).Levels(128, 65000, 1.1).AlterChannels(830, -1721, 347).Invert();
        else chain8 = new ImagePipeline8().Exposure(-.5).Temperature(15).Levels(2, 249, 1.1).AlterChannels(8, -17, 3).Invert();
    }

    [JSExport("run")]
    public static int Run(int op, int mode)
    {
        result = [];
        result8 = null;
        result16 = null;
        if (op == 0)
        {
            var src = source8!;
            var image = result8 = new RgbaImage(src.Pixels, src.Width, src.Height);
            if (mode == 0)
            {
                Photography.Exposure(image, -.5);
                Photography.Temperature(image, 15);
                Photography.Levels(image, 2, 249, 1.1);
                Channels.AlterChannels(image, 8, -17, 3);
                Channels.Invert(image);
            }
            else chain8!.Apply(image);
        }
        else if (op == 1)
        {
            result16 = mode == 0 ? source16!.Exposure(-.5).Temperature(15).Levels(128, 65000, 1.1)
                .AlterChannels(830, -1721, 347).Invert() : chain16!.Apply(source16!);
        }
        else if (mode == 0)
        {
            if (op == 5) result = chain16!.Apply(ImageDocument16.Load(input)).Encode(ImageFileFormat.Tiff);
            else
            {
                var document = ImageDocument.Load(input);
                chain8!.Apply(document[0].Image);
                result = document.Encode(Format(op), 87, true);
            }
        }
        else
        {
            using var source = new MemoryStream(input, writable: false);
            // These uncompressed TIFF fixtures keep their dimensions and layout.
            using var target = mode == 2 ? null : new MemoryStream(op is 4 or 5 ? input.Length : 0);
            using var scratch = mode == 3 ? new MemoryStream(scratchSize) : null;
            Stream sink = target ?? Stream.Null;
            switch (op)
            {
                case 2: ImageStreaming.TransformJpeg8(source, sink, chain8!.Apply, 87); break;
                case 3: ImageStreaming.TransformWebP8(source, sink, chain8!.Apply, scratch: scratch); break;
                case 4: ImageStreaming.TransformTiff8(source, sink, chain8!.Apply); break;
                case 5: ImageStreaming.TransformTiff16(source, sink, chain16!.Apply); break;
            }
            if (target != null) result = target.ToArray();
        }
        return result.Length;
    }

    [JSExport("output")]
    public static byte[] Output(int op)
    {
        if (op == 0) return result8!.Pixels.ToArray();
        if (op == 1) return MemoryMarshal.AsBytes(result16![0].Pixels).ToArray();
        return result;
    }

    [JSExport("pixels")]
    public static byte[] Pixels() => ImageDocument.Load(result)[0].Image.Pixels.ToArray();
}
