// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Runtime.InteropServices;

namespace Dnet.Image.ModernFormats.Codecs;

[StructLayout(LayoutKind.Auto)]
internal readonly record struct HevcEncoderSettings(
    int Width,
    int Height,
    int BitDepth,
    int ChromaFormatIdc,
    int ColourPrimaries,
    int TransferCharacteristics,
    int MatrixCoeffs,
    bool FullRange,
    int ChromaSampleLocType,
    bool StillPicture,
    bool Lossless,
    int Quality,
    int Effort,
    int KeyFrameInterval = 0,
    bool Wavefront = false,
    bool OptimizeQuantization = false);
