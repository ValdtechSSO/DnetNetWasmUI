// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal static class ImageFormatNames
{
    public static string Get(ImageFormat format) => format switch
    {
        ImageFormat.Avif => "AVIF",
        ImageFormat.JpegXl => "JPEG XL",
        ImageFormat.Heic => "HEIC",
        ImageFormat.WebP => "WebP",
        _ => "image",
    };
}
