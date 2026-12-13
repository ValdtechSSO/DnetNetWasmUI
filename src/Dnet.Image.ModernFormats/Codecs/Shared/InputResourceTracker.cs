// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class InputResourceTracker
{
    public InputResourceTracker(ImageResourceLimits limits)
    {
        ArgumentNullException.ThrowIfNull(limits);
        Limits = limits;
    }

    public ImageResourceLimits Limits { get; }

    public int Frames { get; private set; }

    public long TotalPixels { get; private set; }

    public long EncodedBytes { get; private set; }

    public long MetadataBytes { get; private set; }

    public void ChargeFrame(Size canvas, bool isPoster = false)
    {
        var frames = Frames + 1L;
        if (frames > Limits.MaxFrames)
            throw new ImageResourceLimitException(ImageResourceLimitKind.Frames, Limits.MaxFrames, frames);

        var totalPixels = TotalPixels;
        if (!isPoster)
        {
            totalPixels = Charge(totalPixels, canvas.Area, Limits.MaxTotalPixels, ImageResourceLimitKind.TotalPixels);
        }

        Frames = (int)frames;
        TotalPixels = totalPixels;
    }

    public void ChargeScannedFrame()
    {
        var frames = Frames + 1L;
        if (frames > Limits.MaxFrames)
            throw new ImageResourceLimitException(ImageResourceLimitKind.Frames, Limits.MaxFrames, frames);

        Frames = (int)frames;
    }

    public void ChargeHiddenPixels(long count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        TotalPixels = Charge(TotalPixels, count, Limits.MaxTotalPixels, ImageResourceLimitKind.TotalPixels);
    }

    public void ChargeEncodedBytes(long count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        EncodedBytes = Charge(EncodedBytes, count, Limits.MaxEncodedBytes, ImageResourceLimitKind.EncodedBytes);
    }

    public void ChargeMetadataBytes(long count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        MetadataBytes = Charge(MetadataBytes, count, Limits.MaxMetadataBytes, ImageResourceLimitKind.MetadataBytes);
    }

    public void EnsureMetadataBytesAvailable(long count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        _ = Charge(MetadataBytes, count, Limits.MaxMetadataBytes, ImageResourceLimitKind.MetadataBytes);
    }

    private static long Charge(long current, long count, long limit, ImageResourceLimitKind kind)
    {
        // Saturating addition: the requested value is reported even when it would overflow
        var requested = count > long.MaxValue - current ? long.MaxValue : current + count;
        if (requested > limit)
            throw new ImageResourceLimitException(kind, limit, requested);

        return requested;
    }
}
