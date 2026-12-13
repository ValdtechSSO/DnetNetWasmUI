// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal abstract class ImageParser : IDisposable
{
    protected ImageParser(ImageFormat format) => Format = format;

    public ImageFormat Format { get; }

    public abstract ParseStatus Parse(ReadOnlySpan<byte> buffer, bool isEndOfInput, out int consumed);

    public virtual Exception CreateTruncatedException(long position) => CreateTruncation(Format, position);

    protected static InvalidImageContentException CreateTruncation(ImageFormat format, long position)
        => new(string.Create(CultureInfo.InvariantCulture, $"The {ImageFormatNames.Get(format)} data is truncated (unexpected end of input after {position} bytes)."), format);

    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
    }
}
