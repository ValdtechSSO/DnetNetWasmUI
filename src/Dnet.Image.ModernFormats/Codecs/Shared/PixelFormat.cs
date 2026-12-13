// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal enum PixelFormat
{
    Unknown = 0,

    Rgba32 = 1,

    Bgra32 = 2,

    Rgb24 = 3,

    Rgba64 = 4,

    Gray8 = 5,

    Gray16 = 6,

    RgbaFloat = 7,

    RgbaHalf = 8,

    La16 = 9,

    La32 = 10,

    Rgb48 = 11,

    A8 = 12,

    Argb32 = 13,

    Abgr32 = 14,

    Bgr565 = 15,

    Rgba1010102 = 16,

    Cmyk32 = 17,

    Cmyk64 = 18,

    GrayFloat = 19,

    GrayHalf = 20,

    LaFloat = 21,

    LaHalf = 22,
}
