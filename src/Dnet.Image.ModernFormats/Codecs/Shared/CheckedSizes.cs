// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Diagnostics;

namespace Dnet.Image.ModernFormats.Codecs;

internal static class CheckedSizes
{
    public static int MaxBufferLength => Array.MaxLength;

    public static bool TryMultiply(long left, long right, out long result)
    {
        Debug.Assert(left >= 0 && right >= 0);
        if (left != 0 && right > long.MaxValue / left)
        {
            result = long.MaxValue;
            return false;
        }

        result = left * right;
        return true;
    }

    public static bool TryAdd(long left, long right, out long result)
    {
        Debug.Assert(left >= 0 && right >= 0);
        if (right > long.MaxValue - left)
        {
            result = long.MaxValue;
            return false;
        }

        result = left + right;
        return true;
    }

    public static bool TryAlignUp(long value, int alignment, out long result)
    {
        Debug.Assert(value >= 0 && alignment > 0);
        var remainder = value % alignment;
        if (remainder == 0)
        {
            result = value;
            return true;
        }

        return TryAdd(value, alignment - remainder, out result);
    }

    public static long GetRowLength(int width, int bytesPerPixel)
    {
        Debug.Assert(width >= 0 && bytesPerPixel > 0);
        return (long)width * bytesPerPixel;
    }

    public static long GetPixelCount(int width, int height)
    {
        Debug.Assert(width >= 0 && height >= 0);
        return (long)width * height;
    }

    public static bool TryGetVisibleByteCount(int width, int height, int bytesPerPixel, out long result)
        => TryMultiply(GetRowLength(width, bytesPerPixel), height, out result);

    public static ImageResourceLimitException CreateOverflowException(ImageResourceLimits limits)
        => new(ImageResourceLimitKind.LiveAllocationBytes, limits.MaxLiveAllocationBytes, requested: null);
}
