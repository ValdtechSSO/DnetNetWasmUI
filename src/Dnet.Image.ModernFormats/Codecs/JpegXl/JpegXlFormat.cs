// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal static class JpegXlFormat
{
    public const int BoxHeaderLength = 8;

    public const int LargeBoxHeaderLength = 16;

    public const uint SignatureBox = 0x4A584C20;

    public const uint FileTypeBox = 0x66747970;

    public const uint Brand = 0x6A786C20;

    public const uint LevelBox = 0x6A786C6C;

    public const uint CodestreamBox = 0x6A786C63;

    public const uint PartialCodestreamBox = 0x6A786C70;

    public const uint FrameIndexBox = 0x6A786C69;

    public const uint ExifBox = 0x45786966;

    public const uint XmlBox = 0x786D6C20;

    public const uint JumbfBox = 0x6A756D62;

    public const uint BrotliBox = 0x62726F62;

    public const uint JpegReconstructionBox = 0x6A627264;

    public const uint LastPartFlag = 0x80000000;

    public const int MaxStackChannels = 64;

    public static ReadOnlySpan<byte> CodestreamSignature => [0xFF, 0x0A];

    public static ReadOnlySpan<byte> ContainerSignature => [0x00, 0x00, 0x00, 0x0C, 0x4A, 0x58, 0x4C, 0x20, 0x0D, 0x0A, 0x87, 0x0A];

    public static InvalidImageContentException Invalid(string message) => new("The JPEG XL file is invalid: " + message, ImageFormat.JpegXl);

    public static UnsupportedImageFeatureException Unsupported(string message, string feature) => new(message, ImageFormat.JpegXl, feature);

    public static string ToText(uint code)
    {
        Span<char> text = stackalloc char[4];
        for (var i = 0; i < 4; i++)
        {
            var value = (char)((code >> (24 - (i * 8))) & 0xFF);
            text[i] = value is >= ' ' and <= '~' ? value : '?';
        }

        return new string(text);
    }
}
