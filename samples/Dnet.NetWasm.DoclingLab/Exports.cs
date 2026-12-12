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

    [JSExport("convert")]
    public static string Convert(byte[] bytes, string name)
    {
        try
        {
            var next = DocumentConverter.Convert(bytes, name);
            if (next.Blocks.Count == 0) return "empty";
            document = next;
            chunks = [];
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

    [JSExport("blockCount")]
    public static int BlockCount() => document.Blocks.Count;

    [JSExport("blockText")]
    public static string BlockText(int index) => document.Blocks[index].Text;

    [JSExport("blockKind")]
    public static string BlockKindAt(int index) => document.Blocks[index].Kind switch
    {
        BlockKind.Heading => "h" + document.Blocks[index].HeadingLevel,
        BlockKind.ListItem => "li",
        BlockKind.Code => "pre",
        BlockKind.Table => "table",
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
    public static int Split(int words, int overlap)
    {
        try
        {
            chunks = document.Chunk(words, overlap);
            return chunks.Count;
        }
        catch (InvalidOperationException) { return -1; }
    }

    [JSExport("chunkText")]
    public static string ChunkText(int index) => chunks[index].Text;

    [JSExport("chunkPath")]
    public static string ChunkPath(int index) => string.Join(" / ", chunks[index].Headings);

    [JSExport("chunkPage")]
    public static int ChunkPage(int index) => chunks[index].PageNumber ?? 0;
}
