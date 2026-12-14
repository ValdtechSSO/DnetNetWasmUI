using System;
using System.Runtime.InteropServices.JavaScript;
using System.Threading.Tasks;
using Dnet.Image;
using Dnet.Image.Gpu;
using Dnet.Image.Scene;

public static class GraphicsBenchmark
{
    private const int Width = 3840, Height = 2160;
    private static SceneLayers? layers;
    private static GpuSurface? surface;
    private static GpuTextureCache? textures;
    private static RgbaImage? input, result, tile;
    private static int frame;

    [JSExport("setupGraphics")]
    public static async Task<int> Setup(int mode)
    {
        frame = 0;
        if (mode < 2)
        {
            var background = new SceneRecorder(Width, Height);
            background.FillRectangle(0, 0, Width, Height, new Rgba(15, 34, 55, 255));
            var overlay = new SceneRecorder(192, 128);
            overlay.FillEllipse(96, 64, 90, 62, new Rgba(241, 97, 63, 180));
            layers = new SceneLayers(Width, Height);
            layers.Add(new(background.Finish()));
            layers.Add(new(overlay.Finish(), 800, 700));
            layers.Update();
        }
        else
        {
            var data = new byte[Width * Height * 4];
            for (int i = 0; i < data.Length; i++) data[i] = (byte)((i * 73 ^ i >> 4) & 255);
            input = RgbaImage.TakeOwnership(data, Width, Height);
            tile = new RgbaImage(data.AsSpan(0, 512 * 512 * 4), 512, 512);
            if (mode is 4 or 5)
            {
                surface = await GpuSurface.UploadAsync(input);
                textures = new GpuTextureCache();
                await textures.StoreAsync("tile", tile);
            }
        }
        return Width * Height;
    }

    [JSExport("drawGraphics")]
    public static async Task<int> Draw(int mode)
    {
        if (mode < 2)
        {
            if (mode == 0) layers!.Invalidate(new SceneRegion(0, 0, Width, Height));
            layers![1] = layers[1] with { X = 800 + (++frame % 2) * 32 };
            var region = layers.Update();
            return region.Width * region.Height;
        }
        // Repeat the same sequence on the previous frame. Region readback waits for all passes.
        var pipeline = new GpuPipeline().Contrast(110).Saturation(120).Sepia(55);
        if (mode is 4 or 5)
        {
            await surface!.ApplyAsync(pipeline);
            await textures!.CompositeAsync("tile", surface, 320, 200, 190, GpuBlendMode.Screen);
            result = mode == 4 ? await surface.ReadRegionAsync(new SceneRegion(320, 200, 512, 512))
                : await surface.ReadAsync();
        }
        else
        {
            pipeline.Composite(tile!, GpuBlendMode.Screen, 320, 200, 190);
            result = (await pipeline.RunAsync(result ?? input!, mode == 2 ? GpuBackend.Cpu : GpuBackend.WebGpu)).Image;
        }
        return result.Width * result.Height;
    }

    [JSExport("finishGraphics")]
    public static async Task<int> Finish(int mode)
    {
        if (mode is 4 or 5)
        {
            result = await surface!.ReadAsync();
            surface.Dispose();
            textures!.Dispose();
        }
        return mode < 2 ? Hash(layers!.Pixels) : Hash(result!.Pixels);
    }

    private static int Hash(ReadOnlySpan<byte> pixels)
    {
        int hash = 17;
        foreach (byte value in pixels) hash = unchecked((hash ^ value) * 16777619);
        return hash;
    }
}
