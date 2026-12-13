// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal static class Av1SuperRes
{
    public static void UpscaleRow(ReadOnlySpan<ushort> source, Span<ushort> destination, int downscaledWidth, int upscaledWidth, int maxX, int bitDepth)
    {
        var stepX = ((downscaledWidth << Av1Constants.SuperresScaleBits) + (upscaledWidth / 2)) / upscaledWidth;
        var err = (upscaledWidth * stepX) - (downscaledWidth << Av1Constants.SuperresScaleBits);
        var initialSubpelX = ((-((upscaledWidth - downscaledWidth) << (Av1Constants.SuperresScaleBits - 1)) + (upscaledWidth / 2)) / upscaledWidth)
            + (1 << (Av1Constants.SuperresExtraBits - 1)) - (err / 2);
        initialSubpelX &= Av1Constants.SuperresScaleMask;
        var maxSample = (1 << bitDepth) - 1;
        var filters = Av1Tables.UpscaleFilter;
        for (var x = 0; x < upscaledWidth; x++)
        {
            var srcX = -(1 << Av1Constants.SuperresScaleBits) + initialSubpelX + (x * stepX);
            var srcXPx = srcX >> Av1Constants.SuperresScaleBits;
            var srcXSubpel = (srcX & Av1Constants.SuperresScaleMask) >> Av1Constants.SuperresExtraBits;
            var filter = filters.Slice(srcXSubpel * Av1Constants.SuperresFilterTaps, Av1Constants.SuperresFilterTaps);
            var sum = 0;
            for (var k = 0; k < Av1Constants.SuperresFilterTaps; k++)
            {
                var sampleX = Math.Clamp(srcXPx + (k - Av1Constants.SuperresFilterOffset), 0, maxX);
                sum += source[sampleX] * filter[k];
            }

            destination[x] = (ushort)Math.Clamp((sum + (1 << (Av1Constants.FilterBits - 1))) >> Av1Constants.FilterBits, 0, maxSample);
        }
    }
}
