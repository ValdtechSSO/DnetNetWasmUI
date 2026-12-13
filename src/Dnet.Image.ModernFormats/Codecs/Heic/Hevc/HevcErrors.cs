// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal static class HevcErrors
{
    public static InvalidImageContentException Invalid(string message) => new("The HEVC bitstream is invalid: " + message, ImageFormat.Heic);

    public static InvalidImageContentException Truncated() => new("The HEVC bitstream is truncated.", ImageFormat.Heic);

    public static UnsupportedImageFeatureException Unsupported(string feature) => new($"The HEVC feature '{feature}' is not supported.", ImageFormat.Heic, feature);
}
