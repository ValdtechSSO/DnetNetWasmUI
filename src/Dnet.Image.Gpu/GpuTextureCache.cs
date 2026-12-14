using System.Runtime.InteropServices.JavaScript;

namespace Dnet.Image.Gpu;

/// <summary>Reusable RGBA8 textures with a least-recently-used byte budget. Await each operation before the next.</summary>
public sealed class GpuTextureCache : IDisposable
{
    private sealed record Entry(string Key, JSObject Handle, int Width, int Height);
    private readonly Dictionary<string, LinkedListNode<Entry>> entries = [];
    private readonly LinkedList<Entry> order = new();
    private readonly long budget;
    private bool disposed, busy;

    /// <summary>Create an empty cache. The default budget is 64 MiB of pixel data.</summary>
    public GpuTextureCache(long maximumBytes = 67108864)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumBytes);
        budget = maximumBytes;
    }

    /// <summary>Total logical texture bytes, excluding driver alignment and metadata.</summary>
    public long Bytes { get; private set; }

    /// <summary>Whether this key already has a resident texture.</summary>
    public bool Contains(string key) => entries.ContainsKey(key);

    private void Check()
    {
        if (disposed) throw new ObjectDisposedException(nameof(GpuTextureCache));
        if (busy) throw new InvalidOperationException("Await the current cache operation first.");
    }

    /// <summary>Upload or replace a named snapshot. Older textures are evicted as necessary.</summary>
    public async Task StoreAsync(string key, RgbaImage image)
    {
        Check();
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(image);
        GpuPipeline.CheckSize(image.Width, image.Height);
        int size = image.Pixels.Length;
        if (size > budget) throw new ArgumentException("Texture exceeds the cache budget.", nameof(image));
        busy = true;
        try
        {
            var handle = await UploadTexture(image.Pixels.ToArray(), image.Width, image.Height);
            string reason = GpuSurface.Reason(handle);
            if (reason.Length != 0)
            {
                handle.Dispose();
                throw new InvalidOperationException(reason);
            }
            if (entries.TryGetValue(key, out var old)) Remove(old);
            while (Bytes > budget - size) Remove(order.First!);
            entries.Add(key, order.AddLast(new Entry(key, handle, image.Width, image.Height)));
            Bytes += size;
        }
        finally { busy = false; }
    }

    /// <summary>Blend a cached texture over a resident destination without uploading or downloading either image.</summary>
    public async Task CompositeAsync(string key, GpuSurface destination, int x = 0, int y = 0,
        byte opacity = 255, GpuBlendMode mode = GpuBlendMode.Normal)
    {
        Check();
        ArgumentNullException.ThrowIfNull(destination);
        var node = entries[key];
        var item = node.Value;
        busy = true;
        try
        {
            await destination.CompositeAsync(item.Handle, item.Width, item.Height, x, y, GpuPipeline.BlendOptions(opacity, mode));
            order.Remove(node);
            order.AddLast(node);
        }
        finally { busy = false; }
    }

    private void Remove(LinkedListNode<Entry> node)
    {
        var item = node.Value;
        order.Remove(node);
        entries.Remove(item.Key);
        Bytes -= (long)item.Width * item.Height * 4;
        try { DestroyTexture(item.Handle); }
        finally { item.Handle.Dispose(); }
    }

    /// <summary>Release all remaining device textures.</summary>
    public void Dispose()
    {
        if (disposed) return;
        Check();
        while (order.First != null) Remove(order.First);
        disposed = true;
    }

    [JSImport("uploadTexture", "dnet.image.gpu")]
    private static extern Task<JSObject> UploadTexture(byte[] bytes, int width, int height);
    [JSImport("destroyTexture", "dnet.image.gpu")]
    private static extern void DestroyTexture(JSObject handle);
}
