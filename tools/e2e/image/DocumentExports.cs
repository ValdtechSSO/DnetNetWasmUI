using System.Runtime.InteropServices.JavaScript;
using Dnet.Image;

namespace ImageBench;

// Independent of the original 148-function comparison.
public static partial class Exports
{
    [JSExport("documentEncode")]
    public static byte[] DocumentEncode(byte[] pixels, int width, int height, int format, bool multiple, bool tags)
    {
        var image = RgbaImage.TakeOwnership(pixels, width, height);
        var metadata = tags ? new ImageMetadata("II*\0\x08\0\0\0\x01\0\x12\x01\x03\0\x01\0\0\0\x06\0\0\0\0\0\0\0"u8,
            "<x/>"u8, [1,2,3,4]) : null;
        var document = new ImageDocument(image, metadata);
        if (multiple)
        {
            var second = new RgbaImage(image.Pixels, width, height);
            Transform.FlipH(second);
            document = (ImageFileFormat)format == ImageFileFormat.Tiff
                ? new ImageDocument([new ImageFrame(image), new ImageFrame(second)], 1, metadata)
                : new ImageDocument([new ImageFrame(image, 120), new ImageFrame(second, 230)], 3, metadata);
        }
        return document.Encode((ImageFileFormat)format);
    }

    [JSExport("quantizeGif")]
    public static byte[] QuantizeGif(byte[] pixels, int width, int height)
    {
        var image = RgbaImage.TakeOwnership(pixels, width, height);
        var indexed = Transform.QuantizeForGif(image);
        return new ImageDocument(indexed).Encode(ImageFileFormat.Gif);
    }

    [JSExport("documentRead")]
    public static byte[] DocumentRead(byte[] file, int frames, bool tags, int index)
    {
        var doc = ImageDocument.Load(file);
        if (doc.FrameCount != frames) throw new System.InvalidOperationException("Frame count mismatch.");
        if (frames == 2)
        {
            bool pages = ImageDocument.DetectFormat(file) == ImageFileFormat.Tiff;
            if (doc.PlayCount != (pages ? 1 : 3) ||
                doc[0].Numerator * 1000 != (pages ? 0 : 120) * doc[0].Denominator ||
                doc[1].Numerator * 1000 != (pages ? 0 : 230) * doc[1].Denominator)
                throw new System.InvalidOperationException("Frame timing mismatch.");
        }
        if (tags && (doc.Metadata.Orientation != 6 || doc.Metadata.Xmp.Length != 4 || doc.Metadata.Icc.Length != 4 ||
            doc.AutoOrient().Metadata.Orientation != 1))
            throw new System.InvalidOperationException("Metadata mismatch.");
        return doc[index].Image.Pixels.ToArray();
    }
}
