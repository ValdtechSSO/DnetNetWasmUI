global using System.Globalization;
global using System.Text;
global using System.Diagnostics.CodeAnalysis;

namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class ImageCodecContext
{
    internal ImageCodecContext(ImageDecodeLimits limits, long maxWorkingBytes)
    {
        if (limits.MaxPixels < 1 || limits.MaxFrames < 1 || limits.MaxMetadataBytes < 0)
            throw new InvalidDataException("Invalid decode limits.");
        Limits = new ImageResourceLimits
        {
            MaxLiveAllocationBytes = maxWorkingBytes,
            MaxFramePixels = Math.Min(limits.MaxPixels, 64 * 1024 * 1024),
            MaxTotalPixels = Math.Min(limits.MaxPixels, 64 * 1024 * 1024),
            MaxMetadataBytes = limits.MaxMetadataBytes,
            MaxEncodedBytes = limits.MaxInputBytes,
            MaxFrames = limits.MaxFrames
        };
        Tracker = new InputResourceTracker(Limits);
        Scope = new AllocationScope(Limits);
    }

    internal bool Wide { get; init; }
    internal ImageResourceLimits Limits { get; }
    internal InputResourceTracker Tracker { get; }
    internal AllocationScope Scope { get; }
    internal CancellationToken CancellationToken => default;
    internal ImageCodecContext Configuration => this;
    internal int MaxDegreeOfParallelism => 1;
    internal bool TryConsumeYield() => false;
}

internal sealed class ImageDecodeRequest
{
    internal PixelFormat PixelFormat => PixelFormat.Rgba32;
    internal Rectangle? Region => null;
    internal Rectangle GetRegion(Size size, ImageFormat format) => new(0, 0, size.Width, size.Height);
}

internal sealed class AllocationScope(ImageResourceLimits limits)
{
    internal ImageResourceLimits Limits => limits;
    private long live;

    internal PooledBuffer Rent(int length, AllocationKind kind, bool clear = true)
    {
        if (length < 0) throw new InvalidDataException("Invalid buffer size.");
        Limits.EnsureLiveAllocationWithinLimit(live + length);
        live += length;
        return new PooledBuffer(this, length);
    }

    internal void Release(int length) => live -= length;
}

internal sealed class PooledBuffer(AllocationScope scope, int length) : IDisposable
{
    private byte[]? storage = new byte[length];
    internal int Length => length;
    internal int Capacity => length;
    internal byte[] RawBuffer => storage ?? throw new ObjectDisposedException(nameof(PooledBuffer));
    internal Span<byte> Span => RawBuffer;
    public void Dispose()
    {
        if (storage == null) return;
        scope.Release(length);
        storage = null;
    }
}

internal static class DefaultPixelFormats
{
    internal static PixelFormat ForAvif(bool gray, bool alpha, int depth) => ForJpegXl(gray, alpha, depth > 8);
    internal static PixelFormat ForHeic(bool gray, bool alpha, int depth) => ForAvif(gray, alpha, depth);
    internal static PixelFormat ForJpegXl(bool gray, bool alpha, bool wide)
    {
        if (alpha) return wide ? PixelFormat.Rgba64 : PixelFormat.Rgba32;
        if (gray) return wide ? PixelFormat.Gray16 : PixelFormat.Gray8;
        return wide ? PixelFormat.Rgb48 : PixelFormat.Rgb24;
    }

    internal static PixelFormat ForJpegXlFloatingPoint(bool gray, bool alpha, bool half) =>
        half ? PixelFormat.RgbaHalf : PixelFormat.RgbaFloat;
}

// NetWasm runs the codec on the calling thread, in deterministic row and group order.
internal static class RowBands
{
    internal const long MinPixelsForParallelism = 64 * 1024;
    internal static int GetWorkerCount(Size size, int maxDegreeOfParallelism) => 1;
    internal static int GetBandStart(int height, int band, int bands) => (int)((long)height * band / bands);
    internal static void RunParallel(int count, Action<int> action)
    {
        for (int i = 0; i < count; i++) action(i);
    }
}

internal static class JpegXlGroupWorkers
{
    internal static int GetWorkerCount(int maxDegreeOfParallelism, int groupCount, long pixelCount) => 1;
    internal static void Run<T>(int count, int groups, Func<T> create, Action<T, int> run) where T : IDisposable
    {
        using var worker = create();
        for (int i = 0; i < groups; i++) run(worker, i);
    }
}
