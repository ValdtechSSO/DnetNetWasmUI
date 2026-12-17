using System.Globalization;
using Dnet.Docling;

namespace Dnet.Pdf.Rendering;

public sealed partial class PdfPreview
{
    /// <summary>Starts a sequential raster export that accepts word positions from Tesseract TSV.
    /// Discard the session on failure or cancellation. The source remains untouched.</summary>
    public OcrSession BeginOcr(double scale = 2,int maxDimension = 2400) => new(this,scale,maxDimension);

    /// <summary>Starts a Unicode TSV export. The supplied embeddable TrueType face must cover all accepted words.</summary>
    public OcrSession BeginUnicodeOcr(byte[] trueType,double scale=2,int maxDimension=2400) =>
        new(this,scale,maxDimension,[trueType ?? throw new ArgumentNullException(nameof(trueType))]);

    /// <summary>Starts a sequential TSV session with a preferred face and ordered fallback fonts.</summary>
    public OcrSession BeginMultilingualOcr(IReadOnlyList<byte[]> fonts,double scale=2,int maxDimension=2400) =>
        new(this,scale,maxDimension,fonts ?? throw new ArgumentNullException(nameof(fonts)));

    /// <summary>One-page-at-a-time bridge for asynchronous OCR providers. Coordinates refer to the supplied PNG.</summary>
    public sealed class OcrSession
    {
        private readonly PdfPreview source;
        private readonly PdfDocument output = new();
        private readonly double scale;
        private readonly int maxDimension;
        private RenderedPage? current;
        private bool failed;
        private readonly PdfDocument.SearchLayer? layer;

        internal OcrSession(PdfPreview source,double scale,int maxDimension,IReadOnlyList<byte[]>? font=null)
        {
            if (!(scale>0 && scale<=8) || maxDimension is <100 or >4096)
                throw new ArgumentOutOfRangeException(nameof(scale));
            if (font!=null) layer=new(output,font);
            this.source=source;
            this.scale=scale;
            this.maxDimension=maxDimension;
        }

        /// <summary>Number of pages successfully processed.</summary>
        public int Completed => output.PageCount;
        /// <summary>Number of accepted words across all pages.</summary>
        public int Words { get; private set; }

        /// <summary>Renders the next page. Call AcceptTsv before requesting another page.</summary>
        public byte[] NextPng()
        {
            if (failed || current!=null || Completed>=source.PageCount) throw new InvalidOperationException();
            var page=source.model.Pages[Completed];
            current=source.Render(Completed,Math.Min(scale,maxDimension/Math.Max(page.Width,page.Height)));
            return current.ToPng();
        }

        /// <summary>Adds printable words (Latin-1 by default) from level 5 TSV rows. Filters uncertain words and
        /// reports their absence through the accepted word count. Empty pages remain in the output.</summary>
        public int AcceptTsv(string tsv,double minConfidence = 30)
        {
            if (failed || current==null) throw new InvalidOperationException();
            if (!(minConfidence>=0 && minConfidence<=100)) throw new ArgumentOutOfRangeException(nameof(minConfidence));
            if (tsv.Length>4*1024*1024) throw new InvalidDataException("OCR output exceeds limit.");
            var lines = new List<RecognizedLine>();
            using var reader = new StringReader(tsv);
            int budget=100000;
            while (reader.ReadLine() is { } row)
            {
                if (--budget<0 || row.Length>16384) throw new InvalidDataException("Oversized TSV record.");
                if (!row.StartsWith("5\t",StringComparison.Ordinal)) continue;
                var cells=row.Split('\t',12);
                if (cells.Length!=12 || !double.TryParse(cells[10],NumberStyles.Float,CultureInfo.InvariantCulture,out double confidence)
                    || !double.IsFinite(confidence) || confidence>100) throw new InvalidDataException("Malformed TSV word.");
                if (confidence<minConfidence) continue;
                int Read(int n) => int.Parse(cells[n],NumberStyles.Integer,CultureInfo.InvariantCulture);
                var box=new PixelBox(Read(6),Read(7),Read(8),Read(9));
                box.Validate(current.Width,current.Height);
                string word=cells[11].Trim();
                if (layer==null) word=word.Replace('’','\'').Replace('“','"').Replace('”','"').Replace('–','-').Replace('—','-');
                if (word.Length==0 || word.Any(c=>layer==null && c>255 || char.IsControl(c))) continue;
                if (lines.Count>=10000 || Words+lines.Count>=250000) throw new InvalidDataException("OCR word limit.");
                lines.Add(new(word,box));
            }
            failed=true;
            source.AddLayer(output,current,Completed,lines,layer);
            failed=false;
            current=null;
            Words+=lines.Count;
            return lines.Count;
        }

        /// <summary>Writes the new image PDF with invisible searchable text after processing every page.</summary>
        public byte[] Finish()
        {
            if (failed || Completed!=source.PageCount || Words==0)
                throw new InvalidOperationException("Incomplete document or no recognized words.");
            layer?.Finish();
            return output.Save();
        }
    }
}
