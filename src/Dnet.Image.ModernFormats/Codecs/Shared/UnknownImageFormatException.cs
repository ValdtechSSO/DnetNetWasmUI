// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal class UnknownImageFormatException : ImageException
{
    public UnknownImageFormatException()
        : base("The image format is not recognized.")
    {
    }

    public UnknownImageFormatException(string? message)
        : base(message)
    {
    }

    public UnknownImageFormatException(string? message, Exception? innerException)
        : base(message, innerException)
    {
    }
}
