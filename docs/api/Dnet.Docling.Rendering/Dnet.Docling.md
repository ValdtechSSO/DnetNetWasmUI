# Dnet.Docling

Assembly `Dnet.Docling.Rendering`. [Index](../README.md)

## DocumentRendering

```csharp
public static class DocumentRendering
```

Rasterizes the positioned content of converted pages.

- `public static RenderedPage RenderPage(this DoclingDocument document, int number, double scale = 1, PageRegion? region = null, int samples = 8)`: Renders a one-based page at the specified pixels per page unit. The optional region uses pixel coordinates before page rotation. Samples must be 4, 8 or 16.

## PageRegion

```csharp
public struct PageRegion : IEquatable<PageRegion>
```

Pixel rectangle relative to the upper left of an unrotated page.

- `public PageRegion(int X, int Y, int Width, int Height)`: Pixel rectangle relative to the upper left of an unrotated page.
- `public int Height { get; init; }`
- `public int Width { get; init; }`
- `public int X { get; init; }`
- `public int Y { get; init; }`

## PageRenderCache

```csharp
public sealed class PageRenderCache
```

Single-consumer least-recently-used cache for an immutable document snapshot. It also keeps the clip, group and mask buffers of its latest render for the next page.

- `public PageRenderCache(DoclingDocument document, int capacity = 33554432)`: Creates a cache with a byte limit for retained RGBA buffers. Working buffers kept between renders have a separate limit of the same size.
- `public RenderedPage RenderPage(int number, double scale = 1, PageRegion? region = null, int samples = 8)`: Returns a cached raster or renders a new page or region.

## RenderedPage

```csharp
public sealed class RenderedPage
```

Immutable page raster after clockwise page rotation.

- `public int Height { get; }`: Output height in pixels.
- `public int OutlinedWords { get; }`: Words painted using font outlines.
- `public ReadOnlySpan<byte> Pixels { get; }`: Top-down, row-major RGBA8 pixels.
- `public int PositionedWords { get; }`: Positioned words processed, including those outside the region.
- `public PageRegion Region { get; }`: Requested area before rotation.
- `public int Width { get; }`: Output width in pixels.
- `public byte[] ToPng()`: Encodes this raster as PNG.
