# Dnet.Image.Gpu

Run RGBA8 image filters with WebGPU from a NetWasm application targeting `net10.0-netwasm`. The NetWasm SDK bundles the included JavaScript module and WGSL compute shader. The package depends on Dnet.Image. Device acquisition is lazy.

```csharp
using Dnet.Image.Gpu;

var filters = new GpuPipeline().Brightness(-12).Blur3x3().Sharpen();
GpuResult result = await filters.RunAsync(photo);
var filtered = result.Image;
var backend = result.Backend;
var reason = result.FallbackReason;
```

Pipelines hold 1 to 64 ordered passes. They support invert, integer-mean grayscale, signed brightness, threshold, 3×3 binomial blur and sharpening. Each pass preserves the source alpha and operates on straight RGB, including hidden colour. Convolutions replicate border pixels. Source pixels and passes are snapshotted on entry. The output is independent of the source.

WebGPU requires a compatible browser and secure context such as HTTPS or localhost. `GpuBackend.Auto` reports a reason when WebGPU is unavailable or dispatch fails and the managed fallback runs. Select `GpuBackend.WebGpu` to require WebGPU or `GpuBackend.Cpu` to bypass device acquisition. The browser may choose a software adapter. A WebGPU result identifies the API, not the physical device.

A chain uses one GPU upload, two alternating storage buffers and one readback. The device and pipeline are shared across runs. Per-run buffers are destroyed after readback. Transfer and startup costs can dominate small images. There is no automatic performance threshold.

Licensed under Apache-2.0. See LICENSE.md and the notices in Dnet.Image.
