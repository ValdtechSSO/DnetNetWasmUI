// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class JpegXlFrameLayout
{
    public const int MaxNameLength = 48 + 1023;

    public static JpegXlFrameLayout Full { get; } = new();

    public bool HasCrop { get; init; }

    public int X0 { get; init; }

    public int Y0 { get; init; }

    public int Width { get; init; }

    public int Height { get; init; }

    public int BlendMode { get; init; } = JpegXlBlendingInfo.ModeReplace;

    public int Source { get; init; }

    public int SaveAsReference { get; init; }

    public byte[] Name { get; init; } = [];

    public Size GetSize(Size image) => HasCrop ? new Size(Width, Height) : image;

    public bool IsPartial(Size image) => HasCrop && (X0 > 0 || Y0 > 0 || Width + (long)X0 < image.Width || Height + (long)Y0 < image.Height);
}
