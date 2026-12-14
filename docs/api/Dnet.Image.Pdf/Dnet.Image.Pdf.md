# Dnet.Image.Pdf

Assembly `Dnet.Image.Pdf`. [Index](../README.md)

## PdfDocument

```csharp
public sealed class PdfDocument
```

Build a PDF 1.4 document from RGBA8 images. Pages retain independent snapshots.

- `public PdfDocument()`
- `public int PageCount { get; }`: Number of pages added so far.
- `public void AddPage(RgbaImage image, PdfPageSize size)`: Centre a snapshot on a custom page while preserving its aspect ratio and alpha.
- `public void AddPage(RgbaImage image, double dpi = 72)`: Add a page at the specified pixel density, defaulting to one point per pixel.
- `public byte[] Encode()`: Return the entire document as an independent PDF byte array.
- `public void Save(Stream output)`: Write a complete PDF to an empty writable stream without seeking or closing it.

## PdfPageSize

```csharp
public struct PdfPageSize : IEquatable<PdfPageSize>
```

A PDF page measured in points (72 points per inch). Images fit inside the margin without cropping.

- `public PdfPageSize(double Width, double Height, double Margin = 0)`: A PDF page measured in points (72 points per inch). Images fit inside the margin without cropping.
- `public static PdfPageSize A4 { get; }`: Portrait A4.
- `public double Height { get; init; }`
- `public static PdfPageSize Letter { get; }`: Portrait US Letter.
- `public double Margin { get; init; }`
- `public double Width { get; init; }`
