using System.IO.Compression;
using System.Text;
using Dnet.Docling;

namespace Dnet.NetWasm.UnitTests;

public sealed class DoclingTests
{
    private static DoclingDocument Markdown(string text) =>
        DocumentConverter.Convert(Encoding.UTF8.GetBytes(text), "notes.MD");

    [Fact]
    public void Markdown_preserves_lists_and_fenced_code_without_inventing_headings()
    {
        var doc = Markdown("\uFEFF# País\r\n\r\n- uno\r\n- dos\r\n\r\n~~~cs\r\n# literal\r\n\r\n~~~\r\n");
        Assert.Equal("# País\n\n- uno\n- dos\n\n~~~cs\n# literal\n\n~~~", doc.ToMarkdown());
        Assert.Equal([BlockKind.Heading, BlockKind.ListItem, BlockKind.ListItem, BlockKind.Code],
            doc.Blocks.Select(b => b.Kind));
        Assert.Equal(1, doc.Blocks[0].HeadingLevel);
        Assert.Equal("País", doc.Blocks[0].Text);
    }

    [Fact]
    public void Chunks_bound_words_reset_overlap_at_sections_and_keep_heading_paths()
    {
        var doc = Markdown("# A\n## B\nuno dos\n\ntres cuatro cinco seis\n## C\nsiete ocho\n# D\nnueve");
        var chunks = doc.Chunk(maxWords: 4, overlapWords: 2);
        Assert.Equal(["uno dos\n\ntres cuatro", "tres cuatro cinco seis", "siete ocho", "nueve"],
            chunks.Select(c => c.Text));
        Assert.Equal(["A", "B"], chunks[1].Headings);
        Assert.Equal(["A", "C"], chunks[2].Headings);
        Assert.Equal(["D"], chunks[3].Headings);
        Assert.Null(chunks[0].PageNumber);
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.Chunk(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.Chunk(4, 4));
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.Chunk(4, -1));
        Assert.Empty(Markdown("  \n").Chunk());
    }

    [Fact]
    public void Word_reads_compressed_body_styles_runs_entities_breaks_and_table_cells()
    {
        var file = Word("""
            <d:p><d:pPr><d:pStyle d:val="Heading2"/></d:pPr><d:r><d:t>Resumen</d:t></d:r></d:p>
            <d:p><d:r><d:t xml:space="preserve">España &amp; </d:t></d:r><d:r><d:t>Perú</d:t>
            <d:br/><d:t>Capital</d:t><d:tab/><d:t>Lima</d:t></d:r></d:p>
            <d:tbl><d:tr><d:tc><d:p><d:r><d:t>A</d:t></d:r></d:p></d:tc>
            <d:tc><d:p><d:r><d:t>B</d:t></d:r></d:p></d:tc></d:tr></d:tbl>
            """);
        var doc = DocumentConverter.Convert(file, "informe.DOCX");
        Assert.Equal("## Resumen\n\nEspaña & Perú\nCapital\tLima\n\n| A   | B   |\n|-----|-----|", doc.ToMarkdown());
        Assert.Equal(["Resumen"], Assert.Single(doc.Chunk()).Headings);
    }

    [Fact]
    public void Word_table_keeps_cells_and_numeric_columns_and_chunks_without_markup()
    {
        var doc = DocumentConverter.Convert(Word("""
            <d:tbl>
              <d:tr><d:tc><d:p><d:r><d:t>Sitio</d:t></d:r></d:p></d:tc><d:tc><d:p><d:r><d:t>Altitud</d:t></d:r></d:p></d:tc></d:tr>
              <d:tr><d:tc><d:p><d:r><d:t>A</d:t></d:r></d:p></d:tc><d:tc><d:p><d:r><d:t>100</d:t></d:r></d:p></d:tc></d:tr>
              <d:tr><d:tc><d:p><d:r><d:t>B</d:t></d:r></d:p></d:tc><d:tc><d:p><d:r><d:t>1200</d:t></d:r></d:p></d:tc></d:tr>
            </d:tbl>
            <d:p><d:r><d:t>Fin</d:t></d:r></d:p>
            """), "datos.docx");
        Assert.Equal(BlockKind.Table, doc.Blocks[0].Kind);
        Assert.Equal(["B", "1200"], doc.Blocks[0].Rows[2]);
        Assert.Equal("| Sitio   |   Altitud |\n|---------|-----------|\n| A       |       100 |\n| B       |      1200 |\n\nFin", doc.ToMarkdown());
        Assert.Equal(["Sitio\tAltitud\nA\t100", "B\t1200\n\nFin"], doc.Chunk(4).Select(c => c.Text));
    }

    [Fact]
    public void Word_escapes_pipes_and_preserves_empty_cells_and_multiline_text()
    {
        var doc = DocumentConverter.Convert(Word("""
            <d:tbl><d:tr><d:tc><d:p/></d:tc><d:tc><d:p><d:r><d:t>A|B</d:t></d:r></d:p>
            <d:p><d:r><d:t>C</d:t></d:r></d:p></d:tc></d:tr></d:tbl>
            """), "table.docx");
        Assert.Equal(["", "A|B\nC"], doc.Blocks[0].Rows[0]);
        Assert.Contains(@"A\|B<br>C", doc.ToMarkdown());
    }

    [Fact]
    public void Markdown_table_preserves_alignment_source_and_escaped_cells()
    {
        const string input = "| A | B |\n| :--- | ---: |\n| x\\|y | 42 |";
        var doc = Markdown(input);
        Assert.Equal(input, doc.ToMarkdown());
        var block = Assert.Single(doc.Blocks);
        Assert.Equal(BlockKind.Table, block.Kind);
        Assert.Equal(["x|y", "42"], block.Rows[1]);
        Assert.Equal("A\tB\nx|y\t42", Assert.Single(doc.Chunk()).Text);
        Assert.Equal(BlockKind.Paragraph, Markdown("| prose |\n| ordinary |").Blocks[0].Kind);
        Assert.Equal(BlockKind.Code, Markdown("~~~\n" + input + "\n~~~").Blocks[0].Kind);
    }

    [Fact]
    public void Pdf_follows_page_tree_and_contents_order_and_decodes_strings_and_kerning()
    {
        var file = Pdf(
            "BT /F1 12 Tf (Final) Tj ET",
            """BT /F1 12 Tf [(Hola) -300 (Espa\361a)] TJ T* (a \(b\)) Tj ET""",
            "BT <FEFF00C100720062006F006C> Tj ET");
        var doc = DocumentConverter.Convert(file, "digital.pdf");
        Assert.Equal("Hola España\na (b)\nÁrbol\n\nFinal", doc.ToMarkdown());
        Assert.Equal([1, 2], doc.Chunk().Select(c => c.PageNumber!.Value));
        Assert.Equal("Final", doc.Chunk()[1].Text);
    }

    [Fact]
    public void Pdf_expands_latin_ligatures_for_searchable_text()
    {
        var file = Pdf("", "BT /F1 12 Tf <01020304050607> Tj ET", "",
            "1 beginbfrange <01> <07> <FB00> endbfrange");
        Assert.Equal("ff" + "fi" + "fl" + "ffi" + "ffl" + "st" + "st",
            DocumentConverter.Convert(file, "ligatures.pdf").ToMarkdown());
    }

    [Fact]
    public void Pdf_maps_multibyte_glyphs_through_compressed_ToUnicode()
    {
        var file = Pdf("BT (End) Tj ET", "BT /F1 12 Tf <000100020003> Tj ET", "",
            "1 beginbfchar <0001> <00D1> endbfchar 1 beginbfrange <0002> <0003> <0061> endbfrange");
        Assert.Equal("Ñab", DocumentConverter.Convert(file, "a.pdf").Blocks[0].Text);
    }

    [Fact]
    public void Pdf_decodes_ascii85_wrapped_flate_and_retains_physical_page_number()
    {
        var doc = DocumentConverter.Convert(Pdf("ASCII85", "", ""), "report.pdf");
        Assert.Equal("Digital", doc.ToMarkdown());
        Assert.Equal(2, Assert.Single(doc.Chunk()).PageNumber);
    }

    [Fact]
    public void Pdf_rejects_revisions_instead_of_returning_obsolete_text()
    {
        byte[] revised = [.. Pdf("BT (old) Tj ET", "", ""), .. "xref\ntrailer\n<< /Prev 1 >>\nstartxref\n2\n%%EOF\n"u8];
        Assert.Throws<NotSupportedException>(() => DocumentConverter.Convert(revised, "update.pdf"));
    }

    [Fact]
    public void Chunking_does_not_repeat_the_final_overlap_or_split_surrogate_pairs()
    {
        var doc = Markdown("Uno\t🌳 dos  tres\ncuatro");
        Assert.Equal(["Uno\t🌳 dos", "dos  tres\ncuatro"], doc.Chunk(3, 1).Select(c => c.Text));
        Assert.Equal(["Uno", "🌳", "dos", "tres", "cuatro"], doc.Chunk(1).Select(c => c.Text));
    }

    [Fact]
    public void Rejects_unknown_containers_image_only_pdfs_and_unsafe_xml()
    {
        Assert.Throws<NotSupportedException>(() => DocumentConverter.Convert([], "a.xls"));
        Assert.Throws<InvalidDataException>(() => DocumentConverter.Convert("bad"u8.ToArray(), "a.pdf"));
        Assert.Throws<InvalidDataException>(() => DocumentConverter.Convert("bad"u8.ToArray(), "a.docx"));
        Assert.Throws<NotSupportedException>(() => DocumentConverter.Convert(Pdf("", "q /Img Do Q", ""), "scan.pdf"));
        Assert.Throws<InvalidDataException>(() => DocumentConverter.Convert(Word("", "<!DOCTYPE document>"), "a.docx"));
    }

    private static byte[] Word(string body, string prefix = "")
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, true))
        using (var writer = new StreamWriter(zip.CreateEntry("word/document.xml").Open()))
            writer.Write($"""{prefix}<d:document xmlns:d="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><d:body>{body}</d:body></d:document>""");
        return buffer.ToArray();
    }

    private static byte[] Pdf(string end, string start, string more, string? cmap = null)
    {
        static string StreamObject(string value)
        {
            if (value == "ASCII85")
            {
                // ASCII85(zlib("BT (Digital) Tj ET")), as used by ReportLab.
                const string encoded = """Garg^;:':(9[>7]bgBAqa\m'e!<=mj"^M~>""";
                return $"<< /Length {encoded.Length} /Filter [/ASCII85Decode /FlateDecode] >>\nstream\n{encoded}\nendstream";
            }
            using var buffer = new MemoryStream();
            using (var zlib = new ZLibStream(buffer, CompressionLevel.Optimal, true))
                zlib.Write(Encoding.Latin1.GetBytes(value));
            return $"<< /Length {buffer.Length} /Filter /FlateDecode >>\nstream\n{Encoding.Latin1.GetString(buffer.ToArray())}\nendstream";
        }

        string[] objects = [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [4 0 R 3 0 R] /Count 2 /MediaBox [0 0 612 792] /Resources << /Font << /F1 8 0 R >> >> >>",
            "<< /Type /Page /Parent 2 0 R /Contents 5 0 R >>",
            "<< /Type /Page /Parent 2 0 R /Contents [6 0 R 7 0 R] >>",
            StreamObject(end), StreamObject(start), StreamObject(more),
            cmap == null ? "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>"
                         : "<< /Type /Font /Subtype /Type0 /ToUnicode 9 0 R >>",
            StreamObject(cmap ?? "")
        ];
        var pdf = new StringBuilder("%PDF-1.6\n");
        var xref = new StringBuilder("xref\n0 10\n0000000000 65535 f \n");
        for (int i = 0; i < objects.Length; i++)
        {
            xref.Append($"{pdf.Length:D10} 00000 n \n");
            pdf.Append($"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }
        int offset = pdf.Length;
        pdf.Append(xref).Append($"trailer\n<< /Size 10 /Root 1 0 R >>\nstartxref\n{offset}\n%%EOF\n");
        return Encoding.Latin1.GetBytes(pdf.ToString());
    }
}
