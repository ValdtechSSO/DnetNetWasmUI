// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal class InvalidImageContentException : ImageException
{
    public InvalidImageContentException()
        : base("The image content is invalid.")
    {
    }

    public InvalidImageContentException(string? message)
        : base(message)
    {
    }

    public InvalidImageContentException(string? message, Exception? innerException)
        : base(message, innerException)
    {
    }

    public InvalidImageContentException(string? message, ImageFormat format, Exception? innerException = null)
        : base(message, innerException)
    {
        Format = format;
    }

    public ImageFormat Format { get; }
}
