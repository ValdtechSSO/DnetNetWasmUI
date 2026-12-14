# Dnet.Image.Gpu

Assembly `Dnet.Image.Gpu`. [Index](../README.md)

## GpuBackend

```csharp
public enum GpuBackend
```

Device selection for an RGBA8 compute pipeline.

- `Auto = 0`: Try WebGPU, then replay on the CPU if unavailable.
- `Cpu = 2`: Run in managed code without requesting a GPU device.
- `WebGpu = 1`: Require WebGPU. A device or shader error fails the call.

## GpuBlendMode

```csharp
public enum GpuBlendMode
```

Colour blend function applied before source-over alpha compositing.

- `Darken = 3`: Keep the darker channel.
- `Difference = 5`: Absolute channel difference.
- `Lighten = 4`: Keep the lighter channel.
- `Multiply = 1`: Multiply normalized channels.
- `Normal = 0`: Unmodified source colour.
- `Overlay = 6`: Multiply or screen according to the backdrop.
- `Screen = 2`: Multiply inverted channels and invert the result.

## GpuPipeline

```csharp
public sealed class GpuPipeline
```

Ordered RGBA8 filters, geometry and compositing. One image upload and readback per run.

- `public GpuPipeline()`
- `public GpuPipeline Affine(SceneTransform transform, int width, int height)`: Apply a source-to-destination affine transform with nearest-neighbour sampling and transparent borders.
- `public GpuPipeline Blur3x3()`: Blur with a 3×3 binomial kernel and replicated edges.
- `public GpuPipeline Brightness(int offset)`: Add a signed offset from -255 to 255 to each channel with saturation.
- `public GpuPipeline Composite(RgbaImage layer, GpuBlendMode mode, int x = 0, int y = 0, byte opacity = 255)`: Composite a snapshot of a layer using a separable colour blend mode.
- `public GpuPipeline Composite(RgbaImage layer, int x = 0, int y = 0, byte opacity = 255)`: Snapshot and composite an RGBA8 layer with source-over blending, clipping to the destination.
- `public GpuPipeline Contrast(int percent)`: Adjust contrast around 128. A value of 100 preserves the original channels.
- `public GpuPipeline Convolution(ReadOnlySpan<int> weights, int divisor = 1, int bias = 0)`: Apply a row-major odd square RGB kernel up to 15×15 with replicated edges, integer division and bias.
- `public GpuPipeline Dilate(int radius = 1)`: Take each channel's maximum over a square neighbourhood, extending edge samples.
- `public GpuPipeline DrawScene(ImageScene scene)`: Draw a recorded scene at its original logical coordinates over the current surface.
- `public GpuPipeline Erode(int radius = 1)`: Take each channel's minimum over a square neighbourhood, extending edge samples.
- `public GpuPipeline FlipHorizontal()`: Mirror horizontally.
- `public GpuPipeline FlipVertical()`: Mirror vertically.
- `public GpuPipeline Grayscale()`: Replace RGB with the integer mean of the three channels.
- `public GpuPipeline Invert()`: Invert each RGB channel.
- `public GpuPipeline Lookup(ReadOnlySpan<byte> rgba)`: Map each RGB channel through 256 interleaved RGBA entries. Table alpha is ignored.
- `public GpuPipeline Posterize(int levels)`: Quantize RGB independently to between 2 and 256 levels.
- `public GpuPipeline Resize(int width, int height, GpuSampling sampling = 1)`: Resize all four channels using pixel-centre coordinates.
- `public GpuPipeline Rotate90(int turns = 1)`: Rotate clockwise by a signed number of quarter turns.
- `public Task<GpuResult> RunAsync(RgbaImage source, GpuBackend backend = 0)`: Snapshot source and passes before dispatch. Auto replays the original on CPU if WebGPU fails.
- `public GpuPipeline Saturation(int percent)`: Adjust saturation around integer luminance. Zero removes chroma and 100 is neutral.
- `public GpuPipeline Sepia(byte strength = 255)`: Apply a sepia colour matrix at the supplied strength.
- `public GpuPipeline Shader(string body, Func<Rgba, int, int, Rgba> cpu = null)`: Add a trusted WGSL function body receiving colour (vec4u), x and y (i32), returning a vec4u in 0..255. Supply a CPU equivalent for fallback.
- `public GpuPipeline Sharpen()`: Sharpen with five times the centre minus its four axial neighbours.
- `public GpuPipeline Threshold(byte cutoff)`: Set RGB to white if the integer mean reaches the cutoff, otherwise black.

## GpuResult

```csharp
public sealed record GpuResult
```

Independent output pixels, the backend used and the reason for any automatic fallback.

- `public GpuResult(RgbaImage Image, GpuBackend Backend, string FallbackReason)`: Independent output pixels, the backend used and the reason for any automatic fallback.
- `public GpuBackend Backend { get; init; }`
- `public string FallbackReason { get; init; }`
- `public RgbaImage Image { get; init; }`

## GpuSampling

```csharp
public enum GpuSampling
```

Sampling used for resizing straight-alpha RGBA8 images.

- `Bicubic = 2`: Four-tap Catmull-Rom interpolation per axis with replicated borders.
- `Bilinear = 1`: Bilinear interpolation with eight fractional bits per axis.
- `Nearest = 0`: Closest pixel centre.

## GpuSurface

```csharp
public sealed class GpuSurface : IDisposable
```

A WebGPU-only image with reusable device buffers. Dispose after the last operation completes.

- `public int Height { get; }`: Current surface height.
- `public int Width { get; }`: Current surface width.
- `public Task ApplyAsync(GpuPipeline pipeline)`: Execute in order without downloading pixels. Subsequent calls reuse the device storage.
- `public void Dispose()`: Release all device buffers. Await pending calls before disposal.
- `public Task<RgbaImage> ReadAsync()`: Read a new independent RGBA8 copy without consuming the resident image.
- `public Task<RgbaImage> ReadRegionAsync(SceneRegion region)`: Download only the given in-bounds rectangle without discarding the device image.
- `public static Task<GpuSurface> RenderAsync(ImageScene scene)`: Allocate a transparent surface and rasterize a scene on the GPU.
- `public static Task<GpuSurface> UploadAsync(RgbaImage image)`: Upload an independent snapshot. Throws when WebGPU is unavailable.

## GpuTextureCache

```csharp
public sealed class GpuTextureCache : IDisposable
```

Reusable RGBA8 textures with a least-recently-used byte budget. Await each operation before the next.

- `public GpuTextureCache(long maximumBytes = 67108864)`: Create an empty cache. The default budget is 64 MiB of pixel data.
- `public long Bytes { get; }`: Total logical texture bytes, excluding driver alignment and metadata.
- `public Task CompositeAsync(string key, GpuSurface destination, int x = 0, int y = 0, byte opacity = 255, GpuBlendMode mode = 0)`: Blend a cached texture over a resident destination without uploading or downloading either image.
- `public bool Contains(string key)`: Whether this key already has a resident texture.
- `public void Dispose()`: Release all remaining device textures.
- `public Task StoreAsync(string key, RgbaImage image)`: Upload or replace a named snapshot. Older textures are evicted as necessary.
