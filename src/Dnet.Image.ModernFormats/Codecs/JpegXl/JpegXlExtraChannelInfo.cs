// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class JpegXlExtraChannelInfo
{
    // Values of the type field
    public const int TypeAlpha = 0;
    public const int TypeDepth = 1;
    public const int TypeSpotColor = 2;
    public const int TypeSelectionMask = 3;
    public const int TypeBlack = 4;
    public const int TypeCfa = 5;
    public const int TypeThermal = 6;
    public const int TypeNonOptional = 15;
    public const int TypeOptional = 16;

    private JpegXlExtraChannelInfo()
    {
    }

    public int Type { get; private init; }

    public JpegXlBitDepth BitDepth { get; private init; }

    public int DimShift { get; private init; }

    public byte[] Name { get; private init; } = [];

    public bool IsAlphaAssociated { get; private init; }

    public (float Red, float Green, float Blue, float Solidity) SpotColor { get; private init; }

    public uint CfaChannel { get; private init; } = 1;

    public static JpegXlExtraChannelInfo Read(JpegXlBitReader reader)
    {
        if (reader.ReadBool())
            return new JpegXlExtraChannelInfo { Type = TypeAlpha, BitDepth = JpegXlBitDepth.Default };

        var type = reader.ReadEnum();
        var bitDepth = JpegXlBitDepth.Read(reader);
        var dimShift = (int)reader.ReadU32(0, 0, 3, 0, 4, 0, 1, 3);
        if (dimShift > 3)
            throw JpegXlFormat.Invalid("an extra channel is subsampled by more than 8.");

        var name = JpegXlImageHeader.ReadName(reader);
        var alphaAssociated = type == TypeAlpha && reader.ReadBool();
        (float Red, float Green, float Blue, float Solidity) spot = default;
        if (type == TypeSpotColor)
        {
            spot = (reader.ReadF16(), reader.ReadF16(), reader.ReadF16(), reader.ReadF16());
        }

        var cfaChannel = type == TypeCfa ? reader.ReadU32(1, 0, 0, 2, 3, 4, 19, 8) : 1;

        // The type 15 (kUnknown in libjxl) is a channel that a decoder must understand to show the image, and whose meaning
        // the file does not say: it is valid, but no decoder can use it
        if (type == TypeNonOptional)
            throw JpegXlFormat.Unsupported("The JPEG XL image has an extra channel of an unknown kind that must be understood to show it (type 15).", "JPEG XL non-optional extra channel");

        if (type is (> TypeThermal and < TypeNonOptional) or > TypeOptional)
            throw JpegXlFormat.Invalid("an extra channel has a type that this version of the format does not define.");

        return new JpegXlExtraChannelInfo
        {
            Type = type,
            BitDepth = bitDepth,
            DimShift = dimShift,
            Name = name,
            IsAlphaAssociated = alphaAssociated,
            SpotColor = spot,
            CfaChannel = cfaChannel,
        };
    }
}
