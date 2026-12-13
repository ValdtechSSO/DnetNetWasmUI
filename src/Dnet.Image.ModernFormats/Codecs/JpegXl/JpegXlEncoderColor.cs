// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Runtime.InteropServices;

namespace Dnet.Image.ModernFormats.Codecs;

[StructLayout(LayoutKind.Auto)]
internal readonly record struct JpegXlEncoderColor(bool HasIccProfile, int WhitePoint, int Primaries, int TransferFunction)
{
    public static JpegXlEncoderColor Srgb => new(HasIccProfile: false, JpegXlColorEncoding.WhitePointD65, JpegXlColorEncoding.PrimariesSrgb, JpegXlColorEncoding.TransferSrgb);

    public static JpegXlEncoderColor IccProfile => new(HasIccProfile: true, JpegXlColorEncoding.WhitePointD65, JpegXlColorEncoding.PrimariesSrgb, JpegXlColorEncoding.TransferSrgb);

    public static JpegXlEncoderColor LinearSrgb => new(HasIccProfile: false, JpegXlColorEncoding.WhitePointD65, JpegXlColorEncoding.PrimariesSrgb, JpegXlColorEncoding.TransferLinear);

    public bool IsSrgb => this == Srgb;

    public static JpegXlEncoderColor? FromCicp(CicpColorDescription cicp)
    {
        ArgumentNullException.ThrowIfNull(cicp);
        (int Primaries, int WhitePoint)? primaries = cicp.ColorPrimaries switch
        {
            1 => (JpegXlColorEncoding.PrimariesSrgb, JpegXlColorEncoding.WhitePointD65),
            9 => (JpegXlColorEncoding.PrimariesRec2100, JpegXlColorEncoding.WhitePointD65),
            11 => (JpegXlColorEncoding.PrimariesP3, JpegXlColorEncoding.WhitePointDci),
            12 => (JpegXlColorEncoding.PrimariesP3, JpegXlColorEncoding.WhitePointD65),
            _ => null,
        };

        if (primaries is not { } value || cicp.TransferCharacteristics is not (1 or 8 or 13 or 16 or 17 or 18))
            return null;

        return new JpegXlEncoderColor(HasIccProfile: false, value.WhitePoint, value.Primaries, cicp.TransferCharacteristics);
    }
}
