// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class DecodeWindowNotApplicableException : Exception
{
    public DecodeWindowNotApplicableException()
        : base("The coded item is not a single intra picture: it is decoded whole.")
    {
    }

    public DecodeWindowNotApplicableException(string message)
        : base(message)
    {
    }

    public DecodeWindowNotApplicableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
