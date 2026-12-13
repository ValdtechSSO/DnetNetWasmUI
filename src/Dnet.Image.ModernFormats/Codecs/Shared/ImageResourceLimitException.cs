// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal class ImageResourceLimitException : ImageException
{
    public ImageResourceLimitException()
        : base("A resource limit was exceeded.")
    {
    }

    public ImageResourceLimitException(string? message)
        : base(message)
    {
    }

    public ImageResourceLimitException(string? message, Exception? innerException)
        : base(message, innerException)
    {
    }

    public ImageResourceLimitException(ImageResourceLimitKind kind, long limit, long? requested)
        : base(CreateMessage(kind, limit, requested))
    {
        Kind = kind;
        Limit = limit;
        Requested = requested;
    }

    public ImageResourceLimitKind Kind { get; }

    public long Limit { get; }

    public long? Requested { get; }

    private static string CreateMessage(ImageResourceLimitKind kind, long limit, long? requested)
    {
        return requested is null
            ? string.Create(CultureInfo.InvariantCulture, $"The resource limit '{kind}' ({limit}) was exceeded.")
            : string.Create(CultureInfo.InvariantCulture, $"The resource limit '{kind}' ({limit}) was exceeded: {requested} requested.");
    }
}
