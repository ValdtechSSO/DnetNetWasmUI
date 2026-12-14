# Dnet.Image.Gpu.Native

Assembly `Dnet.Image.Gpu.Native`. [Index](../README.md)

## GpuAdapter

```csharp
public sealed record GpuAdapter
```

Reported device name, graphics API and whether the driver identifies a CPU adapter.

- `public GpuAdapter(string Name, GpuBackend Backend, bool IsSoftware)`: Reported device name, graphics API and whether the driver identifies a CPU adapter.
- `public GpuBackend Backend { get; init; }`
- `public bool IsSoftware { get; init; }`
- `public string Name { get; init; }`

## GpuBackend

```csharp
public enum GpuBackend
```

Desktop adapter selection. Explicit graphics backends never fall back to the CPU.

- `Auto = 0`: Try the platform's hardware backends, then use managed code in GpuPipeline.Run.
- `Cpu = 4`: Use the shared managed reference implementation without opening a device.
- `Direct3D12 = 3`: Direct3D 12 on Windows.
- `Metal = 1`: Apple Metal.
- `Vulkan = 2`: Vulkan on Linux or Windows.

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

## GpuDevice

```csharp
public sealed class GpuDevice : IDisposable
```

Owns one native device, its cached compute pipelines and uploaded surfaces. Operations are serialized per device.

- `public GpuAdapter Adapter { get; }`: The adapter actually used for submissions.
- `public void Dispose()`: Release all remaining surfaces, cached kernels and the device.
- `public static GpuDevice Open(GpuBackend backend = 0, bool allowSoftware = false)`: Open a native compute device. Software drivers are excluded unless explicitly allowed.
- `public GpuSurface Upload(RgbaImage image)`: Copy straight-alpha RGBA8 pixels to a reusable resident surface.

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
- `public GpuResult Run(RgbaImage source, GpuBackend backend = 0)`: Execute once. Auto retries the original input on the managed CPU after a native failure.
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

Device-resident RGBA8 pixels. Reuse this surface to avoid transfers between image operations.

- `public int Height { get; }`: Current pixel height.
- `public int Width { get; }`: Current pixel width.
- `public void Apply(GpuPipeline pipeline)`: Submit all passes in order. Intermediate results stay on the device until Read or ReadRegion.
- `public void Dispose()`: Release resident storage. Disposing the owning device also releases the surface.
- `public RgbaImage Read()`: Wait for the submitted work and return an independent full-frame copy.
- `public RgbaImage ReadRegion(SceneRegion region)`: Read only the requested in-bounds rectangle into a new image.
