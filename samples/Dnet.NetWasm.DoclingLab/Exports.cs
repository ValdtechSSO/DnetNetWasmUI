using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices.JavaScript;
using Dnet.Docling;

namespace DoclingLab;

// A worker owns one session. Re-splitting only needs the parsed document.
public static partial class Exports
{
    private static DoclingDocument document = null!;
    private static IReadOnlyList<DocumentChunk> chunks = [];
    private static IReadOnlyList<RetrievalChunk>? retrieval;

    [JSExport("convert")]
    public static string Convert(byte[] bytes, string name)
    {
        try
        {
            var next = DocumentConverter.Convert(bytes, name);
            if (next.Blocks.Count == 0) return "empty";
            document = next;
            chunks = [];
            retrieval = null;
            return "";
        }
        catch (NotSupportedException ex)
        {
            return ex.Message.StartsWith("No extractable PDF text", StringComparison.Ordinal) ? "scan" : "unsupported";
        }
        catch (InvalidDataException) { return "invalid"; }
    }

    [JSExport("markdown")]
    public static string Markdown() => document.ToMarkdown();

    [JSExport("exportText")]
    public static string ExportText(string format, int index) => format switch
    {
        "json" => document.ToJson(),
        "extended" => document.ToJson(true),
        "html" => document.ToHtml(true),
        "txt" => document.ToPlainText(),
        "csv" => document.Blocks[index].ToCsv(),
        "embedded" => document.ToMarkdown(true),
        _ => throw new ArgumentOutOfRangeException(nameof(format))
    };

    [JSExport("blockCount")]
    public static int BlockCount() => document.Blocks.Count;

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
                    Tokenizer = mode == "bytes" ? new BpeTokenizer([]) : null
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
