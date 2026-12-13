// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal static class Av1Errors
{
    public static InvalidImageContentException Invalid(string message) => new("The AV1 bitstream is invalid: " + message, ImageFormat.Avif);

    public static InvalidImageContentException Truncated() => new("The AV1 bitstream is truncated.", ImageFormat.Avif);

    public static UnsupportedImageFeatureException Unsupported(string feature) => new($"The AV1 feature '{feature}' is not supported.", ImageFormat.Avif, feature);
}
