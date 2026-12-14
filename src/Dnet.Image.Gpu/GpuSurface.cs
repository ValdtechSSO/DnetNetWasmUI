using System.Runtime.InteropServices.JavaScript;
using Dnet.Image.Scene;

namespace Dnet.Image.Gpu;

/// <summary>A WebGPU-only image with reusable device buffers. Dispose after the last operation completes.</summary>
public sealed class GpuSurface : IDisposable
{
    private readonly JSObject handle;
    private bool busy, disposed;

    private GpuSurface(JSObject handle, int width, int height) => (this.handle, Width, Height) = (handle, width, height);

    /// <summary>Current surface width.</summary>
    public int Width { get; private set; }
    /// <summary>Current surface height.</summary>
    public int Height { get; private set; }

    /// <summary>Upload an independent snapshot. Throws when WebGPU is unavailable.</summary>
    public static Task<GpuSurface> UploadAsync(RgbaImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        GpuPipeline.CheckSize(image.Width, image.Height);
        return Create(image.Pixels.ToArray(), image.Width, image.Height);
    }

    /// <summary>Allocate a transparent surface and rasterize a scene on the GPU.</summary>
    public static async Task<GpuSurface> RenderAsync(ImageScene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        GpuPipeline.CheckSize(scene.Width, scene.Height);
        var surface = await Create([], scene.Width, scene.Height);
        try
        {
            await surface.ApplyAsync(new GpuPipeline().DrawScene(scene));
            return surface;
        }
        catch { surface.Dispose(); throw; }
    }

    internal static async Task<GpuSurface> Create(byte[] pixels, int width, int height)
    {
        var handle = await Upload(pixels, width, height);
        string error = Reason(handle);
        if (error.Length == 0) return new(handle, width, height);
        handle.Dispose();
        throw new InvalidOperationException(error);
    }

    private void Enter()
    {
        if (disposed) throw new ObjectDisposedException(nameof(GpuSurface));
        if (busy) throw new InvalidOperationException("Await the current surface operation first.");
        busy = true;
    }

    /// <summary>Execute in order without downloading pixels. Subsequent calls reuse the device storage.</summary>
    public Task ApplyAsync(GpuPipeline pipeline)
    {
        ArgumentNullException.ThrowIfNull(pipeline);
        return Execute(pipeline.Snapshot());
    }

    internal async Task Execute(GpuPipeline.Pass[] passes)
    {
        Enter();
        try
        {
            int w = Width, h = Height;
            using var batch = Begin();
            foreach (var p in passes)
            {
                var (dw, dh) = p.Size(w, h);
                int[] args = [w, h, dw, dh, p.Op, p.A, p.B, p.C, p.D, p.E];
                if (p.Scene != null)
                {
                    if (p.Scene.Count > 512) throw new InvalidOperationException("GPU scene exceeds 512 commands.");
                    foreach (var cmd in p.Scene.Commands) Append(batch, args, ScenePacket.Encode(cmd), "");
                }
                else Append(batch, args, p.Data ?? [], p.Shader ?? "");
                w = dw;
                h = dh;
            }
            string error = await Dispatch(handle, batch);
            if (error.Length != 0) throw new InvalidOperationException(error);
            Width = w;
            Height = h;
        }
        finally { busy = false; }
    }

    /// <summary>Read a new independent RGBA8 copy without consuming the resident image.</summary>
    public async Task<RgbaImage> ReadAsync()
    {
        Enter();
        try
        {
            using var result = await Download(handle, checked(Width * Height * 4));
            string error = Reason(result);
            if (error.Length != 0) throw new InvalidOperationException(error);
            return RgbaImage.TakeOwnership(ReadPixels(result), Width, Height);
        }
        finally { busy = false; }
    }

    /// <summary>Release all device buffers. Await pending calls before disposal.</summary>
    public void Dispose()
    {
        if (disposed) return;
        if (busy) throw new InvalidOperationException("Await the current surface operation first.");
        disposed = true;
        try { Release(handle); }
        finally { handle.Dispose(); }
    }

    [JSImport("upload", "dnet.image.gpu")]
    private static extern Task<JSObject> Upload(byte[] pixels, int width, int height);
    [JSImport("begin", "dnet.image.gpu")]
    private static extern JSObject Begin();
    [JSImport("append", "dnet.image.gpu")]
    private static extern void Append(JSObject batch, int[] args, byte[] bytes, string shader);
    [JSImport("dispatch", "dnet.image.gpu")]
    private static extern Task<string> Dispatch(JSObject handle, JSObject batch);
    [JSImport("download", "dnet.image.gpu")]
    private static extern Task<JSObject> Download(JSObject handle, int size);
    [JSImport("release", "dnet.image.gpu")]
    private static extern void Release(JSObject handle);
    [JSImport("reason", "dnet.image.gpu")]
    private static extern string Reason(JSObject result);
    [JSImport("pixels", "dnet.image.gpu")]
    private static extern byte[] ReadPixels(JSObject result);
}
