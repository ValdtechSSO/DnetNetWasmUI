using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices.JavaScript;
using System.Text;
using System.Text.Json;
using Dnet.Docling;

namespace DoclingLab;

// A worker owns one session. Re-splitting only needs the parsed document.
public static partial class Exports
{
    private static DoclingDocument document = null!;
    // Edits replace the model. The viewer keeps the initial layout across page changes.
    private static DoclingDocument source = null!;
    // Applying a form replaces the viewer layout. The comparator retains the first model only.
    private static DoclingDocument? beforeFields;

    [JSExport("pageCount")]
    public static int PageCount() => source.Pages.Count;
    private static byte[]? variationSource;
    private static IReadOnlyList<DocumentChunk> chunks = [];
    private static IReadOnlyList<RetrievalChunk>? retrieval;
    private static BpeTokenizer? vocabulary;

    [JSExport("loadVocabulary")]
    public static void LoadVocabulary(string ranks)
    {
        using var reader = new StringReader(ranks);
        vocabulary = BpeTokenizer.FromRanks(reader);
    }

    [JSExport("loadMaps")]
    public static void LoadMaps(byte[] data) => DoclingLabMaps.Load(data);

    private static readonly Dictionary<string,byte[]> fonts = [];

    [JSExport("addFont")]
    public static void AddFont(string name,byte[] data) => fonts[name] = data;

    [JSExport("convert")]
    public static string Convert(byte[] bytes, string name) => ConvertCore(bytes,name,null);

    [JSExport("convertProtectedPdf")]
    public static string ConvertProtectedPdf(byte[] bytes,string name,string password) => ConvertCore(bytes,name,password);

    private static bool HasGraphics(DocumentPage page) =>
        page.Shapes.Count > 0 || page.ArtifactWords.Count > 0 || page.ArtifactPictures.Count > 0;

    private static string ConvertCore(byte[] bytes,string name,string? password,Stream? archive = null)
    {
        try
        {
            var next = archive != null
                ? DocumentConverter.ConvertWindowed(archive,name,64*1024*1024,fonts)
                : password == null && fonts.Count != 0
                ? name.EndsWith(".pdf",StringComparison.OrdinalIgnoreCase)
                    ? DocumentConverter.ConvertPdfWithFonts(bytes,name,fonts,64*1024*1024)
                    : DocumentConverter.ConvertPackageWithFonts(new MemoryStream(bytes,false),name,fonts,64*1024*1024)
                : password == null ? DocumentConverter.Convert(bytes,name,64*1024*1024)
                : DocumentConverter.ConvertProtectedPdf(bytes,name,password,64*1024*1024);
            if (next.Blocks.Count == 0 && next.PdfFields.Count == 0)
            {
                bool drawings = false;
                foreach (var page in next.Pages)
                    if (HasGraphics(page)) { drawings = true; break; }
                if (!drawings) return "empty";
            }
            // Re-rendering variable fonts needs the original program after this
            // worker call returns. Other PDFs can release the file immediately.
            if (archive != null && next.FontAxes.Count != 0)
            {
                archive.Position = 0;
                bytes = new byte[(int)archive.Length];
                archive.ReadExactly(bytes);
            }
            beforeFields = null;
            source = document = next;
            // A variation reruns conversion. Never retain a password for later renders.
            variationSource = next.FontAxes.Count == 0 || password != null ? null : bytes;
            undo = null;
            chunks = [];
            retrieval = null;
            ResetPreviews();
            return "";
        }
        catch (FileNotFoundException) { return "mapsRequired"; }
        catch (PdfPasswordRequiredException) { return "passwordRequired"; }
        catch (UnauthorizedAccessException) { return "wrongPassword"; }
        catch (System.Security.SecurityException) { return "restrictedPdf"; }
        catch (NotSupportedException ex)
        {
            return ex.Message.StartsWith("No extractable PDF text", StringComparison.Ordinal) ? "scan" : "unsupported";
        }
        catch (InvalidDataException) { return "invalid"; }
        catch (ArgumentException) when (fonts.Count > 0) { return "invalid"; }
    }

    [JSExport("signatureReport")]
    public static string SignatureReport()
    {
        var report = new List<string>();
        foreach (var (key,status) in document.Metadata)
        {
            if (!key.StartsWith("signature.",StringComparison.Ordinal) || !key.EndsWith(".integrity",StringComparison.Ordinal)) continue;
            string prefix = key[..^10];
            string coverage = document.Metadata.GetValueOrDefault(prefix+".coverage") ?? "";
            string outcome = status == "verified" ? coverage == "whole-file" ? "verified" : "partial" :
                status == "invalid" || coverage == "invalid" ? "invalid" : "unchecked";
            string? fingerprint = status == "verified" ? document.Metadata.GetValueOrDefault(prefix+".certificateSha256") : null;
            string? stamp = document.Metadata.GetValueOrDefault(prefix+".timestamp");
            string? utc = document.Metadata.GetValueOrDefault(prefix+".timestampUtc");
            report.Add(outcome+"|"+fingerprint+"|"+stamp+"|"+utc);
        }
        return string.Join(",",report);
    }

    [JSExport("compatibilityWarnings")]
    public static string CompatibilityWarnings() => string.Join(",",document.CompatibilityWarnings);

    [JSExport("signatureNames")]
    public static string SignatureNames()
    {
        using var buffer = new MemoryStream();
        using var writer = new Utf8JsonWriter(buffer);
        writer.WriteStartArray();
        foreach (var key in document.Metadata.Keys)
            if (key.StartsWith("signature.",StringComparison.Ordinal) && key.EndsWith(".integrity",StringComparison.Ordinal) &&
                key.Length > 20) writer.WriteStringValue(key[10..^10]);
        writer.WriteEndArray();
        writer.Flush();
        return Encoding.UTF8.GetString(buffer.GetBuffer(),0,(int)buffer.Length);
    }

    [JSExport("validateArchive")]
    public static string ValidateArchive(byte[] bytes,string name,byte[] root,double seconds)
    {
        var report = DocumentConverter.ValidatePdfArchive(bytes,name,[root],DateTimeOffset.FromUnixTimeSeconds((long)seconds));
        return report.Status+"|"+report.Reason+"|"+report.Stamps.Count+"|"+report.Proofs.Count;
    }

    [JSExport("boundXfa")]
    public static bool BoundXfa() => document.Metadata.ContainsKey("xfa.datasets");

    [JSExport("hasXfa")]
    public static bool HasXfa() => document.Metadata.ContainsKey("xfa.present");

    [JSExport("formFields")]
    public static string FormFields()
    {
        if (document.PdfFields.Count > 300 || document != source) return "[]";
        using var buffer = new MemoryStream();
        using var writer = new Utf8JsonWriter(buffer);
        writer.WriteStartArray();
        foreach (var field in document.PdfFields)
        {
            writer.WriteStartObject();
            writer.WriteString("name",field.Name);
            writer.WriteString("kind",field.Kind);
            writer.WriteString("value",field.Value);
            writer.WriteNumber("max",field.MaxLength);
            writer.WriteStartArray("options");
            foreach (var pair in field.Options)
            {
                writer.WriteStartArray();
                writer.WriteStringValue(pair.Key);
                writer.WriteStringValue(pair.Value);
                writer.WriteEndArray();
            }
            writer.WriteEndArray();
            writer.WriteEndObject();
            if (writer.BytesCommitted+writer.BytesPending > 1024*1024) return "[]";
        }
        int count = document.PdfFields.Count;
        if (HasXfa())
            foreach (var (key,value) in document.Metadata)
            {
                bool computed = key.StartsWith("xfa.calculated.",StringComparison.Ordinal);
                bool invalid = key.StartsWith("xfa.invalid.",StringComparison.Ordinal);
                if (!computed && !invalid && !key.StartsWith("xfa.unresolved.",StringComparison.Ordinal)) continue;
                if (++count > 300) break;
                writer.WriteStartObject();
                writer.WriteString("name",invalid ? key[12..] : key[15..]);
                writer.WriteString("kind",computed ? "calculated" : invalid ? "validationFailed" : "unresolved");
                writer.WriteString("value",computed ? value : "");
                writer.WriteEndObject();
                if (writer.BytesCommitted+writer.BytesPending > 1024*1024) return "[]";
            }
        writer.WriteEndArray();
        writer.Flush();
        return Encoding.UTF8.GetString(buffer.GetBuffer(),0,(int)buffer.Length);
    }

    private static Dictionary<string,string> ReadFieldValues(string json)
    {
        using var parsed = JsonDocument.Parse(json);
        var values = new Dictionary<string,string>();
        foreach (var pair in parsed.RootElement.EnumerateObject())
            values.Add(pair.Name,pair.Value.GetString() ?? "");
        return values;
    }

    [JSExport("writeFields")]
    public static byte[] WriteFields(byte[] bytes,string json) =>
        DocumentConverter.WritePdfFields(bytes,ReadFieldValues(json),64*1024*1024);

    [JSExport("applyFields")]
    public static void ApplyFields(byte[] bytes,string json)
    {
        var updated = DocumentConverter.ConvertPdfWithFields(bytes,source.Name,ReadFieldValues(json),fonts,64*1024*1024);
        beforeFields ??= source;
        document = source = updated;
        variationSource = null;
        undo = null;
        chunks = [];
        retrieval = null;
        ResetPreviews();
    }

    [JSExport("markdown")]
    public static string Markdown() => document.ToMarkdown();

    [JSExport("fontAxes")]
    public static string FontAxes()
    {
        if (variationSource == null) return "[]";
        using var buffer = new MemoryStream();
        using var writer = new Utf8JsonWriter(buffer);
        writer.WriteStartArray();
        foreach (var axis in document.FontAxes)
        {
            writer.WriteStartObject();
            writer.WriteString("font", axis.Font);
            writer.WriteString("tag", axis.Tag);
            writer.WriteNumber("min", axis.Minimum);
            writer.WriteNumber("normal", axis.DefaultValue);
            writer.WriteNumber("max", axis.Maximum);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        writer.Flush();
        return Encoding.UTF8.GetString(buffer.GetBuffer(),0,(int)buffer.Length);
    }

    // Changes affect the comparison PNG only. Keep the current edits, reading
    // order, undo state and chunk boundaries, substituting only glyph contours.
    [JSExport("renderVariation")]
    public static byte[] RenderVariation(int number, string settings, int quality)
    {
        using var json = JsonDocument.Parse(settings);
        if (variationSource == null || json.RootElement.GetArrayLength() != document.FontAxes.Count)
            throw new InvalidDataException("Unknown font axes.");
        var overrides = new Dictionary<(string Font,string Tag),double>();
        for (int i = 0; i < document.FontAxes.Count; i++)
        {
            var axis = document.FontAxes[i];
            double value = json.RootElement[i].GetDouble();
            if (value != axis.DefaultValue) overrides[(axis.Font,axis.Tag)] = value;
        }
        if (overrides.Count == 0) return RenderPage(number,quality);
        var preview = DocumentConverter.ConvertPdf(variationSource,document.Name,overrides,64*1024*1024);
        var outlines = new Dictionary<int,IReadOnlyList<DocumentGlyph>>();
        foreach (var block in preview.Blocks)
            if (block.PageNumber == number) Collect(block.Words);
        Collect(preview.Pages[number-1].MaskWords);
        return Render(number,quality,outlines,preview.Pages[number-1]).ToPng();

        void Collect(IReadOnlyList<DocumentWord> words)
        {
            foreach (var word in words)
                if (word.Paint is { } paint && word.Glyphs.Count > 0) outlines[paint.Order] = word.Glyphs;
        }
    }

    [JSExport("exportText")]
    public static string ExportText(string format, int index) => format switch
    {
        "html" => document.ToHtml(true),
        "txt" => document.ToPlainText(),
        "csv" => document.Blocks[index].ToSpreadsheetCsv(),
        "docling" => document.ToDoclingMarkdown(),
        "embedded" => document.ToMarkdown(true),
        _ => throw new ArgumentOutOfRangeException(nameof(format))
    };

    [JSExport("blockCount")]
    public static int BlockCount() => document.Blocks.Count;

    // Keep navigation independent of the first page of block previews.
    [JSExport("outline")]
    public static string Outline()
    {
        const int limit = 1000;
        using var buffer = new MemoryStream();
        using var writer = new Utf8JsonWriter(buffer);
        writer.WriteStartObject();
        writer.WriteStartArray("bookmarks");
        int bookmarks = 0, headings = 0;
        foreach (var item in document.Bookmarks)
        {
            if (item.PageNumber is not int page || string.IsNullOrWhiteSpace(item.Title)) continue;
            if (++bookmarks > limit) break;
            Start(item.Title, item.Level, page);
            if (item.Left is double left) writer.WriteNumber("left", left);
            if (item.Top is double top) writer.WriteNumber("top", top);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        writer.WriteStartArray("headings");
        for (int i = 0; i < document.Blocks.Count; i++)
        {
            var block = document.Blocks[i];
            if (block.Kind != BlockKind.Heading || string.IsNullOrWhiteSpace(block.Text)) continue;
            if (++headings > limit) break;
            Start(block.Text, block.HeadingLevel, block.PageNumber);
            writer.WriteNumber("block", i);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        writer.WriteStartArray("structure");
        int elements = 0;
        if (document.Structure.Count != 0)
        {
            // Container nodes navigate to their first surviving content block.
            var targets = new Dictionary<int,int>();
            for (int i = 0; i < document.Blocks.Count; i++)
                for (var n = document.Blocks[i].Structure; n != null; n = n.Parent)
                    if (!targets.TryAdd(n.Index,i)) break;
            foreach (var node in document.Structure)
            {
                if (!targets.TryGetValue(node.Index,out int index)) continue;
                if (++elements > limit) break;
                var block = document.Blocks[index];
                int level = 1;
                for (var n = node.Parent; n != null; n = n.Parent) level++;
                string? title = node.Title ?? node.AlternativeText;
                if (title == null && node == block.Structure)
                    title = block.Text.Length > 120 ? block.Text[..120]+"…" : block.Text;
                Start(string.IsNullOrEmpty(title) ? node.Role : node.Role + " · " + title,level,block.PageNumber);
                writer.WriteNumber("block",index);
                writer.WriteEndObject();
            }
        }
        writer.WriteEndArray();
        writer.WriteBoolean("limited", bookmarks > limit || headings > limit || elements > limit);
        writer.WriteEndObject();
        writer.Flush();
        return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);

        void Start(string title, int level, int? page)
        {
            writer.WriteStartObject();
            writer.WriteString("title", title.Length > 160 ? title[..160] + "…" : title);
            writer.WriteNumber("level", level);
            if (page.HasValue) writer.WriteNumber("page", page.Value);
        }
    }

    // Pairs of source index and first match offset. Keep the document in the
    // worker even when a query matches more than the initial preview.
    [JSExport("findBlocks")]
    public static int[] FindBlocks(string query)
    {
        var matches = new List<int>();
        for (int i = 0; i < document.Blocks.Count; i++)
        {
            int offset = document.Blocks[i].Text.IndexOf(query, StringComparison.OrdinalIgnoreCase);
            if (offset < 0) continue;
            matches.Add(i);
            matches.Add(offset);
        }
        return matches.ToArray();
    }

    [JSExport("pageBoxes")]
    public static double[] PageBoxes(int page)
    {
        var boxes = new List<double>();
        for (int i = 0; i < document.Blocks.Count; i++)
        {
            var block = document.Blocks[i];
            if (block.PageNumber != page || block.Box is not { } box) continue;
            boxes.Add(i);
            boxes.Add(box.Left);
            boxes.Add(box.Top);
            boxes.Add(box.Right);
            boxes.Add(box.Bottom);
        }
        return boxes.ToArray();
    }

    // Both query offsets and block text use UTF-16. Keep word geometry in
    // the worker and return only the bounds of the words touching this match.
    [JSExport("matchBox")]
    public static double[] MatchBox(int index, int offset, int length)
    {
        var block = document.Blocks[index];
        int cursor = 0;
        DocumentBox? bounds = null;
        foreach (var word in block.Words)
        {
            while (cursor < block.Text.Length && char.IsWhiteSpace(block.Text[cursor])) cursor++;
            if (cursor >= offset + length) break;
            if (!block.Text.AsSpan(cursor).StartsWith(word.Text, StringComparison.Ordinal)) return [];
            cursor += word.Text.Length;
            if (cursor <= offset) continue;
            var box = word.Box;
            bounds = bounds == null ? box : new(Math.Min(bounds.Left, box.Left), Math.Min(bounds.Top, box.Top),
                Math.Max(bounds.Right, box.Right), Math.Max(bounds.Bottom, box.Bottom));
        }
        return bounds is null ? [] : [bounds.Left, bounds.Top, bounds.Right, bounds.Bottom];
    }

    [JSExport("managedBytes")]
    public static double ManagedBytes() => GC.GetTotalMemory(false);

    [JSExport("blockBox")]
    public static double[] BlockBox(int index) => document.Blocks[index].Box is { } b
        ? [b.Left, b.Top, b.Right, b.Bottom] : [];

    [JSExport("imageCount")]
    public static int ImageCount() => document.Images.Count;

    [JSExport("imageIndex")]
    public static int ImageIndex(int index) => document.Blocks[index].ImageIndex ?? -1;

    [JSExport("imageLength")]
    public static int ImageLength(int index) => document.Images[index].Bytes.Length;

    [JSExport("imageType")]
    public static string ImageType(int index) => document.Images[index].MediaType;

    [JSExport("imageAlt")]
    public static string ImageAlt(int block) => document.Blocks[block].AlternativeText;

    [JSExport("imageName")]
    public static string ImageName(int index)
    {
        var image = document.Images[index];
        string suffix = image.MediaType == "image/jpeg" ? ".jpg" : "." + image.MediaType[6..];
        return image.Name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) ? image.Name : image.Name + suffix;
    }

    [JSExport("imageData")]
    public static byte[] ImageData(int index, bool png)
    {
        var image = document.Images[index];
        if (!png) return image.Bytes.ToArray();
        if (image.MediaType is "image/jp2" or "image/j2c")
            return image.DecodeJpeg2000()?.Bytes.ToArray() ?? [];
        return Dnet.Photon.PhotonBase64.Base64ToImage(ConvertBase64(image)).GetBytes();
    }

    private static string ConvertBase64(DocumentImage image) => System.Convert.ToBase64String(image.Bytes.Span);

    [JSExport("blockText")]
    public static string BlockText(int index) => document.Blocks[index].Text;

    [JSExport("blockKind")]
    public static string BlockKindAt(int index) => document.Blocks[index].Kind switch
    {
        BlockKind.Heading => "h" + document.Blocks[index].HeadingLevel,
        BlockKind.ListItem => "li",
        BlockKind.Code => "pre",
        BlockKind.Table => "table",
        BlockKind.Picture => "picture",
        BlockKind.Caption => "figcaption",
        BlockKind.Formula => "formula",
        BlockKind.Quote => "blockquote",
        BlockKind.Footnote => "aside",
        BlockKind.Header => "header",
        BlockKind.Footer => "footer",
        BlockKind.Paragraph => "p",
        _ => throw new InvalidOperationException()
    };

    [JSExport("officePages")]
    public static int[] OfficePages()
    {
        if (!document.Name.EndsWith(".docx",StringComparison.OrdinalIgnoreCase) &&
            !document.Name.EndsWith(".xlsx",StringComparison.OrdinalIgnoreCase) &&
            !document.Name.EndsWith(".pptx",StringComparison.OrdinalIgnoreCase)) return [];
        var numbers = new SortedSet<int>();
        foreach (var block in document.Blocks)
            if (block.PageNumber is int page && page > 0 && page <= document.Pages.Count && block.Box != null &&
                document.Pages[page-1] is { Width: > 0, Height: > 0 }) numbers.Add(page);
        foreach (var page in document.Pages)
            if (HasGraphics(page) && page is { Width: > 0, Height: > 0 }) numbers.Add(page.Number);
        var result = new int[numbers.Count];
        numbers.CopyTo(result);
        return result;
    }

    [JSExport("barChart")]
    public static bool BarChart(int index) => document.Blocks[index].IsBarChart;

    [JSExport("blockPage")]
    public static int BlockPage(int index) => document.Blocks[index].PageNumber ?? 0;

    [JSExport("rowCount")]
    public static int RowCount(int index) => document.Blocks[index].Rows.Count;

    [JSExport("cells")]
    public static string[] Cells(int index, int row)
    {
        var source = document.Blocks[index].Rows[row];
        var values = new string[source.Count];
        for (int i = 0; i < source.Count; i++) values[i] = source[i];
        return values;
    }

    [JSExport("split")]
    public static int Split(int words, int overlap, string mode)
    {
        try
        {
            retrieval = null;
            chunks = [];
            if (mode != "words")
            {
                retrieval = document.Chunk(new ChunkOptions
                {
                    MaxUnits = words,
                    Overlap = overlap,
                    TokenCounter = mode == "o200k" ? (vocabulary ?? throw new InvalidOperationException("Missing vocabulary.")).CountO200K :
                        mode == "cl100k" ? (vocabulary ?? throw new InvalidOperationException("Missing vocabulary.")).CountCl100K : null,
                    Tokenizer = mode switch
                    {
                        "bytes" => new BpeTokenizer([]),
                        "bpe" => vocabulary ?? throw new InvalidOperationException("Missing vocabulary."),
                        _ => null
                    }
                });
                return retrieval.Count;
            }
            chunks = document.Chunk(words, overlap);
            return chunks.Count;
        }
        catch (InvalidOperationException) { return -1; }
        catch (ArgumentException) { return -1; }
    }

    [JSExport("chunkText")]
    public static string ChunkText(int index) => retrieval?[index].Text ?? chunks[index].Text;

    [JSExport("chunkPath")]
    public static string ChunkPath(int index) => string.Join(" / ", retrieval?[index].Headings ?? chunks[index].Headings);

    [JSExport("chunkPage")]
    public static int ChunkPage(int index) => (retrieval != null ? retrieval[index].PageNumber : chunks[index].PageNumber) ?? 0;

    [JSExport("chunkId")]
    public static string ChunkId(int index) => retrieval?[index].Id ?? "";

    [JSExport("chunkRange")]
    public static int[] ChunkRange(int index) => retrieval?[index] is { } chunk
        ? [chunk.FirstBlock, chunk.LastBlock, chunk.Units] : [];
}
