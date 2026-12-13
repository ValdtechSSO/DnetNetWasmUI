// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal class UnsupportedImageFeatureException : ImageException
{
    public UnsupportedImageFeatureException()
        : base("The image uses a feature that is not supported.")
    {
    }

    public UnsupportedImageFeatureException(string? message)
        : base(message)
    {
    }

    public UnsupportedImageFeatureException(string? message, Exception? innerException)
        : base(message, innerException)
    {
    }

    public UnsupportedImageFeatureException(string? message, ImageFormat format, string? feature)
        : base(message)
    {
        Format = format;
        Feature = feature;
    }

    public ImageFormat Format { get; }

    public string? Feature { get; }
}
