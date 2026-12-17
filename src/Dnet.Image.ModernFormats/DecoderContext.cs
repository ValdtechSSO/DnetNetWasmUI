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

// Tracks the scratch memory of one encode or decode and reuses released arrays of the same length.
// A codec is driven from a single thread, so a scope needs no locking.
internal sealed class AllocationScope(ImageResourceLimits limits)
{
    // Smaller arrays cost less to allocate than to track.
    private const int MinKeptLength = 4096;
    // Bounds the search however many buffers a crafted file releases.
    private const int MaxKeptArrays = 64;

    internal ImageResourceLimits Limits => limits;
    private long live, peak, kept;
    // Released arrays, oldest first.
    private readonly List<byte[]> free = [];

    internal PooledBuffer Rent(int length, AllocationKind kind, bool clear = true)
    {
        if (length < 0) throw new InvalidDataException("Invalid buffer size.");
        Limits.EnsureLiveAllocationWithinLimit(live + length);
        live += length;
        if (live > peak) peak = live;
        byte[]? array = null;
        if (length >= MinKeptLength)
        {
            // The most recently released array is the likeliest to still be in the processor cache.
            for (int i = free.Count - 1; i >= 0; i--)
            {
                if (free[i].Length != length) continue;
                array = free[i];
                free.RemoveAt(i);
                kept -= length;
                if (clear) Array.Clear(array);
                break;
            }
        }
        // Live and kept arrays together stay within twice the largest live total reached so far,
        // and within the caller's ceiling, whatever sizes a crafted file requests.
        long budget = Math.Min(2 * peak, limits.MaxLiveAllocationBytes);
        while (free.Count != 0 && live + kept > budget) Drop();
        return new PooledBuffer(this, array ?? new byte[length]);
    }

    internal void Release(byte[] array)
    {
        live -= array.Length;
        if (array.Length < MinKeptLength) return;
        if (free.Count == MaxKeptArrays) Drop();
        free.Add(array);
        kept += array.Length;
    }

    private void Drop()
    {
        kept -= free[0].Length;
        free.RemoveAt(0);
    }
}

internal sealed class PooledBuffer : IDisposable
{
    private readonly AllocationScope scope;
    private byte[]? storage;

    internal PooledBuffer(AllocationScope scope, byte[] array)
    {
        this.scope = scope;
        storage = array;
        Length = array.Length;
    }

    internal int Length { get; }
    internal int Capacity => Length;
    internal byte[] RawBuffer => storage ?? throw new ObjectDisposedException(nameof(PooledBuffer));
    internal Span<byte> Span => RawBuffer;
    public void Dispose()
    {
        var array = storage;
        if (array == null) return;
        storage = null;
        scope.Release(array);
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
