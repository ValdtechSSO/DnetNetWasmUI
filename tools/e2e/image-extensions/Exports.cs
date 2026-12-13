using System;
using System.Runtime.InteropServices.JavaScript;
using Dnet.Image;
using Dnet.Image.ColorManagement;
using Dnet.Image.Drawing;
using Dnet.Image.ModernFormats;
using Dnet.Image.Typography;

namespace ImageExtensions;

public static partial class Exports
{
#if !INCLUDE_UHD
#if !NO_MODERN
#if !DECODE_ONLY
#if !ONLY_AVIF && !ONLY_HEIC && !ONLY_JXL && !ONLY_WEBP
#if INCLUDE_HDR
#if INCLUDE_COMPAT
#if INCLUDE_ADVANCED
    private static byte[]? lastAdvanced;

    [JSExport("runAdvanced")]
    public static void RunAdvanced(int id) => lastAdvanced = AdvancedScene.Render(id);

    [JSExport("getAdvanced")]
    public static byte[] GetAdvanced() => lastAdvanced!;
#endif

    [JSExport("precisionComposite")]
    public static byte[] PrecisionComposite(byte[] font) => PrecisionChecks.Compose(font);

    [JSExport("profiledJpeg")]
    public static byte[] ProfiledJpeg(byte[] file, byte[] profile) =>
        ColorExport.DecodeJpeg(file, IccProfile.Srgb, profile)[0].Image.Pixels.ToArray();

    [JSExport("adjustIcc")]
    public static byte[] AdjustIcc(int profile) => Icc16Scene.Adjust(profile);

    [JSExport("webpEncode")]
    public static byte[] WebPEncode(byte[] rgba, int width, int height, int quality) =>
        ModernImage.EncodeWebP(new ImageDocument(RgbaImage.TakeOwnership(rgba, width, height)), quality);

    [JSExport("readPhoto")]
    public static byte[] ReadPhoto(byte[] file) =>
        (file[0] == 255 ? ImageDocument.Load(file) : ModernImage.DecodeWebP(file))[0].Image.Pixels.ToArray();
#endif

#if INCLUDE_ICC16
    [JSExport("icc16")]
    public static byte[] Icc16(int operation) => Icc16Scene.Render(operation);
#endif

#if INCLUDE_RASTER16
    [JSExport("encodeRaster16")]
    public static byte[] EncodeRaster16(int format) =>
        Raster16Scene.Source((ImageFileFormat)format).Encode((ImageFileFormat)format);

    [JSExport("decodeRaster16")]
    public static byte[] DecodeRaster16(byte[] file) => Samples16(ImageDocument16.Load(file));
#endif

#if INCLUDE_REMAINING16
    [JSExport("remaining16")]
    public static byte[] Remaining16(int operation) => Remaining16Scene.Render(operation);

    [JSExport("base64Hdr")]
    public static byte[] Base64Hdr(byte[] text) => Samples16(ModernImage.Base64ToImage16(text));
#endif

#if INCLUDE_EFFECTS16
    [JSExport("effects16")]
    public static byte[] Effects16(int operation) => Effects16Scene.Render(operation);
#endif

#if INCLUDE_COLOUR16
    [JSExport("colour16")]
    public static byte[] Colour16(int operation) => Colour16Scene.Render(operation);
#endif

#if INCLUDE_SPATIAL16
    [JSExport("spatial16")]
    public static byte[] Spatial16(int operation) => Spatial16Scene.Render(operation);
#endif

#if INCLUDE_PHOTO16
    [JSExport("photography16")]
    public static byte[] Photography16(int transfer) => Photography16Scene.Render(transfer);
#endif

    [JSExport("decodeHdr")]
    public static byte[] DecodeHdr(byte[] file) => Samples16(ModernImage.Decode16(file));

    private static byte[] Samples16(ImageDocument16 doc)
    {
        int stride = doc[0].Pixels.Length * sizeof(ushort);
        var bytes = new byte[checked(stride * doc.FrameCount)];
        for (int i = 0; i < doc.FrameCount; i++)
            System.Runtime.InteropServices.MemoryMarshal.AsBytes(doc[i].Pixels).CopyTo(bytes.AsSpan(i * stride));
        return bytes;
    }

    [JSExport("previewHdr")]
    public static byte[] PreviewHdr(byte[] file) =>
        ModernImage.Decode16(file).ToneMapToSrgb()[0].Image.Pixels.ToArray();

    [JSExport("transcodeHdr")]
    public static byte[] TranscodeHdr(byte[] file, int format) =>
        ModernImage.Encode16(ModernImage.Decode16(file), (ModernFormat)format);
#endif

    [JSExport("transcodeModern")]
    public static byte[] TranscodeModern(byte[] file, int format) =>
        ModernImage.Encode(ModernImage.Decode(file), (ModernFormat)format);
#endif

    [JSExport("encodeModern")]
    public static byte[] EncodeModern(byte[] rgba, int width, int height, int format, int quality)
    {
        var doc = new ImageDocument(RgbaImage.TakeOwnership(rgba, width, height));
        int? q = quality == -1 ? null : quality;
#if ONLY_WEBP
        return ModernImage.EncodeWebP(doc, q);
#elif ONLY_AVIF
        return ModernImage.EncodeAvif(doc, q);
#elif ONLY_HEIC
        return ModernImage.EncodeHeic(doc, q);
#elif ONLY_JXL
        return ModernImage.EncodeJpegXl(doc, q);
#else
        return ModernImage.Encode(doc, (ModernFormat)format, q);
#endif
    }
#endif

    [JSExport("decodeModern")]
    public static byte[] DecodeModern(byte[] bytes)
    {
#if ONLY_WEBP
        var doc = ModernImage.DecodeWebP(bytes);
#elif ONLY_AVIF
        var doc = ModernImage.DecodeAvif(bytes);
#elif ONLY_HEIC
        var doc = ModernImage.DecodeHeic(bytes);
#elif ONLY_JXL
        var doc = ModernImage.DecodeJpegXl(bytes);
#else
        var doc = ModernImage.Decode(bytes);
#endif
        int stride = doc[0].Image.Pixels.Length;
        var pixels = new byte[checked(stride * doc.FrameCount)];
        for (int i = 0; i < doc.FrameCount; i++)
            doc[i].Image.Pixels.CopyTo(pixels.AsSpan(stride * i));
        return pixels;
    }
#endif

    [JSExport("convertICC")]
    public static byte[] ConvertIcc() => ColorScene.Convert();

#if INCLUDE_COLOR_EXPORT
    [JSExport("exportICC")]
    public static byte[] ExportIcc() => ColorExport.Encode(ColorScene.Source, ImageFileFormat.Png, IccProfile.DisplayP3);
#endif

    private static FontFace face = FontFace.Default;

    [JSExport("loadFont")]
    public static bool LoadFont(byte[] bytes)
    {
        face = FontFace.Load(bytes);
        return face.Supports('ñ') && face.Supports('é');
    }

    [JSExport("checkLayout")]
    public static bool CheckLayout()
    {
        var style = new TextStyle(24, new Rgba(255, 255, 255, 255)) { Font = face };
        var line = Paragraph.Layout("a\u0301x", 1, style, new ParagraphOptions { Wrap = TextWrap.Character });
        var cut = Paragraph.Layout("A very long sentence that must wrap", 100, style,
            new ParagraphOptions { MaxLines = 1, Ellipsis = true });
        return line.Lines.Length == 2 && line.Lines[0].Text == "a\u0301"
            && cut.IsTruncated && cut.Lines.Length == 1 && cut.Lines[0].Text.EndsWith('…');
    }

    [JSExport("typeScene")]
    public static byte[] TypeScene() => TypographyScene.Render(face);

    [JSExport("drawScene")]
    public static byte[] DrawScene() => DrawingScene.Render();

    [JSExport("compose")]
    public static byte[] Compose()
    {
        var canvas = new DrawingCanvas(128, 80);
        canvas.FillRectangle(0, 0, 128, 80, new Rgba(255, 0, 0, 255));
        canvas.FillCircle(8.5, 8.5, 4, new Rgba(0, 255, 0, 255));
        canvas.DrawLine(0, 79.5, 128, 79.5, 1, new Rgba(0, 0, 255, 255));
        canvas.DrawImage(Paragraph.Render("Ág\nΩ", 128, 24, new Rgba(255, 255, 255, 255), TextAlignment.Center), 0, 8);
        return RgbConversion.SrgbToDisplayP3(canvas.Snapshot()).Pixels.ToArray();
    }

    [JSExport("containers")]
    public static bool Containers()
    {
        byte[] raw = [255, 10, 123, 42];
        var file = JpegXlContainer.Pack(raw, new ImageMetadata(xmp: "<x/>"u8));
        var extracted = JpegXlContainer.Unpack(file, out var metadata);
        return ModernImage.Detect(file) == ModernFormat.JpegXl &&
            ModernImage.Detect("\0\0\0\u0010ftypavif\0\0\0\0"u8) == ModernFormat.Avif &&
            ModernImage.Detect("\0\0\0\u0010ftypheic\0\0\0\0"u8) == ModernFormat.Heic &&
            raw.AsSpan().SequenceEqual(extracted) && metadata.Xmp.SequenceEqual("<x/>"u8);
    }
#endif
}
