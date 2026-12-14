# Dnet.Image.Gpu

Process RGBA8 images on NetWasm with WebGPU. The package references Dnet.Image and Dnet.Image.Scene (which uses Drawing and Typography). The SDK bundles the JavaScript module and WGSL compute kernels. The first GPU request acquires a device.

```csharp
using Dnet.Image.Gpu;

var pipeline = new GpuPipeline()
    .Resize(1280, 720)
    .Brightness(-12)
    .Convolution([0, -1, 0, -1, 5, -1, 0, -1, 0])
    .Composite(logo, 20, 20, opacity: 192);
GpuResult result = await pipeline.RunAsync(photo);
var filtered = result.Image;
var backend = result.Backend;
var reason = result.FallbackReason;
```

`GpuBackend.Auto` reports a reason if WebGPU fails and the managed fallback runs. Select `GpuBackend.WebGpu` to require WebGPU or `GpuBackend.Cpu` to bypass device acquisition. WebGPU requires a compatible browser in a secure context such as localhost or HTTPS. A browser can select a software adapter.

## Keep intermediate pixels resident

```csharp
using var surface = await GpuSurface.UploadAsync(photo);
await surface.ApplyAsync(new GpuPipeline().FlipHorizontal().Rotate90());
await surface.ApplyAsync(new GpuPipeline().Blur3x3().DrawScene(overlay));
var final = await surface.ReadAsync();
```

Upload makes a snapshot. Each call to ApplyAsync keeps the current input intact while recording the next batch and reuses up to two scratch buffers. ReadAsync returns an independent copy. Await each operation on a surface before starting another or disposing it. Resident surfaces require WebGPU. They do not retain CPU mirrors. A failed device requires a new upload. Devices and compiled pipelines are shared.

`GpuSurface.RenderAsync(scene)` starts with transparent device storage. Scene passes evaluate the recorded edges, winding rules, round strokes, clipped coverage, gradient stops and raster images in WGSL. Each path uses a 4×4 sample grid. The CPU uses double precision and approximates round stroke outlines with segments. GPU floating-point results can differ at boundaries. Text uses the Typography rasterizer. SVG filters and isolated groups already compiled to raster layers remain images.

## Operations and limits

- Invert, integer-mean grayscale, signed brightness, threshold, binomial blur, sharpen and custom convolution preserve alpha. Kernels use replicated edges, odd square sizes through 15×15, signed integer coefficients, positive integer divisors, division toward zero and saturated output.
- Flips, quarter turns, nearest or bilinear resize and affine transformation operate on all four channels. Bilinear interpolation uses eight fractional bits on straight RGBA. Affine maps are source-to-destination, with 14 fractional bits for the inverse, nearest sampling and transparent borders.
- Composite uses source-over blending, a byte opacity and integer pixel placement. Layer pixels are captured when adding the operation.
- A pipeline accepts 1–64 passes. GPU batches support up to 1,024 dispatches, 512 commands per scene and 4,096 edges per path. Images are limited to 32,768 pixels per side, the managed array limit and the applicable GPU buffer limit. GPU startup and transfer costs may dominate small images.

## Trusted shader code

```csharp
var swap = new GpuPipeline().Shader(
    "return colour.bgra;",
    (c, x, y) => new Dnet.Image.Rgba(c.Blue, c.Green, c.Red, c.Alpha));
```

The function body receives `colour: vec4u`, `x: i32` and `y: i32` and must return a `vec4u` with RGBA channels in 0–255. Use only application-controlled WGSL. Never build shader code from uploaded SVG or user input. A managed callback is required to run custom passes on the CPU.

Licensed under Apache-2.0. See LICENSE.md and the notices in Dnet.Image.
