using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices.JavaScript;
using System.Text;
using System.Text.Json;
using Dnet.Docling;

namespace DnetDocLab;

public static partial class Exports
{
    private static DoclingDocument? undo;
    private static ZipArchive? archive;
    private static int batchRemaining;

    [JSExport("canUndo")]
    public static bool CanUndo() => undo != null;

    [JSExport("edit")]
    public static void Edit(string action, int index, string value, int level)
    {
        if (action == "undo")
        {
            document = undo ?? throw new InvalidOperationException();
            undo = null;
            return;
        }
        var previous = document;
        switch (action)
        {
            case "text":
                document = document.WithText(index, value, level < 0 ? null : level);
                break;
            case "table":
                using (var json = JsonDocument.Parse(value))
                {
                    var rows = new List<IReadOnlyList<string>>();
                    foreach (var row in json.RootElement.EnumerateArray())
                    {
                        var cells = new List<string>();
                        foreach (var cell in row.EnumerateArray()) cells.Add(cell.GetString() ?? "");
                        rows.Add(cells);
                    }
                    document = document.WithTable(index, rows);
                }
                break;
            case "move":
                document = document.MoveBlock(index, level);
                break;
            default: throw new ArgumentException("Unknown edit.");
        }
        undo = previous;
    }

    [JSExport("details")]
    public static string Details(int index)
    {
        var b = document.Blocks[index];
        using var buffer = new MemoryStream();
        using var w = new Utf8JsonWriter(buffer);
        w.WriteStartObject();
        w.WriteString("source", b.Source);
        if (b.Structure != null)
        {
            var path = new Stack<string>();
            for (var n = b.Structure; n != null; n = n.Parent)
                path.Push(n.Language == null ? n.Role : n.Role + " (" + n.Language + ")");
            w.WriteString("structure", string.Join(" › ",path));
        }
        w.WriteNumber("words", b.Words.Count);
        if (b.PageNumber is int page && page > 0 && page <= document.Pages.Count &&
            document.Pages[page-1] is { Width: > 0, Height: > 0 } sheet)
        {
            w.WriteNumber("pageWidth", sheet.Width);
            w.WriteNumber("pageHeight", sheet.Height);
        }
        if (b.Kind == BlockKind.Table)
        {
            int columns = 0, cells = 0;
            foreach (var row in b.Rows)
            {
                columns = Math.Max(columns, row.Count);
                cells += row.Count;
            }
            w.WriteNumber("rows", b.Rows.Count);
            w.WriteNumber("columns", columns);
            // The editor only materializes grids of up to 2,000 cells.
            if (cells <= 2000)
            {
                w.WriteStartArray("spans");
                for (int r = 0; r < b.Rows.Count; r++)
                for (int c = 0; c < b.Rows[r].Count; c++)
                {
                    var span = b.CellSpan(r,c);
                    if (span.Height == 1 && span.Width == 1) continue;
                    w.WriteStartArray();
                    w.WriteNumberValue(r);
                    w.WriteNumberValue(c);
                    w.WriteNumberValue(span.Row);
                    w.WriteNumberValue(span.Column);
                    w.WriteNumberValue(span.Height);
                    w.WriteNumberValue(span.Width);
                    w.WriteEndArray();
                }
                w.WriteEndArray();
            }
        }
        if (b.ParentIndex is int parent) w.WriteString("parent", document.Blocks[parent].Text);
        var styles = new HashSet<DocumentTextStyle>();
        w.WriteStartArray("styles");
        foreach (var word in b.Words)
        {
            if (word.Style is not { } style || !styles.Add(style)) continue;
            w.WriteStartArray();
            w.WriteStringValue(style.Font);
            w.WriteNumberValue(style.Size);
            w.WriteNumberValue(style.Rgb);
            w.WriteEndArray();
            if (styles.Count >= 32) break;
        }
        w.WriteEndArray();
        w.WriteEndObject();
        w.Flush();
        return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
    }

    [JSExport("pageText")]
    public static string PageText(int page)
    {
        using var buffer = new MemoryStream();
        using var w = new Utf8JsonWriter(buffer);
        w.WriteStartArray();
        int remaining = 12000;
        foreach (var b in document.Blocks)
        {
            if (b.PageNumber != page) continue;
            if (remaining <= 0) break;
            if (b.Words.Count == 0 && b.Box is { } area && b.Kind != BlockKind.Picture) Add(b.Text, area);
            foreach (var word in b.Words)
            {
                if (remaining <= 0) break;
                Add(word.Text, word.Box);
            }
        }
        w.WriteEndArray();
        w.Flush();
        return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);

        void Add(string text, DocumentBox box)
        {
            remaining--;
            w.WriteStartArray();
            w.WriteStringValue(text);
            w.WriteNumberValue(box.Left); w.WriteNumberValue(box.Top);
            w.WriteNumberValue(box.Right); w.WriteNumberValue(box.Bottom);
            w.WriteEndArray();
        }
    }

    [JSExport("jsonLines")]
    public static byte[] JsonLines()
    {
        if (retrieval == null) throw new InvalidOperationException("Apply hybrid chunking first.");
        using var stream = new MemoryStream();
        RetrievalExport.WriteJsonLines(stream, retrieval);
        return stream.ToArray();
    }

    [JSExport("imagesZip")]
    public static byte[] ImagesZip()
    {
        if (document.Images.Count > 10000) throw new InvalidDataException("Too many images.");
        int remaining = 64 * 1024 * 1024;
        foreach (var image in document.Images)
            if ((remaining -= image.Bytes.Length) < 0) throw new InvalidDataException("Image archive limit.");
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
        {
            for (int i = 0; i < document.Images.Count; i++)
            {
                var image = document.Images[i];
                string extension = image.MediaType switch
                {
                    "image/jpeg" => "jpg", "image/png" => "png", "image/gif" => "gif",
                    "image/webp" => "webp", "image/jp2" => "jp2", "image/j2c" => "j2c",
                    _ => throw new InvalidDataException("Unknown image type.")
                };
                using var entry = zip.CreateEntry($"image-{i+1:D4}.{extension}", CompressionLevel.NoCompression).Open();
                entry.Write(image.Bytes.Span);
            }
        }
        return stream.ToArray();
    }

    [JSExport("beginBatch")]
    public static void BeginBatch()
    {
        // The worker writes ZIP data descriptors to a non-seekable sink.
        // Buffer the small headers so each JS call carries up to 64 KiB.
        archive = new ZipArchive(new BufferedStream(new BlobStream(),64*1024), ZipArchiveMode.Create);
        batchRemaining = 64 * 1024 * 1024;
    }

    [JSExport("addBatch")]
    public static void AddBatch(int index)
    {
        if (index is < 1 or > 250) throw new InvalidDataException("Batch exceeds 250 documents.");
        var safe = new StringBuilder();
        foreach (char c in Path.GetFileNameWithoutExtension(document.Name))
        {
            if (safe.Length >= 80) break;
            safe.Append(char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_');
        }
        using var entry = archive!.CreateEntry($"{index:D4}-{safe}.md", CompressionLevel.Fastest).Open();
        using var writer = new StreamWriter(entry, new UTF8Encoding(false));
        foreach (var piece in document.MarkdownParts())
        {
            if ((batchRemaining -= Encoding.UTF8.GetByteCount(piece)) < 0)
                throw new InvalidDataException("Batch exceeds 64 MiB.");
            writer.Write(piece);
        }
        // Batch sessions live in their own worker and never display the model.
        document = source = null!;
        variationSource = null;
    }

    [JSExport("endBatch")]
    public static void EndBatch()
    {
        var current = archive;
        archive = null;
        current?.Dispose();
    }
}
