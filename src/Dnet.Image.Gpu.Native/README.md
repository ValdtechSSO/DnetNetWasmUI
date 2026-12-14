# Dnet.Image.Gpu.Native

Desktop compute for straight-alpha RGBA8 images on .NET 10. The optional package uses [Brew.Wgpu 29.0.0.5](https://www.nuget.org/packages/Brew.Wgpu/29.0.0.5) and [wgpu-native](https://github.com/gfx-rs/wgpu-native). The host needs a compatible driver. Select a runtime identifier when publishing to include just the native library for that target.

| Host | Automatic selection | Explicit choices |
|---|---|---|
| macOS | Metal | Metal |
| Windows | Direct3D 12, then Vulkan | Direct3D12, Vulkan |
| Linux | Vulkan | Vulkan |

Use `Dnet.Image.Gpu` on NetWasm. The two packages share the filter and scene definitions, managed reference and WGSL sources. Native builds extract the shader fragments at compile time. No browser, JavaScript host or window is needed.

## Process a single image

```csharp
using Dnet.Image;
using Dnet.Image.Gpu.Native;

var pipeline = new GpuPipeline()
    .Resize(1280, 720, GpuSampling.Bicubic)
    .Contrast(112)
    .Saturation(126)
    .Sepia(75);
GpuResult result = pipeline.Run(photo);
Console.WriteLine(result.Backend);
Console.WriteLine(result.FallbackReason);
RgbaImage output = result.Image;
```

`Run` is synchronous. Auto replays the original on the managed CPU when the device is unavailable or the GPU reports an execution error. The result gives the actual backend and the reason for a fallback. Pass `GpuBackend.Cpu` for the managed reference. Requesting `GpuBackend.Metal`, `GpuBackend.Vulkan` or `GpuBackend.Direct3D12` is strict. One-shot calls open and close a device. Reuse a device for repeated work.

## Keep intermediate pixels resident

```csharp
using var device = GpuDevice.Open();
Console.WriteLine(device.Adapter);
using var image = device.Upload(photo);
image.Apply(new GpuPipeline().Blur3x3().Sharpen());
image.Apply(new GpuPipeline().Composite(logo, GpuBlendMode.Screen, 12, 8, 192));
var patch = image.ReadRegion(new(0, 0, 32, 32));
var final = image.Read();
```

Device operations are serialized. Finish configuring the pipeline and keep inputs stable during each call. Upload takes a snapshot. Apply submits ordered compute passes with up to two reusable scratch buffers in addition to the current frame. The original slot stays intact until submission succeeds. Read and ReadRegion wait for completion and return independent copies. A driver failure can surface during readback. A resident device never replays on the CPU. Reopen it and re-upload from the application after device loss. Dispose the surface to free its buffers. Disposing the device releases all remaining surfaces and their pipelines. Each 3840 × 2160 frame uses about 31.6 MiB before scratch storage, transfers and driver overhead.

`GpuDevice.Open` excludes adapters reported as CPU by default. Allow software only for explicit validation with `allowSoftware: true`. Inspect `device.Adapter` before reporting measurements. Actual selection depends on the system, the graphics driver and the native runtime.

## Operations and limits

- Point operations include invert, grayscale, brightness, threshold, contrast, saturation, sepia, posterization and a lookup ramp. Neighbourhood operations include blur, sharpen, convolution, erosion and dilation.
- Geometry supports nearest, bilinear and bicubic resize, flips, quarter turns and affine sampling. Composite uses Normal, Multiply, Screen, Darken, Lighten, Difference or Overlay. DrawScene submits vector commands. Boundary coverage and floating-point gradients can differ from the CPU renderer.
- Shader accepts trusted WGSL bodies with an optional managed delegate. A CPU replay needs this delegate for each custom shader. Never pass untrusted shader text to a graphics driver.
- Limits include 64 passes per pipeline, 512 commands per scene, 1,024 expanded commands per batch, 32 cached pipelines per device, a maximum side of 32,768 pixels and the selected device's storage binding limit.

## Validation

From the repository root run `dotnet run --project tools/e2e/image-native -c Release -- metal --benchmark`. Substitute `vulkan` or `d3d12` to check another adapter. For Mesa software validation use `vulkan --allow-software` without benchmarking. The checker requires the requested API, compares 37 cases byte for byte with the managed path, checks readback rectangles and resource disposal, and submits an invalid shader to test error handling. The optional hardware measurement rotates the CPU, upload and resident paths over two warm-ups and seven timed frames and verifies the entire output after every round.

Distributed under Apache-2.0. Retain the accompanying THIRD-PARTY-NOTICES.txt when redistributing the native runtime.
