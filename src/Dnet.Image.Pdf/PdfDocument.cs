using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace Dnet.Image.Pdf;

/// <summary>A PDF page measured in points (72 points per inch). Images fit inside the margin without cropping.</summary>
public readonly record struct PdfPageSize(double Width, double Height, double Margin = 0)
{
    /// <summary>Portrait A4.</summary>
    public static PdfPageSize A4 => new(595.276, 841.89);

    /// <summary>Portrait US Letter.</summary>
    public static PdfPageSize Letter => new(612, 792);

    internal void Validate()
    {
        if (!(Width is >= 1 and <= 14400 && Height is >= 1 and <= 14400
            && Margin >= 0 && Math.Min(Width, Height) - 2 * Margin >= 1))
            throw new ArgumentOutOfRangeException(nameof(PdfPageSize), "Invalid page dimensions or margin.");
    }
}

/// <summary>Build a PDF 1.4 document from RGBA8 images. Pages retain independent snapshots.</summary>
public sealed class PdfDocument
{
    private readonly List<(RgbaImage Image, PdfPageSize Size)> pages = [];

    /// <summary>Number of pages added so far.</summary>
    public int PageCount => pages.Count;

    /// <summary>Add a page at the specified pixel density, defaulting to one point per pixel.</summary>
    public void AddPage(RgbaImage image, double dpi = 72)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (!double.IsFinite(dpi) || dpi <= 0) throw new ArgumentOutOfRangeException(nameof(dpi));
        AddPage(image, new PdfPageSize(image.Width * 72d / dpi, image.Height * 72d / dpi));
    }

    /// <summary>Centre a snapshot on a custom page while preserving its aspect ratio and alpha.</summary>
    public void AddPage(RgbaImage image, PdfPageSize size)
    {
        ArgumentNullException.ThrowIfNull(image);
        size.Validate();
        pages.Add((new RgbaImage(image.Pixels, image.Width, image.Height), size));
    }

    /// <summary>Return the entire document as an independent PDF byte array.</summary>
    public byte[] Encode()
    {
        using var buffer = new MemoryStream();
        Save(buffer);
        return buffer.ToArray();
    }

    /// <summary>Write a complete PDF to an empty writable stream without seeking or closing it.</summary>
    public void Save(Stream output)
    {
        ArgumentNullException.ThrowIfNull(output);
        if (!output.CanWrite || (output.CanSeek && (output.Length != 0 || output.Position != 0)))
            throw new ArgumentException("Expected an empty writable stream.", nameof(output));
        if (pages.Count == 0) throw new InvalidOperationException("Add at least one page.");
        var writer = new Writer(output);
        writer.Begin();
        foreach (var (image, size) in pages) writer.Page(image, size);
        writer.Finish();
    }

    // Objects 1 and 2 are the catalog and page tree. Write the tree after the pages
    // so transparent pages can allocate one extra object without a pre-scan.
    private sealed class Writer(Stream output)
    {
        private readonly List<long> offsets = [0, 0, 0];
        private readonly List<int> pageIds = [];
        private long position;

        private static string Number(double n) => n.ToString("0.######", CultureInfo.InvariantCulture);

        private void Write(ReadOnlySpan<byte> bytes)
        {
            output.Write(bytes);
            position += bytes.Length;
        }

        private void Text(string text) => Write(Encoding.ASCII.GetBytes(text));

        private int Object()
        {
            int id = offsets.Count;
            offsets.Add(position);
            Text($"{id} 0 obj\n");
            return id;
        }

        public void Begin()
        {
            Write("%PDF-1.4\n%"u8);
            Write([0xe2, 0xe3, 0xcf, 0xd3, 10]);
            offsets[1] = position;
            Text("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        }

        private int Data(string dictionary, ReadOnlySpan<byte> data)
        {
            int id = Object();
            Text($"<< {dictionary}/Length {data.Length} >>\nstream\n");
            Write(data);
            Text("\nendstream\nendobj\n");
            return id;
        }

        private int Plane(RgbaImage image, bool alpha, int mask = 0)
        {
            using var compressed = new MemoryStream();
            var row = new byte[image.Width * (alpha ? 1 : 3)];
            using (var zlib = new ZLibStream(compressed, CompressionLevel.Fastest, leaveOpen: true))
            {
                var pixels = image.Pixels;
                int i = 0;
                for (int y = 0; y < image.Height; y++)
                {
                    int j = 0;
                    for (int x = 0; x < image.Width; x++, i += 4)
                    {
                        if (alpha) row[j++] = pixels[i + 3];
                        else
                        {
                            row[j++] = pixels[i];
                            row[j++] = pixels[i + 1];
                            row[j++] = pixels[i + 2];
                        }
                    }
                    zlib.Write(row);
                }
            }
            string colour = alpha ? "/DeviceGray" : "/DeviceRGB";
            string extra = mask == 0 ? "" : $"/SMask {mask} 0 R ";
            return Data($"/Type /XObject /Subtype /Image /Width {image.Width} /Height {image.Height} " +
                $"/ColorSpace {colour} /BitsPerComponent 8 /Filter /FlateDecode {extra}",
                compressed.GetBuffer().AsSpan(0, (int)compressed.Length));
        }

        public void Page(RgbaImage image, PdfPageSize page)
        {
            int mask = 0;
            for (int i = 3; i < image.Pixels.Length; i += 4)
                if (image.Pixels[i] != 255) { mask = Plane(image, true); break; }
            int rgb = Plane(image, false, mask);
            double scale = Math.Min((page.Width - 2 * page.Margin) / image.Width,
                (page.Height - 2 * page.Margin) / image.Height);
            double w = image.Width * scale, h = image.Height * scale;
            string matrix = $"{Number(w)} 0 0 {Number(h)} {Number((page.Width - w) / 2)} {Number((page.Height - h) / 2)}";
            int content = Data("", Encoding.ASCII.GetBytes($"q\n{matrix} cm\n/Im Do\nQ\n"));
            pageIds.Add(Object());
            Text($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {Number(page.Width)} {Number(page.Height)}] " +
                $"/Resources << /XObject << /Im {rgb} 0 R >> >> /Contents {content} 0 R >>\nendobj\n");
        }

        public void Finish()
        {
            offsets[2] = position;
            Text($"2 0 obj\n<< /Type /Pages /Count {pageIds.Count} /Kids [");
            foreach (int id in pageIds) Text($"{id} 0 R ");
            Text("] >>\nendobj\n");
            long xref = position;
            if (xref > 9999999999L) throw new IOException("PDF exceeds the classic cross-reference limit.");
            Text($"xref\n0 {offsets.Count}\n0000000000 65535 f \n");
            for (int i = 1; i < offsets.Count; i++)
                Text(offsets[i].ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
            Text($"trailer\n<< /Size {offsets.Count} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        }
    }
}
