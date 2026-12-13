// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Diagnostics;

namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class ImageResourceLimits
{
    public const int DefaultMaxDimension = 32_768;

    public const long DefaultMaxFramePixels = 100_000_000;

    public const int DefaultMaxFrames = 1_000;

    public const long DefaultMaxTotalPixels = 1_000_000_000;

    public const long DefaultMaxEncodedBytes = 256L * 1024 * 1024;

    public const long DefaultMaxMetadataBytes = 16L * 1024 * 1024;

    public const long DefaultMaxLiveAllocationBytes = 512L * 1024 * 1024;

    public static ImageResourceLimits Default { get; } = new();

    public int MaxWidth
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            field = value;
        }
    } = DefaultMaxDimension;

    public int MaxHeight
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            field = value;
        }
    } = DefaultMaxDimension;

    public long MaxFramePixels
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            field = value;
        }
    } = DefaultMaxFramePixels;

    public int MaxFrames
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            field = value;
        }
    } = DefaultMaxFrames;

    public long MaxTotalPixels
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            field = value;
        }
    } = DefaultMaxTotalPixels;

    public long MaxEncodedBytes
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            field = value;
        }
    } = DefaultMaxEncodedBytes;

    public long MaxMetadataBytes
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            field = value;
        }
    } = DefaultMaxMetadataBytes;

    public long MaxLiveAllocationBytes
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            field = value;
        }
    } = DefaultMaxLiveAllocationBytes;

    internal void EnsureCanvasWithinLimits(long width, long height)
    {
        Debug.Assert(width > 0 && height > 0);
        if (width > MaxWidth)
            throw new ImageResourceLimitException(ImageResourceLimitKind.Width, MaxWidth, width);

        if (height > MaxHeight)
            throw new ImageResourceLimitException(ImageResourceLimitKind.Height, MaxHeight, height);

        // Both dimensions fit in 32 bits here: the product cannot overflow
        var pixels = width * height;
        if (pixels > MaxFramePixels)
            throw new ImageResourceLimitException(ImageResourceLimitKind.FramePixels, MaxFramePixels, pixels);
    }

    internal void EnsureLiveAllocationWithinLimit(long requestedBytes)
    {
        if (requestedBytes > MaxLiveAllocationBytes)
            throw new ImageResourceLimitException(ImageResourceLimitKind.LiveAllocationBytes, MaxLiveAllocationBytes, requestedBytes);
    }
}
