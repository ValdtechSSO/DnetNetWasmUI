using System;
using Dnet.Image;
using Dnet.Image.ColorManagement;
using Dnet.Image.Drawing;
using Dnet.Image.ModernFormats;
using Dnet.Image.Typography;

namespace ImagePrecision;

// Compiled unchanged by desktop tests and the optional browser module.
internal sealed partial class PrecisionScene
{
    internal const int Count = 16;
    internal readonly ImageDocument16 Image;
    private readonly ImageDocument16 pq, hlg;
    private readonly ushort[] ink;
    private readonly IccTransform gray = new(IccProfile.Srgb.Bytes, LabProfiles.Gray());
    private readonly IccTransform rgb = new(LabProfiles.Gray(), IccProfile.Srgb.Bytes);
    private readonly IccTransform cmyk = new(LabProfiles.Cmyk(), IccProfile.Srgb.Bytes);
    private readonly IccTransform p3 = new(IccProfile.DisplayP3.Bytes, IccProfile.Srgb.Bytes, IccIntent.Perceptual);
    private readonly IccTransform black = new(LabProfiles.Gray(), LabProfiles.Gray(.04), blackPointCompensation: true);

    internal PrecisionScene(byte[]? file = null, bool chart = false)
    {
        if (file == null || file.Length == 0) Image = chart ? Scan() : Ramp();
        else
        {
            var loaded = ImageDocument16.Load(file, new ImageDecodeLimits { MaxFrames = 1, MaxPixels = 2097152, MaxInputBytes = 16777216 });
            if (loaded.Width > 8192 || loaded.Height > 8192) throw new ArgumentException("Image exceeds dimension limit.");
            // Every scene uses the same raw codes under a declared interpretation.
            Image = new([loaded[0]]);
        }
        pq = new([Image[0]], cicp: new(9, 16, 0, true));
        hlg = new([Image[0]], cicp: new(9, 18, 0, true));
        var samples = Image[0].Pixels;
        ink = new ushort[Image.Width * Image.Height * 5];
        for (int i = 0, k = 0; i < samples.Length; i += 4, k += 5)
        {
            for (int c = 0; c < 3; c++) ink[k + c] = (ushort)(65535 - samples[i + c]);
            ink[k + 3] = (ushort)(samples[i + 1] / 3);
            ink[k + 4] = samples[i + 3];
        }
    }

    private static ImageDocument16 Ramp()
    {
        const int width = 384, height = 216;
        var pixels = new ushort[width * height * 4];
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            int p = (y * width + x) * 4;
            int u = x * 65535 / (width - 1), v = y * 65535 / (height - 1);
            pixels[p] = (ushort)u;
            pixels[p + 1] = (ushort)((v + 65535 - u) / 2);
            pixels[p + 2] = (ushort)(65535 - v);
            pixels[p + 3] = y < 192 ? (ushort)65535 : (ushort)u;
            if (y is >= 156 and < 192) pixels[p] = pixels[p + 1] = pixels[p + 2] = (ushort)u;
        }
        return new([ImageFrame16.TakeOwnership(pixels, width, height)]);
    }

    // The device scenes produce raw samples. A caller can reuse its destination
    // between edits, or request a new immutable document through Run.
    internal void RenderDevice(int operation, Span<ushort> destination)
    {
        if (operation == 7)
        {
            cmyk.Convert16(ink, destination, true);
            return;
        }
        if (operation is not (5 or 6)) throw new ArgumentOutOfRangeException(nameof(operation));
        var samples = Image[0].Pixels;
        if (destination.Length != samples.Length) throw new ArgumentException("Expected one RGBA16 frame.");
        Span<ushort> grayAlpha = stackalloc ushort[1024];
        while (!samples.IsEmpty)
        {
            int length = Math.Min(2048, samples.Length);
            var block = grayAlpha[..(length / 2)];
            gray.Convert16(samples[..length], block, true);
            if (operation == 6) black.Convert16(block, block, true);
            rgb.Convert16(block, destination[..length], true);
            samples = samples[length..];
            destination = destination[length..];
        }
    }

    // Negative IDs supply the unmodified input. File I/O, preview and byte
    // marshaling happen outside the measured operation.
    internal ImageDocument16 Run(int operation)
    {
        var samples = Image[0].Pixels;
        int w = Image.Width, h = Image.Height;
        ImageDocument16 Frame(ushort[] rgba) => new([ImageFrame16.TakeOwnership(rgba, w, h)]);
        switch (operation)
        {
            case -1: return Image;
            case 0: case 1: case 2:
                return ImageDocumentFloat.FromHdr(pq).ToneMapToSrgb16((ToneMapper)operation);
            case 3: return ImageDocumentFloat.FromHdr(hlg).Adjust(-.5, 1.15, 1, .9).ToneMapToSrgb16(ToneMapper.Hable);
            case 4: return Image.ConvertIcc(p3);
            case 5: case 6: case 7:
                var data = new ushort[samples.Length];
                RenderDevice(operation, data);
                return Frame(data);
            case 8:
                var canvas = DrawingCanvas.Create16(w, h, samples);
                canvas.Scale(w / 384d, h / 216d);
                var paint = DrawingBrush.Radial16(175, 82, 105, new(0, new(65535, 63210, 33121)),
                    new(.6, new(63217, 15261, 33459, 59113)), new(1, new(22345, 723, 49012, 39123)));
                canvas.FillEllipse(192, 106, 92, 92, paint);
                canvas.DrawPath(new DrawingPath().MoveTo(32, 113).CubicTo(98, -56, 277, 261, 352, 83), 5,
                    new Rgba64(65535, 64513, 62331, 54213));
                return Frame(canvas.Snapshot16());
            case 9:
                var text = DrawingCanvas.Create16(w, h, samples);
                var style = new TextStyle(Math.Max(1f, Math.Min(w / 6f, h / 3f)), default)
                    { Colour16 = new Rgba64(65123, 63785, 61783, 59345), Underline = true };
                var layout = Paragraph.Layout("Dnet.Image", w, style, new ParagraphOptions { Alignment = TextAlignment.Center });
                layout.Draw16(text.Pixels16, w, h, 0, (h - layout.Height) / 2);
                return Frame(text.Snapshot16());
            case 10: return Image.AdjustPhoto(-.5, 15, 128, 65000, 1.1);
            case 11: return Image.Curves([new(0, 0), new(16384, 8192), new(49152, 57344), new(65535, 65535)]);
            case 12: return Image.GaussianBlur(5);
            case 13: return Image.Invert();
            case 14: return Image.Resize(Math.Max(1, w / 2), Math.Max(1, h / 2));
            case 15: return ImageDocument16.Load(Image.Encode(ImageFileFormat.Png));
            default: return ProcessAdvanced(operation);
        }
    }
}
