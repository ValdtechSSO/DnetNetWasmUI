// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal class ImageException : Exception
{
    public ImageException()
    {
    }

    public ImageException(string? message)
        : base(message)
    {
    }

    public ImageException(string? message, Exception? innerException)
        : base(message, innerException)
    {
    }
}
