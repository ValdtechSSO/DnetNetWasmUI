#if INCLUDE_MEMORY && !INCLUDE_UHD
using System;
using System.IO;
using System.Runtime.InteropServices.JavaScript;
using Dnet.Image;
using Dnet.Image.Advanced;
using Dnet.Image.ModernFormats;

namespace ImageExtensions;

public static partial class Exports
{
    private static byte[]? memorySource, memoryResult;

    [JSExport("prepareMemory")]
    public static void PrepareMemory(byte[] input) => memorySource = input;

    [JSExport("transcodeMemory")]
    public static int TranscodeMemory(int mode)
    {
        memoryResult = null;
        if (mode == 0) memoryResult = ImageDocument16.Load(memorySource!).Encode(ImageFileFormat.Png);
        else
        {
            using var source = new MemoryStream(memorySource!, writable: false);
            if (mode == 2)
            {
                ImageStreaming.TransformPng16(source, Stream.Null);
                return 0;
            }
            using var target = new MemoryStream();
            ImageStreaming.TransformPng16(source, target);
            memoryResult = target.ToArray();
        }
        return memoryResult.Length;
    }

    [JSExport("verifyMemory")]
    public static bool VerifyMemory()
    {
        var decoded = ImageDocument16.Load(memoryResult!);
        var original = ImageDocument16.Load(memorySource!);
        return decoded.Width == original.Width && decoded.Height == original.Height &&
            decoded.BitDepth == 16 && decoded[0].Pixels.SequenceEqual(original[0].Pixels);
    }
}
#endif
