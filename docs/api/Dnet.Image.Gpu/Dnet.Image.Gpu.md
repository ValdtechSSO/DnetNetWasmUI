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

## GpuPipeline

```csharp
public sealed class GpuPipeline
```

Ordered, alpha-preserving RGBA8 filters for NetWasm. One GPU upload and readback per run.

- `public GpuPipeline()`
- `public GpuPipeline Blur3x3()`: Blur with a 3×3 binomial kernel and replicated edges.
- `public GpuPipeline Brightness(int offset)`: Add a signed offset from -255 to 255 to each channel with saturation.
- `public GpuPipeline Grayscale()`: Replace RGB with the integer mean of the three channels.
- `public GpuPipeline Invert()`: Invert each RGB channel.
- `public Task<GpuResult> RunAsync(RgbaImage source, GpuBackend backend = 0)`: Snapshot the source and passes before dispatch. The source remains unchanged.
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
