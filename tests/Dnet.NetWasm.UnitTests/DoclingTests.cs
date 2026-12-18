using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Dnet.Docling;

namespace Dnet.NetWasm.UnitTests;

public sealed class DoclingTests
{
    private static DoclingDocument Markdown(string text) =>
        DocumentConverter.Convert(Encoding.UTF8.GetBytes(text), "notes.MD");

    private sealed class MeteredPdf(byte[] bytes) : MemoryStream(bytes)
    {
        internal long BytesRead;
        internal int LargestBuffer;
        public override int Read(byte[] buffer,int offset,int count)
        {
            LargestBuffer = Math.Max(LargestBuffer,count);
            return base.Read(buffer,offset,count);
        }
        public override int Read(Span<byte> buffer)
        {
            int read = base.Read(buffer);
            BytesRead += read;
            return read;
        }
    }

    private static byte[] FilteredPage(byte[] content,string filters,string options = "",string extra = "")
    {
        return Encoding.Latin1.GetBytes("%PDF-1.6\n1 0 obj << /Type /Catalog /Pages 2 0 R "+
            "/Outlines << /First << /Title (View) /Dest [3 0 R /XYZ 40 170 null] >> >> >> endobj\n"+
            "2 0 obj << /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 300 300] >> endobj\n"+
            $"3 0 obj << /Type /Page /Contents 4 0 R {options} >> endobj\n"+
            $"4 0 obj << /Length {content.Length} {filters} >> stream\n{Encoding.Latin1.GetString(content)}\nendstream\nendobj\n"+
            extra+"\ntrailer << /Root 1 0 R >>\n%%EOF");
    }

    [Fact]
    public void Pdf_user_units_scale_visible_page_paint_and_bookmarks_once()
    {
        var pdf = FilteredPage("BT 40 170 Td (Scaled) Tj ET 40 70 10 5 re f"u8.ToArray(),"",
            "/UserUnit 2.5 /Rotate 90 /CropBox [20 50 180 250]");
        var doc = DocumentConverter.Convert(pdf,"units.pdf");
        var page = Assert.Single(doc.Pages);
        Assert.Equal(400,page.Width);
        Assert.Equal(500,page.Height);
        Assert.Equal(90,page.Rotation);
        Assert.Equal(50,doc.Blocks[0].Words[0].Box.Left);
        Assert.Equal(50,page.Shapes[0].X1);
        Assert.Equal(new DocumentBookmark("View",1,1,50,200),Assert.Single(doc.Bookmarks));
    }

    [Fact]
    public void Pdf_filter_arrays_handle_transport_filters_and_run_lengths_on_seekable_input()
    {
        byte[] literal = "BT (Decoded) Tj ET"u8.ToArray();
        byte[] runs = [2,66,84,32,254,32,(byte)(literal.Length-4),..literal[3..],128];
        byte[] hex = Encoding.ASCII.GetBytes(Convert.ToHexString(runs)+">");
        using var stream = new MemoryStream(FilteredPage(hex,"/Filter [/ASCIIHexDecode /RunLengthDecode] /DecodeParms [null null]"));
        Assert.Equal("Decoded",Assert.Single(DocumentConverter.ReadPdfPages(stream).Single().Blocks).Text);
        var pdf = FilteredPage("6<#'U:i'QSDCH]-C*5rE~>"u8.ToArray(),"/Filter /ASCII85Decode");
        Assert.Equal("Plain",DocumentConverter.Convert(pdf,"plain.pdf").ToMarkdown());
        Assert.Throws<InvalidDataException>(() => DocumentConverter.Convert(FilteredPage([4,1,2],"/Filter /RL"),"bad.pdf"));
        Assert.Throws<InvalidDataException>(() => DocumentConverter.Convert(FilteredPage("ABQ>"u8.ToArray(),"/Filter /AHx"),"bad.pdf"));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Lzw_handles_width_changes_special_next_code_and_reset(int early)
    {
        var bytes = new List<byte>();
        int width = 9, next = 258, pending = 0, count = 0;
        void Write(int code)
        {
            pending = (pending << width) | code;
            count += width;
            while (count >= 8) { count -= 8; bytes.Add((byte)(pending >> count)); }
        }
        Write(256);
        for (int i = 0; i < 2200; i++)
        {
            Write(32);
            if (i != 0 && ++next+early == 1 << width) width++;
        }
        Write(256);
        width = 9;
        foreach (byte value in "BT (A"u8) Write(value);
        Write(262); // The next dictionary entry is AA.
        foreach (byte value in ") Tj ET"u8) Write(value);
        Write(257);
        if (count > 0) bytes.Add((byte)(pending << (8-count)));
        var pdf = FilteredPage(bytes.ToArray(),$"/Filter /LZWDecode /DecodeParms << /EarlyChange {early} >>");
        Assert.Equal("AAA",DocumentConverter.Convert(pdf,"dictionary.pdf").ToMarkdown());
        Assert.Throws<InvalidDataException>(() => DocumentConverter.Convert(FilteredPage([128,127,255],"/Filter /LZW"),"bad.pdf"));
    }

    [Fact]
    public void Predictors_are_undone_before_the_next_stream_filter()
    {
        static byte[] Compressed(byte[] input,string filters)
        {
            using var buffer = new MemoryStream();
            using (var z = new ZLibStream(buffer,CompressionLevel.Optimal,true)) z.Write(input);
            return FilteredPage(buffer.ToArray(),filters);
        }
        byte[] plain = "BT (Prediction) Tj ET"u8.ToArray();
        byte[] encoded = [(byte)(plain.Length-1),..plain,128];
        for (int i = encoded.Length-1; i > 0; i--) encoded[i] -= encoded[i-1];
        var chained = Compressed([1,..encoded],$"/Filter [/Fl /RL] /DecodeParms [<< /Predictor 15 /Columns {encoded.Length} >> null]");
        Assert.Equal("Prediction",DocumentConverter.Convert(chained,"combined.pdf").ToMarkdown());
        for (int i = plain.Length-1; i > 0; i--) plain[i] -= plain[i-1];
        var tiff = Compressed(plain,$"/Filter /Fl /DecodeParms << /Predictor 2 /Columns {plain.Length} >>");
        Assert.Equal("Prediction",DocumentConverter.Convert(tiff,"content.pdf").ToMarkdown());
        foreach (string options in new[] {"/Colors 0","/Columns 2147483647","/BitsPerComponent 3","/Columns 8","/Columns 1"})
        {
            var invalid = Compressed([7,0],$"/Filter /Fl /DecodeParms << /Predictor 12 {options} >>");
            Assert.Throws<InvalidDataException>(() => DocumentConverter.Convert(invalid,"predictor.pdf"));
        }
    }

    [Fact]
    public async Task Windowed_conversion_skips_unused_pdf_streams_and_verifies_signed_ranges()
    {
        var pdf = Pdf("BT (second) Tj ET","BT (first) Tj ET","",
            extraObjects:["<< /Length 2000000 >>\nstream\n"+new string('x',2000000)+"\nendstream"]);
        using var input = new MeteredPdf(pdf);
        var doc = await DocumentConverter.ConvertAsync(input,"pages.pdf");
        Assert.Equal(["first","second"],doc.Blocks.Select(b=>b.Text));
        Assert.InRange(input.BytesRead,1,160000);
        Assert.Equal(input.Length,input.Position);
        byte[] signed = File.ReadAllBytes(Path.Combine(LocalizationTests.FindRoot(),"tools/e2e/docling-corpus/signed-renewal.pdf"));
        using var source = new MeteredPdf(signed);
        var verified = await DocumentConverter.ConvertAsync(source,"signed.pdf");
        Assert.Equal("verified",verified.Metadata["signature.approval.integrity"]);
        Assert.Equal(DocumentConverter.Convert(signed,"signed.pdf").Metadata["signature.approval.sha256"],
            verified.Metadata["signature.approval.sha256"]);
        Assert.True(source.BytesRead > 0);
    }

    [Fact]
    public async Task Windowed_text_normalizes_lines_preserves_quotes_and_checks_legacy_encoding()
    {
        string prefix = new string('a',65534);
        foreach (var (name,text) in new[] { ("words.txt",prefix+"é\r\n\r\nParagraph\r\nLine"),
            ("data.csv","A,B\r\n\""+prefix+"\"\"é\r\nend\",4"),
            ("data.tsv","a\tb\r1\t2\r\n") })
        {
            byte[] data = Encoding.UTF8.GetBytes(text);
            using var input = new MeteredPdf(data);
            var doc = await DocumentConverter.ConvertAsync(input,name);
            Assert.Equal(DocumentConverter.Convert(data,name).ToJson(true),doc.ToJson(true));
            Assert.InRange(input.LargestBuffer,1,16384);
        }
        using var latin = new MemoryStream(Encoding.Latin1.GetBytes("a,b\ncafé,1"));
        Assert.Contains("latin1-input",(await DocumentConverter.ConvertAsync(latin,"data.csv")).CompatibilityWarnings);
        using var broken = new MemoryStream([0xff,44,0,65]);
        await Assert.ThrowsAsync<InvalidDataException>(()=>DocumentConverter.ConvertAsync(broken,"data.csv"));
    }

    [Fact]
    public void Seekable_page_iteration_skips_unreferenced_payloads_and_restores_position()
    {
        var pdf = Pdf("BT (second) Tj ET","BT (first) Tj ET","",
            extraObjects:["<< /Length 2000000 >>\nstream\n"+new string('x',2000000)+"\nendstream"]);
        using var input = new MeteredPdf([1,2,3,..pdf]) { Position = 3 };
        Assert.Equal("first",Assert.Single(DocumentConverter.ReadPdfPages(input).First().Blocks).Text);
        Assert.Equal(3,input.Position);
        Assert.InRange(input.BytesRead,1,160000);
        Assert.Equal(["first","second"],DocumentConverter.ReadPdfPages(input).Select(p => p.Blocks.Single().Text));
        Assert.Equal(3,input.Position);
        Assert.Throws<InvalidDataException>(() => DocumentConverter.ReadPdfPages(input,20).ToArray());
        Assert.Throws<OperationCanceledException>(() => DocumentConverter.ReadPdfPages(input,cancellationToken:new(true)).ToArray());
        Assert.Equal(3,input.Position);
    }

    [Fact]
    public void Certificate_filter_uses_local_recipient_and_honors_extraction_rights()
    {
        byte[] payload = new byte[24];
        payload[23] = 16;
        using var aes = System.Security.Cryptography.Aes.Create();
        aes.Key = System.Security.Cryptography.SHA256.HashData([.. payload.AsSpan(0,20),1,2,3,4]);
        var data = aes.IV.Concat(aes.EncryptCbc("BT (Local) Tj ET"u8,aes.IV)).ToArray();
        byte[] pdf = Encoding.Latin1.GetBytes("%PDF-1.7\n1 0 obj << /Type /Catalog /Pages 2 0 R >> endobj\n"+
            "2 0 obj << /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 300 300] >> endobj\n"+
            "3 0 obj << /Type /Page /Contents 4 0 R >> endobj\n"+
            $"4 0 obj << /Length {data.Length} >> stream\n{Encoding.Latin1.GetString(data)}\nendstream\nendobj\n"+
            "5 0 obj << /Filter /Adobe.PubSec /SubFilter /adbe.pkcs7.s5 /V 5 /Length 256 /CF << /DefaultCryptFilter "+
            "<< /CFM /AESV3 /Recipients [<0102> <0304>] >> >> /StmF /DefaultCryptFilter /StrF /DefaultCryptFilter >> endobj\n"+
            "trailer << /Root 1 0 R /Encrypt 5 0 R >>\n%%EOF");
        var doc = DocumentConverter.ConvertCertificatePdf(pdf,"file.pdf",der => der.Span[0] == 3 ? payload.ToArray() : null);
        Assert.Equal("Local",doc.ToMarkdown());
        Assert.Throws<UnauthorizedAccessException>(() => DocumentConverter.ConvertCertificatePdf(pdf,"file.pdf",_ => null));
        payload[23] = 0;
        Assert.Throws<System.Security.SecurityException>(() => DocumentConverter.ConvertCertificatePdf(pdf,"file.pdf",_ => payload.ToArray()));
    }

    [Fact]
    public void Tagged_table_uses_logical_rows_spans_and_page_continuations()
    {
        const string tree = """
            /StructTreeRoot << /K << /S /Table /K [
            << /S /TR /Pg 4 0 R /K << /S /TH /A << /O /Table /ColSpan 2 >> /K 0 >> >>
            << /S /TR /Pg 3 0 R /K [<< /S /TD /K 1 >> << /S /TD /K 0 >>] >>
            ] >> >>
            """;
        var doc = DocumentConverter.Convert(Pdf("/TD << /MCID 0 >> BDC BT 40 400 Td (B) Tj ET EMC " +
            "/TD << /MCID 1 >> BDC BT 10 400 Td (A) Tj ET EMC",
            "/TH << /MCID 0 >> BDC BT 10 700 Td (Head) Tj ET EMC","",catalog:tree),"rows.pdf");
        Assert.Equal(2,doc.Blocks.Count);
        foreach (var copy in new[] { doc, DocumentConverter.Convert(Encoding.UTF8.GetBytes(doc.ToJson(true)),"copy.json") })
        {
            var table = Assert.Single(copy.LogicalTables());
            Assert.Equal(2,table.CellSpan(0,1).Width);
            Assert.Equal(["A","B"],table.Rows[1]);
            Assert.Equal([1,2],table.Provenance.Select(x => x.PageNumber));
        }
    }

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

    [Theory]
    [InlineData(1,0)]
    [InlineData(4,0)]
    [InlineData(4,1)]
    [InlineData(4,3)]
    [InlineData(8,7)]
    public void Word_windows_preserve_separators_across_paragraphs_and_partial_overlaps(int size,int overlap)
    {
        const string input = "   one\t  two\n\nthree\nline\u2003four\n\n  six\tseven eight  ";
        var doc = DocumentConverter.Convert(Encoding.UTF8.GetBytes(input),"lines.txt");
        var words = System.Text.RegularExpressions.Regex.Matches(input,@"\S+");
        var expected = new List<string>();
        for (int first = 0; first < words.Count; first += size-overlap)
        {
            var last = words[Math.Min(first+size,words.Count)-1];
            expected.Add(input[words[first].Index..(last.Index+last.Length)]);
            if (first+size >= words.Count) break;
        }
        Assert.Equal(expected,doc.Chunk(size,overlap).Select(c=>c.Text));
    }

    [Fact]
    public void Large_paragraphs_allocate_output_without_a_second_section_copy()
    {
        string text = string.Join("\n\n",Enumerable.Repeat(string.Concat(Enumerable.Repeat("a longer word ",80)),1024));
        var doc = DocumentConverter.Convert(Encoding.UTF8.GetBytes(text),"large.txt");
        _ = doc.Chunk(64,8);
        _ = doc.ToMarkdown();
        long before = GC.GetAllocatedBytesForCurrentThread();
        var markdown = doc.ToMarkdown();
        var chunks = doc.Chunk(64,8);
        long allocated = GC.GetAllocatedBytesForCurrentThread()-before;
        Assert.Equal(text,markdown);
        Assert.Equal(4389,chunks.Count);
        Assert.True(allocated < 6L*text.Length,$"Allocated {allocated:N0} bytes.");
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
    public void Positioned_pdf_reconstructs_order_titles_columns_and_source_boxes()
    {
        var doc = DocumentConverter.Convert(Pdf("", """
            BT /F1 12 Tf 1 0 0 1 340 710 Tm (Right one) Tj 1 0 0 1 340 690 Tm (Right two) Tj
            1 0 0 1 40 710 Tm (Left one) Tj 1 0 0 1 40 690 Tm (Left two) Tj
            /F1 24 Tf 1 0 0 1 40 755 Tm (Title) Tj ET
            """, ""), "columns.pdf");
        Assert.Equal(612, doc.Pages[0].Width);
        Assert.Equal(792, doc.Pages[1].Height);
        Assert.Equal(BlockKind.Heading, doc.Blocks[0].Kind);
        Assert.True(doc.ToPlainText().IndexOf("Left two", StringComparison.Ordinal) < doc.ToPlainText().IndexOf("Right one", StringComparison.Ordinal));
        Assert.Equal(40, doc.Blocks[0].Box!.Left);
        Assert.NotEmpty(doc.Blocks[1].Words);
        Assert.Equal(1, doc.Chunk(new ChunkOptions())[0].PageNumber);
    }

    [Fact]
    public void Pdf_positions_words_with_font_advances_kerning_and_text_state()
    {
        var doc = DocumentConverter.Convert(Pdf("", """
            BT /F1 10 Tf 1 0 0 1 40 700 Tm
            q 1 Tc 2 Tw 50 Tz 3 Ts [(AB) -300 (B A)] TJ Q
            1 0 0 1 40 660 Tm (BA) Tj ET
            """, "", font: "<< /Subtype /TrueType /FirstChar 65 /Widths [200 800] /FontDescriptor << /MissingWidth 300 >> >>"), "metrics.pdf");
        var row = doc.Blocks[0];
        Assert.Equal("AB B A", row.Text);
        Assert.Equal(["AB", "B", "A"], row.Words.Select(word => word.Text));
        Assert.Equal(40, row.Words[0].Box.Left);
        Assert.Equal(45.5, row.Words[0].Box.Right, 4);
        Assert.Equal(47.5, row.Words[1].Box.Left, 4);
        Assert.Equal(55, row.Words[2].Box.Left, 4);
        Assert.Equal(56, row.Box!.Right, 4);
        Assert.Equal(80.5, row.Box.Top, 4);
        Assert.Equal(50, doc.Blocks[1].Box!.Right, 4);
        Assert.Equal(123.5, doc.Blocks[1].Box!.Top, 4);
    }

    [Fact]
    public void Pdf_repositioned_wide_glyphs_stay_in_the_same_word()
    {
        var doc = DocumentConverter.Convert(Pdf("", """
            BT /F1 10 Tf 1 0 0 1 40 700 Tm (WWWWWW) Tj 1 0 0 1 100 700 Tm (W) Tj ET
            """, "", font: "<< /Subtype /TrueType /FirstChar 87 /Widths [1000] >>"), "wide.pdf");
        var word = Assert.Single(Assert.Single(doc.Blocks).Words);
        Assert.Equal("WWWWWWW", word.Text);
        Assert.Equal(110, word.Box.Right);
    }

    [Fact]
    public void Pdf_without_usable_widths_keeps_word_areas_searchable()
    {
        var doc = DocumentConverter.Convert(Pdf("", "BT /F1 10 Tf 1 0 0 1 20 750 Tm (Find) Tj ET", "",
            font: "<< /Subtype /Type1 /FontDescriptor << /MissingWidth 0 >> >>"), "fallback.pdf");
        var word = Assert.Single(Assert.Single(doc.Blocks).Words);
        Assert.Equal(40, word.Box.Right);
    }

    [Theory]
    [InlineData("1 [600 200] 3 4 800")]
    [InlineData("3 4 800 1 [600 200]")]
    [InlineData("3 [800] 1 [600] 4 [800] 2 [200]")]
    public void Pdf_cid_widths_track_glyphs_before_unicode_expansion(string widths)
    {
        string font = $"""
            << /Subtype /Type0 /Encoding /Identity-H /ToUnicode 9 0 R
               /DescendantFonts [<< /DW 300 /W [{widths}] >>] >>
            """;
        const string cmap = "5 beginbfchar <0001> <FB01> <0002> <0020> <0003> <0041> <0004> <0042> <0005> <0043> endbfchar";
        var doc = DocumentConverter.Convert(Pdf("", "BT /F1 10 Tf 1 0 0 1 20 750 Tm <00010002000300040005> Tj ET", "", cmap, font), "cid.pdf");
        var row = Assert.Single(doc.Blocks);
        Assert.Equal("fi ABC", row.Text);
        Assert.Equal(26, row.Words[0].Box.Right, 4);
        Assert.Equal(28, row.Words[1].Box.Left, 4);
        Assert.Equal(47, row.Words[1].Box.Right, 4);
    }

    [Theory]
    [InlineData("/W [4 [600] 1 4 500]")]
    [InlineData("/W [2 [300] 2 [300]]")]
    [InlineData("/W [3 1 500]")]
    [InlineData("/W [65535 [500 500]]")]
    [InlineData("/W2 [3 4 -1000 500 880 2 [-1100 500 880 -1200 500 880]]")]
    [InlineData("/W2 [1 [-1000 500]]")]
    public void Pdf_cid_metrics_reject_overlaps_and_invalid_bounds(string metrics)
    {
        string font = $"""
            << /Subtype /Type0 /Encoding /Identity-V /ToUnicode 9 0 R
               /DescendantFonts [<< {metrics} >>] >>
            """;
        var source = Pdf("", "BT /F1 10 Tf <0001> Tj ET", "", "1 beginbfchar <0001> <0041> endbfchar", font);
        Assert.Throws<InvalidDataException>(()=>DocumentConverter.Convert(source,"bad-widths.pdf"));
    }

    [Fact]
    public void Pdf_word_boxes_follow_rotated_text_and_explicit_repositioning()
    {
        var doc = DocumentConverter.Convert(Pdf("", """
            BT /F1 10 Tf 0 1 -1 0 30 500 Tm (Hi) Tj
            1 0 0 1 40 400 Tm (A) Tj 1 0 0 1 45 400 Tm (B) Tj ET
            """, ""), "rotated.pdf");
        var hi = Assert.Single(doc.Blocks[0].Words).Box;
        Assert.Equal(282.56,hi.Top,6); // Helvetica H=722, i=222
        Assert.Equal(new DocumentBox(21.5, hi.Top, 31.5, 292), hi);
        Assert.Equal("AB", doc.Blocks[1].Text);
        var ab = Assert.Single(doc.Blocks[1].Words).Box;
        Assert.Equal(51.67,ab.Right,6);
        Assert.Equal(new DocumentBox(40, 383.5, ab.Right, 393.5), ab);
    }

    [Fact]
    public void Pdf_inline_images_have_exact_boundaries_and_keep_following_text()
    {
        const string stream = "q 30 0 0 10 15 600 cm BI /W 2 /H 1 /BPC 8 /CS /RGB ID  EI ab EI Q " +
            "BI /W 2 /H 1 /CS /G /BPC 8 /F /AHx ID 00ff> EI BT 20 640 Td (After) Tj ET";
        var doc = DocumentConverter.Convert(Pdf("", stream, ""), "inline.pdf");
        Assert.Equal(2, doc.Images.Count);
        Assert.Equal(new DocumentBox(15, 182, 45, 192), doc.Blocks[0].Box);
        Assert.Equal("After", doc.Blocks[2].Text);
        const string cmyk = "BI /W 1 /H 1 /CS /CMYK /BPC 8 /F /AHx ID 00ffff00> EI BT (Red) Tj ET";
        const string rgb = "BI /W 1 /H 1 /CS /RGB /BPC 8 /F /AHx ID ff2e17> EI BT (Red) Tj ET";
        Assert.Equal(DocumentConverter.Convert(Pdf("", rgb, ""), "rgb.pdf").Images[0].Bytes.ToArray(),
            DocumentConverter.Convert(Pdf("", cmyk, ""), "cmyk.pdf").Images[0].Bytes.ToArray());
        using var buffer = new MemoryStream();
        using (var zlib = new ZLibStream(buffer, CompressionLevel.Fastest, true)) zlib.Write([0, 255]);
        string compressed = Convert.ToHexString(buffer.ToArray());
        var variants = new[]
        {
            $"[/AHx /Fl] /DP [null null] ID {compressed}>",
            "/A85 ID !<3~>",
            "/RL ID "+Encoding.Latin1.GetString([1,0,255,128]),
            "/LZW ID "+Encoding.Latin1.GetString([128,0,31,240,16]),
            "[/AHx /RL] ID 0100ff80>"
        };
        foreach (var filter in variants)
        {
            var inline = stream.Replace("/AHx ID 00ff>",filter);
            var result = DocumentConverter.Convert(Pdf("",inline,""),"filters.pdf");
            Assert.Equal(doc.Images[1].Bytes.ToArray(),result.Images[1].Bytes.ToArray());
            Assert.Equal("After",result.Blocks[2].Text);
        }
        var flate = stream.Replace("/AHx ID 00ff>", "/Fl ID " + Encoding.Latin1.GetString(buffer.ToArray()));
        Assert.Equal(doc.Images[1].Bytes.ToArray(), DocumentConverter.Convert(Pdf("", flate, ""), "images.pdf").Images[1].Bytes.ToArray());
        Assert.Throws<InvalidDataException>(() => DocumentConverter.Convert(Pdf("", stream.Replace("ab EI", "ab XX"), ""), "bad.pdf"));
    }

    [Fact]
    public void Rotated_and_sheared_images_keep_their_source_transform_and_interpolation_through_json()
    {
        const string image = "BI /W 2 /H 1 /BPC 8 /CS /RGB /I true /F /AHx ID ff00000000ff> EI";
        var doc = DocumentConverter.Convert(Pdf("", $"q 0 60 -30 0 90 600 cm {image} Q q 40 0 15 30 20 500 cm {image} Q", ""), "pictures.pdf");
        var restored = DocumentConverter.Convert(Encoding.UTF8.GetBytes(doc.ToJson(true)), "pictures.json");
        foreach (var value in new[] { doc,restored })
        {
            Assert.Equal(2, value.Images.Count);
            Assert.True(value.Images[0].Interpolate);
            Assert.Equal(new DocumentBox(60,132,90,192),value.Blocks[0].Box);
            Assert.Equal((0d,-60d,30d,0d,60d,192d),value.Blocks[0].ImageTransform!.Value);
            Assert.Equal((40d,0d,-15d,30d,35d,262d),value.Blocks[1].ImageTransform!.Value);
        }
    }

    [Fact]
    public void Pdf_fixed_byte_mappings_take_precedence_over_a_generic_code_space()
    {
        const string map = "1 begincodespacerange <0000> <FFFF> endcodespacerange 1 beginbfrange <41> <43> <0041> endbfrange";
        var doc = DocumentConverter.Convert(Pdf("", "BT /F1 12 Tf (ABC) Tj ET", "", map), "generic.pdf");
        Assert.Equal("ABC", doc.ToMarkdown());
    }

    [Theory]
    [InlineData("3", "<0020> <0020>", "A B")]
    [InlineData("4", "<0020> <0020> <20> <0058>", "AXB")]
    [InlineData("4", "<20> <0058> <0020> <0020>", "AXB")]
    public void Pdf_simple_fonts_keep_byte_boundaries_with_zero_padded_unicode_keys(string count,string middle,string expected)
    {
        string map = "1 begincodespacerange <0000> <FFFF> endcodespacerange " +
            $"{count} beginbfchar <01> <0041> {middle} <02> <0042> endbfchar";
        const string font = "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /ToUnicode 9 0 R >>";
        var doc = DocumentConverter.Convert(Pdf("", "BT /F1 12 Tf <012002> Tj ET", "", map,font), "padded.pdf");
        Assert.Equal(expected,doc.ToMarkdown());
    }

    [Fact]
    public void Pdf_does_not_require_unicode_until_a_composite_font_shows_text()
    {
        static byte[] Source(string content) => Pdf("",content,"",
            resources:"/Font << /Unused 10 0 R /F1 8 0 R >>",
            extraObjects:["<< /Subtype /Type0 /Encoding /Identity-H >>"]);
        var scoped = Source("BT /F1 12 Tf ET q /Unused 10 Tf Q BT (restored) Tj ET");
        Assert.Equal("restored", DocumentConverter.Convert(scoped,"scoped.pdf").ToMarkdown());
        var used = Source("BT /Unused 10 Tf <0001> Tj ET");
        Assert.Throws<NotSupportedException>(()=>DocumentConverter.Convert(used,"used.pdf"));
    }

    [Fact]
    public void Pdf_decodes_mixed_one_and_two_byte_character_codes()
    {
        const string map = "2 begincodespacerange <00> <7F> <8100> <81FF> endcodespacerange " +
            "3 beginbfchar <41> <0041> <8141> <00D1> <42> <0042> endbfchar";
        var doc = DocumentConverter.Convert(Pdf("", "BT /F1 12 Tf <41814142> Tj ET", "", map), "variable.pdf");
        Assert.Equal("AÑB", doc.ToMarkdown());
    }

    [Fact]
    public void Pdf_keeps_a_sidebar_separate_when_only_some_baselines_match()
    {
        var doc = DocumentConverter.Convert(Pdf("", """
            BT /F1 14 Tf 1 0 0 1 280 730 Tm (Experience) Tj
            /F1 10 Tf 1 0 0 1 280 710 Tm (Role one) Tj 1 0 0 1 280 680 Tm (Role two) Tj
            1 0 0 1 280 645 Tm (Role three) Tj 1 0 0 1 280 610 Tm (Role four) Tj
            /F1 18 Tf 1 0 0 1 60 710 Tm (Profile) Tj
            /F1 10 Tf 1 0 0 1 40 685 Tm (Summary) Tj 1 0 0 1 40 671 Tm (Languages) Tj
            1 0 0 1 40 645 Tm (Education) Tj 1 0 0 1 40 630 Tm (Contact) Tj ET
            """, ""), "sidebar.pdf");
        Assert.Equal(["Profile", "Summary", "Languages", "Education", "Contact", "Experience",
            "Role one", "Role two", "Role three", "Role four"], doc.Blocks.Select(b => b.Text));
        Assert.Equal(1, doc.Blocks[0].HeadingLevel);
        Assert.Equal(2, doc.Blocks[5].HeadingLevel);
        Assert.DoesNotContain(doc.Chunk(64), part => part.Text.Contains("Contact") && part.Text.Contains("Role one"));
    }

    [Fact]
    public void Pdf_grid_preserves_blank_cells_styles_and_simple_geometry()
    {
        var doc = DocumentConverter.Convert(Pdf("", """
            q 0 0 1 rg 10 650 200 50 re f Q 10 600 200 100 re S
            110 600 m 110 700 l 10 650 m 210 650 l S
            BT /F1 12 Tf 1 0 0 rg 20 680 Td (Name) Tj 100 0 Td (City) Tj
            0 g -100 -50 Td (Adrian) Tj 0 -16 Td (M.) Tj ET
            """, ""), "grid.pdf");
        var table = Assert.Single(doc.Blocks);
        Assert.Equal(["Name", "City"], table.Rows[0]);
        Assert.Equal(["Adrian M.", ""], table.Rows[1]);
        Assert.Equal(new DocumentTextStyle("Helvetica", 12, 0xff0000), table.Words[0].Style);
        Assert.Equal(0, table.Words[^1].Style!.Rgb);
        Assert.Equal(7, doc.Pages[0].Shapes.Count);
        var restored = DocumentConverter.Convert(Encoding.UTF8.GetBytes(doc.ToJson(true)), "grid.json");
        Assert.Equal(doc.Pages[0].Shapes, restored.Pages[0].Shapes);
        Assert.Equal(table.Words, restored.Blocks[0].Words);
    }

    [Fact]
    public void Nested_transparency_groups_compose_once_and_restore_paint_after_the_form()
    {
        const string page = "q /Half gs /Front Do Q BT 10 20 Td (After) Tj ET";
        const string front = "0 0 1 rg 0 0 20 20 re f /Back Do";
        const string back = "1 0 0 rg 10 0 20 20 re f";
        string pdf = $"""
            %PDF-1.6
            1 0 obj << /Type /Catalog /Pages 2 0 R >> endobj
            2 0 obj << /Type /Pages /Count 1 /Kids [3 0 R] /MediaBox [0 0 100 100] >> endobj
            3 0 obj << /Type /Page /Contents 4 0 R /Resources << /ExtGState << /Half << /ca .5 >> >>
              /XObject << /Front 5 0 R /Back 6 0 R >> >> >> endobj
            4 0 obj << /Length {page.Length} >> stream
            {page}
            endstream endobj
            5 0 obj << /Subtype /Form /Group << /S /Transparency /I true /K true >> /BBox [0 0 20 20]
              /Matrix [1 0 0 1 10 10] /Length {front.Length} >> stream
            {front}
            endstream endobj
            6 0 obj << /Subtype /Form /Group << /S /Transparency >> /BBox [0 0 30 30] /Length {back.Length} >> stream
            {back}
            endstream endobj
            trailer << /Root 1 0 R /Size 7 >>
            %%EOF
            """;
        var doc = DocumentConverter.Convert(Encoding.ASCII.GetBytes(pdf), "groups.pdf");
        var p = Assert.Single(doc.Pages);
        Assert.Equal(2, p.Groups.Count);
        var outer = Assert.Single(p.Groups, g => g.Isolated);
        Assert.True(outer.Knockout);
        Assert.False(p.Groups[1].Knockout);
        Assert.Equal(new DocumentPaint(1,.5,"Normal",0), outer.Paint);
        Assert.Equal(6, outer.EndOrder);
        Assert.Equal(new DocumentPaint(2,1,"Normal",1), p.Shapes[0].Paint);
        Assert.Equal(new DocumentPaint(7,1,"Normal",0), doc.Blocks[0].Words[0].Paint);
        Assert.Equal((10d,90d,30d,90d), p.Clips[0].Path.Segments[0]);
        var copy = DocumentConverter.Convert(Encoding.UTF8.GetBytes(doc.ToJson(true)), "groups.json");
        Assert.Equal(p.Groups, copy.Pages[0].Groups);
    }

    [Fact]
    public void Soft_masks_capture_the_current_transform_and_keep_private_marks_out_of_extraction()
    {
        const string mask = """
            .5 g 0 0 10 10 re f
            BT /F1 8 Tf 1 4 Td (Stencil) Tj ET
            BI /W 1 /H 1 /CS /RGB /BPC 8 /F /AHx ID ffffff> EI
            """;
        var pdf = Pdf("", """
            q 1 0 0 1 30 40 cm /Shade gs 1 0 0 rg 0 0 15 15 re f
            /Clear gs 0 0 10 10 re f Q
            BT /F1 12 Tf 10 30 Td (Visible) Tj ET
            """, "", resources: """
            /ExtGState << /Shade << /SMask << /S /Luminosity /BC [1 .5 0] /G 10 0 R >> >>
              /Clear << /SMask /None >> >>
            """, extraObjects: [$"<< /Subtype /Form /Group << /S /Transparency /CS /DeviceRGB >> /BBox [0 0 20 20] /Length {mask.Length} >>\nstream\n{mask}\nendstream"]);
        var doc = DocumentConverter.Convert(pdf, "mask.pdf");
        foreach (var value in new[] { doc, DocumentConverter.Convert(Encoding.UTF8.GetBytes(doc.ToJson(true)), "mask.json") })
        {
            Assert.Equal("Visible", Assert.Single(value.Blocks).Text);
            var p = value.Pages[0];
            var group = Assert.Single(p.Groups);
            Assert.Equal("Luminosity", group.MaskMode);
            Assert.Equal(0xff8000, group.BackdropRgb);
            Assert.Equal(30, p.Shapes[0].X1);
            Assert.Equal("Stencil", Assert.Single(p.MaskWords).Text);
            Assert.Equal(0, Assert.Single(p.MaskPictures).ImageIndex);
            Assert.Equal(group.Paint.Order, p.Shapes[1].Paint!.Value.SoftMask);
            Assert.Equal(0, p.Shapes[2].Paint!.Value.SoftMask);
        }
    }

    [Fact]
    public void Transfer_functions_remap_mask_samples_and_survive_extended_json()
    {
        Test("<< /FunctionType 2 /Domain [0 1] /N 2 >>", 0,64,255);
        Test("<< /FunctionType 2 /Domain [0 1] /N 1 /C0 [1] /C1 [0] /Range [.1 .9] >>", 230,127,26);
        Test("<< /FunctionType 0 /Domain [0 1] /Range [0 1] /Size [2] /BitsPerSample 4 /Length 1 >>\nstream\nð\nendstream",255,127,0);
        Test("""
            << /FunctionType 3 /Domain [0 1] /Bounds [.5] /Encode [0 1 1 0]
            /Functions [<< /FunctionType 2 /Domain [0 1] /N 1 >> << /FunctionType 2 /Domain [0 1] /N 1 >>] >>
            """,0,254,0);
        Test("<< /FunctionType 4 /Domain [0 1] /Range [0 1] /Length 14 >>\nstream\n{ 1 exch sub }\nendstream",255,127,0);
        Test("<< /FunctionType 3 /Domain [0 1] /Bounds [] /Encode [0 1] /Functions [11 0 R] >>");
        Test("<< /FunctionType 0 /Domain [0 1] /Range [0 1] /Size [4] /BitsPerSample 8 /Order 3 /Length 4 >>\nstream\n\0\0ÿ\0\nendstream",0,145,0);
        Test("<< /FunctionType 0 /Domain [0 1] /Range [0 1] /Size [99999999] /BitsPerSample 8 >>");

        static void Test(string function, params int[] expected)
        {
            const string ink = ".5 g 10 20 30 40 re f";
            var pdf = Pdf("", "/Shade gs 0 0 60 60 re f", "",
                resources: "/ExtGState << /Shade << /SMask << /S /Luminosity /G 10 0 R /TR 11 0 R >> >> >>",
                extraObjects: [$"<< /Subtype /Form /Group << /S /Transparency >> /Length {ink.Length} >>\nstream\n{ink}\nendstream",
                function]);
            var doc = DocumentConverter.Convert(pdf, "transfers.pdf");
            foreach (var value in new[] { doc, DocumentConverter.Convert(Encoding.UTF8.GetBytes(doc.ToJson(true)), "mask.json") })
            {
                var group = Assert.Single(value.Pages[0].Groups);
                var table = group.MaskTransfer.Span;
                Assert.Equal(group.Paint.Order, value.Pages[0].Shapes[1].Paint!.Value.SoftMask);
                if (expected.Length == 0) Assert.True(table.IsEmpty);
                else
                {
                    Assert.Equal(256, table.Length);
                    Assert.Equal(expected, new int[] {table[0],table[128],table[255]});
                }
            }
        }
    }

    [Fact]
    public void Original_paint_order_and_graphics_state_survive_layout_edits_and_json()
    {
        var doc = DocumentConverter.Convert(Pdf("", """
            1 0 0 rg 10 10 10 10 re f
            q 0 0 100 100 re W n /Soft gs
              BT /F1 14 Tf 50 30 Td (Bottom) Tj ET
              10 20 m 90 20 l S
              BI /W 1 /H 1 /CS /RGB /BPC 8 /F /AHx ID ff0000> EI
              q /Shade gs 10 10 10 10 re f Q
              20 20 10 10 re f
            Q
            BT /F1 14 Tf 50 80 Td (Top) Tj ET
            """, "", resources: "/ExtGState << /Soft << /ca .5 /CA .25 /BM /Multiply >> /Shade << /BM [/Screen] >> >>"), "layers.pdf");
        var shapes = doc.Pages[0].Shapes;
        var words = doc.Blocks.SelectMany(b => b.Words).ToArray();
        Assert.Equal(["Top","Bottom"], words.Select(w => w.Text));
        Assert.Equal(new DocumentPaint(2, .5, "Multiply", 1), words[1].Paint);
        Assert.Equal(new DocumentPaint(3, .25, "Multiply", 1), shapes[1].Paint);
        Assert.Equal(new DocumentPaint(4, .5, "Multiply", 1), doc.Blocks[0].Paint);
        Assert.Equal(new DocumentPaint(5, .5, "Screen", 1), shapes[2].Paint);
        Assert.Equal(new DocumentPaint(6, .5, "Multiply", 1), shapes[3].Paint);
        Assert.Equal(new DocumentPaint(7, 1, "Normal", 0), words[0].Paint);
        var copy = DocumentConverter.Convert(Encoding.UTF8.GetBytes(doc.ToJson(true)), "layers.json");
        Assert.Equal(shapes, copy.Pages[0].Shapes);
        Assert.Equal(words, copy.Blocks.SelectMany(b => b.Words));
        Assert.Equal(doc.Blocks[0].Paint, copy.Blocks[0].Paint);
        Assert.Equal(words[1].Paint, copy.WithText(2, "Corrected").Blocks[2].Paint);
        Assert.Single(copy.Pages[0].Clips);
    }

    [Fact]
    public void Cubic_paths_and_nested_picture_clips_obey_graphics_state_and_round_trip()
    {
        const string image = "BI /W 1 /H 1 /CS /RGB /BPC 8 /F /AHx ID ff0000> EI";
        var doc = DocumentConverter.Convert(Pdf("", $"""
            0 0 1 rg 0 0 m 0 80 80 80 80 0 c 0 0 l 20 10 5 5 re f*
            q 0 0 100 100 re W n
              q 0 0 m 20 40 40 20 v 60 10 70 0 y W* n {image} Q
              {image}
            Q {image}
            """, ""), "clips.pdf");
        var shape = Assert.Single(doc.Pages[0].Shapes);
        Assert.True(shape.Filled);
        Assert.True(shape.Path!.EvenOdd);
        Assert.Equal(0x0000ff, shape.Rgb);
        Assert.True(shape.Path.Segments.Count > 10);
        Assert.InRange(shape.Y1, 732d, 732.1);
        Assert.Equal([2,1,0], doc.Blocks.Select(b => b.ImageClips.Count));
        var inner = doc.Blocks[0].ImageClips[1];
        Assert.True(inner.EvenOdd);
        Assert.True(inner.Segments.Count > 5);
        Assert.Equal((70d,792d,0d,792d), inner.Segments[^1]);
        var copy = DocumentConverter.Convert(Encoding.UTF8.GetBytes(doc.ToJson(true)), "clips.json");
        Assert.Equal(shape.Path.Segments, copy.Pages[0].Shapes[0].Path!.Segments);
        Assert.Equal(inner.Segments, copy.Blocks[0].ImageClips[1].Segments);
        Assert.True(copy.Blocks[0].ImageClips[1].EvenOdd);
        Assert.Equal((1d,0d,0d,1d,0d,791d),copy.Blocks[0].ImageTransform!.Value);
        Assert.Equal(doc.Blocks.Select(b => b.ImageTransform),copy.Blocks.Select(b => b.ImageTransform));
    }

    [Fact]
    public void Pdf_alignment_with_numeric_column_becomes_table()
    {
        var doc = DocumentConverter.Convert(Pdf("", """
            BT /F1 12 Tf 1 0 0 1 40 600 Tm (Name) Tj 1 0 0 1 230 600 Tm (Count) Tj
            1 0 0 1 40 578 Tm (Blue) Tj 1 0 0 1 230 578 Tm (120) Tj
            1 0 0 1 40 556 Tm (Red) Tj 1 0 0 1 230 556 Tm (90) Tj
            1 0 0 1 40 534 Tm (Green) Tj 1 0 0 1 230 534 Tm (60) Tj ET
            """, ""), "table.pdf");
        Assert.Equal(["Blue", "120"], Assert.Single(doc.Blocks).Rows[1]);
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
    public void Pdf_allows_zero_padding_only_inside_a_declared_single_byte_range()
    {
        const string prefix = "1 begincodespacerange <20> <ff> endcodespacerange 1 beginbfrange <ae> ";
        static DoclingDocument Read(string map) => DocumentConverter.Convert(
            Pdf("", "BT /F1 12 Tf <aeafff> Tj ET", "", map), "range.pdf");
        Assert.Equal("®¯ÿ", Read(prefix+"<00ff> <00ae> endbfrange").ToMarkdown());
        Assert.Throws<InvalidDataException>(()=>Read(prefix+"<01ff> <00ae> endbfrange"));
        Assert.Throws<InvalidDataException>(()=>Read(prefix.Replace("<ff>","<fe>")+"<00ff> <00ae> endbfrange"));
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
    public void Pdf_positions_text_and_images_relative_to_the_visible_crop()
    {
        const string content = "q 20 0 0 10 70 170 cm /Im0 Do Q BT 1 0 0 1 90 125 Tm (Inside) Tj ET";
        string file = $"""
            %PDF-1.4
            1 0 obj << /Type /Catalog /Pages 2 0 R >> endobj
            2 0 obj << /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [10 20 410 320] /CropBox [50 60 350 260] >> endobj
            3 0 obj << /Type /Page /Contents 4 0 R /Resources << /XObject << /Im0 5 0 R >> >> >> endobj
            4 0 obj << /Length {content.Length} >> stream
            {content}
            endstream endobj
            5 0 obj << /Subtype /Image /ColorSpace /DeviceGray /Width 2 /Height 1 /BitsPerComponent 8 /Length 2 >> stream
            AB
            endstream endobj
            trailer << /Root 1 0 R >>
            %%EOF
            """;
        var doc = DocumentConverter.Convert(Encoding.Latin1.GetBytes(file), "crop.pdf");
        Assert.Equal(new DocumentPage(1, 300, 200), Assert.Single(doc.Pages));
        Assert.Equal(new DocumentBox(20, 80, 40, 90), doc.Blocks[0].Box);
        Assert.Equal(40, Assert.Single(doc.Blocks[1].Words).Box.Left);
        Assert.Equal(124.8, doc.Blocks[1].Box!.Top, 2);

        var clipped = DocumentConverter.Convert(Encoding.Latin1.GetBytes(file.Replace("[50 60 350 260]", "[450 360 0 0]")), "media.pdf");
        Assert.Equal(new DocumentPage(1, 400, 300), Assert.Single(clipped.Pages));
        Assert.Equal(new DocumentBox(60, 140, 80, 150), clipped.Blocks[0].Box);
    }

    [Fact]
    public void Vector_only_pdf_preserves_drawings_without_synthetic_text_or_chunks()
    {
        var doc = DocumentConverter.Convert(Pdf("", "0 1 0 rg 10 20 30 40 re f", ""), "plot.pdf");
        foreach (var value in new[] { doc, DocumentConverter.Convert(Encoding.UTF8.GetBytes(doc.ToJson(true)), "plot.json") })
        {
            Assert.Empty(value.Blocks);
            Assert.Empty(value.Chunk());
            Assert.Empty(value.ToMarkdown());
            Assert.Equal(0x00ff00, Assert.Single(value.Pages[0].Shapes).Rgb);
        }
    }

    [Fact]
    public void Icc_linear_rgb_transforms_text_paths_and_predicted_pixels_and_restores_the_color_space()
    {
        var profile = LinearProfile();
        const string page = """
            /Linear cs .5 .5 .5 scn BT /F1 10 Tf 10 40 Td (Linear) Tj ET
            q 1 0 0 rg 0 0 5 5 re f Q
            .5 0 0 sc 5 0 5 5 re f
            /Linear CS 0 .5 0 SCN 0 20 m 10 20 l S
            BI /W 2 /H 2 /CS /Linear /BPC 8 /DP << /Predictor 15 /Colors 3 /Columns 2 >> /F /AHx ID
            0180000080800002000000000000> EI
            """;
        var doc = Convert(profile);
        Assert.Equal(0xbcbcbc, doc.Blocks.SelectMany(b => b.Words).Single().Style!.Rgb);
        Assert.Equal([0xff0000,0xbc0000,0x00bc00], doc.Pages[0].Shapes.Select(s => s.Rgb));
        var png = Assert.Single(doc.Images).Bytes.ToArray();
        using var decoded = new ZLibStream(new MemoryStream(png, 41, BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(33))), CompressionMode.Decompress);
        using var output = new MemoryStream();
        decoded.CopyTo(output);
        Assert.Equal(new byte[] { 0,188,0,0,0,188,0, 0,188,0,0,0,188,0 }, output.ToArray());

        // A corrupt tag offset must fall back to DeviceRGB and keep the text.
        profile[136] = 0xff;
        var fallback = Convert(profile);
        Assert.Equal("Linear", fallback.Blocks.Single(b => b.Words.Count > 0).Text);
        Assert.Equal(0x800000, fallback.Pages[0].Shapes[1].Rgb);

        static DoclingDocument Convert(byte[] bytes) => DocumentConverter.Convert(Pdf("", page, "",
            resources: "/ColorSpace << /Linear [/ICCBased 10 0 R] >>",
            extraObjects: [$"<< /N 3 /Alternate /DeviceRGB /Length {bytes.Length} >>\nstream\n{Encoding.Latin1.GetString(bytes)}\nendstream"]), "linear.pdf");
    }

    private static byte[] LinearProfile()
    {
        var data = new byte[276];
        void Write(int index, int n) => BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(index), n);
        Write(0, data.Length);
        data[8] = 4;
        "RGB XYZ "u8.CopyTo(data.AsSpan(16));
        "acsp"u8.CopyTo(data.AsSpan(36));
        Write(128, 6);
        double[] xyz = [.43607,.22249,.01392, .38515,.71687,.09708, .14307,.06061,.71410];
        for (int i = 0; i < 3; i++)
        {
            int tag = 132 + i*12, offset = 204 + i*20;
            data[tag] = data[tag+36] = "rgb"u8[i];
            "XYZ"u8.CopyTo(data.AsSpan(tag+1));
            "TRC"u8.CopyTo(data.AsSpan(tag+37));
            Write(tag+4, offset); Write(tag+8, 20);
            Write(tag+40, 264); Write(tag+44, 12);
            "XYZ "u8.CopyTo(data.AsSpan(offset));
            for (int c = 0; c < 3; c++) Write(offset+8+4*c, (int)Math.Round(xyz[3*i+c]*65536));
        }
        "curv"u8.CopyTo(data.AsSpan(264));
        return data;
    }

    [Theory]
    [InlineData("curv", "0000000102000000", 137)]
    [InlineData("curv", "0000000300004000FFFF0000", 138)]
    [InlineData("para", "0000000000020000", 137)]
    [InlineData("para", "0004000000020000000100000000000000010000000000000000000000000000", 137)]
    public void Icc_gray_curves_apply_to_named_and_inline_colors(string type, string curve, int expected)
    {
        var data = new byte[152 + curve.Length/2];
        void Write(int index, int n) => BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(index), n);
        Write(0, data.Length);
        data[8] = 4;
        "GRAYXYZ "u8.CopyTo(data.AsSpan(16));
        "acsp"u8.CopyTo(data.AsSpan(36));
        Write(128, 1);
        "kTRC"u8.CopyTo(data.AsSpan(132));
        Write(136, 144); Write(140, data.Length-144);
        Encoding.ASCII.GetBytes(type).CopyTo(data, 144);
        Convert.FromHexString(curve).CopyTo(data, 152);
        var doc = DocumentConverter.Convert(Pdf("", "/Tone cs .50196078 sc 0 0 5 5 re f BI /W 1 /H 1 /CS /Tone /BPC 8 ID \u0080 EI", "",
            resources: "/ColorSpace << /Tone [/ICCBased 10 0 R] >>",
            extraObjects: [$"<< /N 1 /Length {data.Length} >>\nstream\n{Encoding.Latin1.GetString(data)}\nendstream"]), "gray.pdf");
        Assert.Equal(0x010101 * expected, Assert.Single(doc.Pages[0].Shapes).Rgb);
        Assert.Single(doc.Images);
    }

    [Theory]
    [InlineData("0 0 0 0", 0xffffff)]
    [InlineData("0 0 0 1", 0x2c2e35)]
    [InlineData("0 0 0 .4", 0xb0b1b3)]
    [InlineData("1 0 0 0", 0x00b9f2)]
    [InlineData("0 1 0 0", 0xfb3199)]
    [InlineData("0 0 1 0", 0xffeb3d)]
    [InlineData(".7 .7 .7 .7", 0x24201f)]
    [InlineData(".4 .25 .55 .15", 0x8a9974)]
    public void Uncalibrated_print_inks_match_reference_swatches_for_text_and_paths(string ink, int reference)
    {
        var doc = DocumentConverter.Convert(Pdf("", $"{ink} k 0 0 5 5 re f BT /F1 12 Tf 10 60 Td (Text) Tj ET", ""), "ink.pdf");
        int rgb = Assert.Single(doc.Pages[0].Shapes).Rgb;
        Assert.Equal(rgb, Assert.Single(doc.Blocks[0].Words).Style!.Rgb);
        foreach (int shift in new[] { 0, 8, 16 })
            Assert.InRange(Math.Abs(((rgb >> shift) & 255) - ((reference >> shift) & 255)), 0, 4);
    }

    [Fact]
    public void Cmyk_profiles_interpolate_all_four_inks_and_decode_lab_tables()
    {
        foreach (string type in new[] { "mft1", "mft2", "mAB " })
        {
            var profile = CmykProfile(type);
            var doc = Convert(profile);
            var shapes = doc.Pages[0].Shapes;
            Assert.Equal(0xffffff,shapes[0].Rgb);
            Assert.Equal(0,shapes[1].Rgb);
            Assert.Equal(0x767676,shapes[2].Rgb);
            Assert.Equal(0,shapes[3].Rgb);
            Assert.Equal(0,shapes[4].Rgb);
            Assert.Equal(0,shapes[5].Rgb);
            Assert.Equal(0,shapes[6].Rgb);
            var png = Assert.Single(doc.Images).Bytes.ToArray();
            using var z = new ZLibStream(new MemoryStream(png,41,BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(33))),CompressionMode.Decompress);
            Assert.Equal(0,z.ReadByte());
            Assert.Equal(118,z.ReadByte());
            Assert.Equal(118,z.ReadByte());
            Assert.Equal(118,z.ReadByte());
            if (type == "mAB ") profile[144+24] = 127;
            else profile[154] = 255;
            Assert.Equal(0x00bbf4,Convert(profile).Pages[0].Shapes[1].Rgb);
        }

        static DoclingDocument Convert(byte[] data) => DocumentConverter.Convert(Pdf("", """
            /Press cs 0 0 0 0 sc 0 0 1 1 re f
            1 0 0 0 sc 1 0 1 1 re f
            0 .5 0 0 sc 2 0 1 1 re f
            0 0 1 0 sc 3 0 1 1 re f
            0 0 0 1 sc 4 0 1 1 re f
            1 0 0 0 k 5 0 1 1 re f
            0 1 0 0 K 6 0 m 6 1 l S
            BI /W 1 /H 1 /CS /Press /BPC 8 /F /AHx ID 00008000> EI
            """, "", resources: "/ColorSpace << /Press [/ICCBased 10 0 R] /DefaultCMYK [/ICCBased 10 0 R] >>",
            extraObjects: [$"<< /N 4 /Length {data.Length} >>\nstream\n{Encoding.Latin1.GetString(data)}\nendstream"]), "press.pdf");
    }

    [Fact]
    public void Pdf_rendering_intents_change_existing_colors_and_cache_each_image_variant()
    {
        // The same ink sample is white for perceptual, black for saturation
        // and mid-gray for relative. Absolute uses a darker media white.
        byte[] source = CmykProfile("mft2");
        int size = source.Length-144;
        var data = new byte[200+size*3];
        source.AsSpan(0,132).CopyTo(data);
        void Write(int pos, int n) => BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(pos),n);
        Write(0,data.Length);
        Write(128,4);
        for (int i = 0; i < 3; i++)
        {
            int tag = 132+12*i, at = 200+size*i;
            "A2B0"u8.CopyTo(data.AsSpan(tag));
            data[tag+3] += (byte)i;
            Write(tag+4,at);
            Write(tag+8,size);
            source.AsSpan(144).CopyTo(data.AsSpan(at));
            data[at+68] = i switch { 0 => 255, 1 => 127, _ => 0 };
        }
        "wtpt"u8.CopyTo(data.AsSpan(168));
        Write(172,180); Write(176,20);
        "XYZ "u8.CopyTo(data.AsSpan(180));
        Write(188,31595); Write(192,32768); Write(196,27030);
        const string page = """
            0 0 0 0 k 0 0 0 0 K 0 0 1 1 re f /Pic Do
            q /Perceptual ri 1 0 1 1 re f /Pic Do 2 0 m 2 1 l S
            /Sat gs 3 0 1 1 re f /Pic Do Q
            4 0 1 1 re f /Pic Do
            /AbsoluteColorimetric ri 5 0 1 1 re f
            /RelativeColorimetric ri 6 0 1 1 re f
            BI /W 1 /H 1 /CS /CMYK /Intent /Saturation /BPC 8 /F /AHx ID 00000000> EI
            """;
        var doc = ConvertPage();
        Assert.Equal([0x767676,0xffffff,0xffffff,0,0x767676,0x555555,0x767676],
            doc.Pages[0].Shapes.Select(s => s.Rgb));
        Assert.Equal([118,255,0,0],doc.Images.Select(FirstSample));
        Assert.Equal([118,0],ConvertPage("/Intent /RelativeColorimetric").Images.Select(FirstSample));
        // A broken relative tag should leave the perceptual and saturation tables usable.
        data[148] = 127;
        Assert.Equal([255,255,0,0],ConvertPage().Images.Select(FirstSample));

        DoclingDocument ConvertPage(string intent = "") => DocumentConverter.Convert(Pdf("",page,"",
            resources: "/XObject << /Pic 11 0 R >> /ExtGState << /Sat << /RI /Saturation >> >>",
            catalog: "/OutputIntents [<< /S /GTS_PDFX /DestOutputProfile 10 0 R >>]",
            extraObjects: [$"<< /N 4 /Length {data.Length} >>\nstream\n{Encoding.Latin1.GetString(data)}\nendstream",
            $"<< /Subtype /Image /ColorSpace /DeviceCMYK /BitsPerComponent 8 /Width 1 /Height 1 {intent} /Length 4 >>\nstream\n\0\0\0\0\nendstream"]), "intents.pdf");
    }

    private static int FirstSample(DocumentImage image)
    {
        var png = image.Bytes.ToArray();
        using var z = new ZLibStream(new MemoryStream(png,41,BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(33))),CompressionMode.Decompress);
        Assert.Equal(0,z.ReadByte());
        return z.ReadByte();
    }

    [Fact]
    public void Embedded_print_profile_applies_only_to_unmapped_device_ink()
    {
        var printer = CmykProfile("mft2");
        var local = CmykProfile("mft2");
        local[144+68] = 127;
        static string Profile(byte[] data) =>
            $"<< /N 4 /Length {data.Length} >>\nstream\n{Encoding.Latin1.GetString(data)}\nendstream";
        const string page = "0 0 0 0 k 0 0 1 1 re f 1 0 0 0 k 1 0 1 1 re f";
        const string catalog = "/OutputIntents [99 0 R << /S /GTS_PDFA1 /DestOutputProfile 10 0 R >>]";
        int[] Colors(string defaults, string entries) => DocumentConverter.Convert(Pdf("",page,"",resources: defaults,
            catalog: entries,extraObjects: [Profile(printer), Profile(local)]), "output.pdf")
            .Pages[0].Shapes.Select(s => s.Rgb).ToArray();
        Assert.Equal([0xffffff,0],Colors("",catalog));
        Assert.Equal([0x767676,0],Colors("/ColorSpace << /DefaultCMYK [/ICCBased 11 0 R] >>",catalog));
        Assert.Equal([0xffffff,0x00bbf4],Colors("",catalog.Replace("/GTS_PDFA1","/Other")));
    }

    [Fact]
    public void Default_device_profiles_apply_to_operators_and_images_but_leave_mask_alpha_unchanged()
    {
        var rgb = LinearProfile();
        var gray = new byte[156];
        rgb.AsSpan(0,132).CopyTo(gray);
        BinaryPrimitives.WriteInt32BigEndian(gray,gray.Length);
        "GRAY"u8.CopyTo(gray.AsSpan(16));
        gray[131] = 1;
        "kTRC"u8.CopyTo(gray.AsSpan(132));
        gray[139] = 144;
        gray[143] = 12;
        "curv"u8.CopyTo(gray.AsSpan(144));
        static string Profile(int n, byte[] bytes) =>
            $"<< /N {n} /Length {bytes.Length} >>\nstream\n{Encoding.Latin1.GetString(bytes)}\nendstream";
        var doc = DocumentConverter.Convert(Pdf("", """
            .5 0 0 rg 0 0 1 1 re f .5 G 1 0 m 1 1 l S
            BI /W 1 /H 1 /CS /G /BPC 8 /F /AHx ID 80> EI
            BI /W 1 /H 1 /CS /RGB /BPC 8 /F /AHx ID 800000> EI
            /Gray Do
            """, "", resources: "/ColorSpace << /DefaultRGB [/ICCBased 10 0 R] /DefaultGray [/ICCBased 11 0 R] >> /XObject << /Gray 12 0 R >>",
            extraObjects: [Profile(3,rgb),Profile(1,gray),
                "<< /Subtype /Image /ColorSpace /DeviceGray /Width 1 /Height 1 /BitsPerComponent 8 /SMask 13 0 R /Length 1 >>\nstream\n\u0080\nendstream",
                "<< /Subtype /Image /ColorSpace /DeviceGray /Width 1 /Height 1 /BitsPerComponent 8 /Length 1 >>\nstream\n\u0080\nendstream"]), "defaults.pdf");
        Assert.Equal([0xbc0000,0xbcbcbc],doc.Pages[0].Shapes.Select(s => s.Rgb));
        Assert.Equal([188,188,188],doc.Images.Select(FirstSample));
        Assert.Equal(128,FirstSample(doc.Images[2].SoftMask!));
    }

    // A neutral printer with white at zero ink and black at every other corner.
    private static byte[] CmykProfile(string type)
    {
        bool modern = type == "mAB ", wide = type == "mft2";
        int size = modern ? 32+4*12+20+48+3*12 : wide ? 52+16+96+12 : 48+4*256+48+3*256;
        var data = new byte[144+size];
        void Write(int index, int n) => BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(index), n);
        Write(0,data.Length);
        data[8] = (byte)(modern ? 4 : 2);
        "prtrCMYKLab "u8.CopyTo(data.AsSpan(12));
        "acsp"u8.CopyTo(data.AsSpan(36));
        Write(128,1);
        "A2B0"u8.CopyTo(data.AsSpan(132));
        Write(136,144); Write(140,size);
        Encoding.ASCII.GetBytes(type).CopyTo(data,144);
        data[152] = 4;
        data[153] = 3;
        int grid;
        if (modern)
        {
            Write(156,148); Write(168,80); Write(172,32);
            for (int i = 0; i < 4; i++) "curv"u8.CopyTo(data.AsSpan(176+i*12));
            data.AsSpan(224,4).Fill(2);
            data[240] = 1;
            grid = 244;
            for (int i = 0; i < 3; i++) "curv"u8.CopyTo(data.AsSpan(292+i*12));
        }
        else
        {
            data[154] = 2;
            Write(156,65536); Write(172,65536); Write(188,65536);
            if (wide) Write(192,0x00020002);
            int start = wide ? 196 : 192;
            grid = start + (wide ? 16 : 1024);
            for (int i = 0; i < 7; i++)
            {
                int at = start+i*(wide ? 4 : 256)+(i >= 4 ? (wide ? 96 : 48) : 0);
                if (wide) Write(at,65535);
                else for (int j = 0; j < 256; j++) data[at+j] = (byte)j;
            }
        }
        data[grid] = 255;
        for (int i = 0; i < 16; i++)
        {
            int at = grid + i*(wide ? 6 : 3);
            data[at+(wide ? 2 : 1)] = data[at+(wide ? 4 : 2)] = 128;
        }
        return data;
    }

    [Fact]
    public void Pdf_indexed_cmyk_image_uses_an_indirect_palette()
    {
        const string file = """
            %PDF-1.4
            1 0 obj << /Type /Catalog /Pages 2 0 R >> endobj
            2 0 obj << /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 80 80] >> endobj
            3 0 obj << /Type /Page /Contents 4 0 R /Resources << /XObject << /Im0 5 0 R >> >> >> endobj
            4 0 obj << /Length 7 >> stream
            /Im0 Do
            endstream endobj
            5 0 obj << /Subtype /Image /ColorSpace 6 0 R /Width 2 /Height 1 /BitsPerComponent 8 /Decode [0.0 255.0] /Length 2 >> stream
            AB
            endstream endobj
            6 0 obj [/Indexed /DeviceCMYK 1 7 0 R] endobj
            7 0 obj << /Length 8 >> stream
            CMYKCMYK
            endstream endobj
            trailer << /Root 1 0 R >>
            %%EOF
            """;
        var bytes = Encoding.Latin1.GetBytes(file.Replace("CMYKCMYK", "\0\xff\xff\0\0\0\0\xff").Replace("AB", "\0\x01"));
        var doc = DocumentConverter.Convert(bytes, "indexed.pdf");
        var png = Assert.Single(doc.Images).Bytes.Span;
        Assert.Equal(3, png[25]);
        Assert.True(png.Slice(37, 4).SequenceEqual("PLTE"u8));
        Assert.Equal(new byte[] { 255, 46, 23, 44, 47, 53 }, png.Slice(41, 6).ToArray());
    }

    [Fact]
    public void Pdf_linearized_page_index_points_forward_to_the_main_xref()
    {
        var file = LinearizedPdf();
        var doc = DocumentConverter.Convert(file, "web.pdf");
        Assert.Single(doc.Pages);
        Assert.Equal("Fast web view", doc.ToMarkdown());
        Assert.Equal("Fast web view", Assert.Single(doc.Chunk()).Text);
        Assert.Throws<InvalidDataException>(() => DocumentConverter.Convert(LinearizedPdf(1), "wrong-offset.pdf"));
        Assert.Throws<NotSupportedException>(() => DocumentConverter.Convert([.. file, .. "xref\ntrailer\n<< /Prev 1 >>\nstartxref\n2\n%%EOF\n"u8], "broken-update.pdf"));
    }

    // Both xref sections belong to one revision. The catalog is only in the first
    // trailer and the page tree is indexed by the second section.
    private static byte[] LinearizedPdf(int offsetError = 0)
    {
        const string header = "%PDF-1.4\r\n";
        const string instructions = "BT (Fast web view) Tj ET";
        string[] parts = [
            "2 0 obj\r<< /Linearized 1 /L LLLLLLLLLL /O 4 /N 1 /T TTTTTTTTTT >>\rendobj\r",
            "3 0 obj\r<< /Type /Catalog /Pages 1 0 R >>\rendobj\r",
            "4 0 obj\r<< /Type /Page /Parent 1 0 R /Contents 5 0 R >>\rendobj\r",
            $"5 0 obj\r<< /Length {instructions.Length} >>\rstream\r{instructions}\rendstream\rendobj\r",
            "1 0 obj\r<< /Type /Pages /Kids [4 0 R] /Count 1 >>\rendobj\r"
        ];
        int front = header.Length + parts[0].Length;
        string Index(int pos) => $"xref\r\n2 4\r\n{header.Length:D10} 00000 n\r\n{pos:D10} 00000 n\r\n{pos + parts[1].Length:D10} 00000 n\r\n{pos + parts[1].Length + parts[2].Length:D10} 00000 n\r\ntrailer\r<< /Size 6 /Root 3 0 R /Prev PPPPPPPPPP >>\rstartxref\r0\r%%EOF\r";
        var pdf = header + parts[0] + Index(front + Index(0).Length) + string.Concat(parts.Skip(1));
        int main = pdf.Length;
        pdf += $"xref\r\n0 2\r\n0000000000 65535 f\r\n{main - parts[4].Length:D10} 00000 n\r\ntrailer\r<< /Size 2 >>\rstartxref\r{front}\r%%EOF\r";
        return Encoding.Latin1.GetBytes(pdf.Replace("LLLLLLLLLL", $"{pdf.Length:D10}")
            .Replace("TTTTTTTTTT", $"{main + 10:D10}").Replace("PPPPPPPPPP", $"{main + offsetError:D10}"));
    }

    [Fact]
    public void Pdf_rejects_broken_revisions_instead_of_returning_obsolete_text()
    {
        byte[] revised = [.. Pdf("BT (old) Tj ET", "", ""), .. "xref\ntrailer\n<< /Prev 1 >>\nstartxref\n2\n%%EOF\n"u8];
        Assert.Throws<NotSupportedException>(() => DocumentConverter.Convert(revised, "update.pdf"));
    }

    [Fact]
    public void Repeated_page_margins_are_excluded_from_hybrid_chunks()
    {
        string Page(string item) => $"BT /F1 10 Tf 1 0 0 1 30 775 Tm (Report) Tj 1 0 0 1 30 400 Tm ({item}) Tj 1 0 0 1 30 15 Tm (Private) Tj ET";
        var doc = DocumentConverter.Convert(Pdf(Page("Two"), Page("One"), ""), "margins.pdf");
        Assert.Equal(2, doc.Blocks.Count(b => b.Kind == BlockKind.Header));
        Assert.Equal(2, doc.Blocks.Count(b => b.Kind == BlockKind.Footer));
        Assert.Equal(["One", "Two"], doc.Chunk(new ChunkOptions()).Select(c => c.Text));
    }

    [Fact]
    public void Pdf_bookmarks_resolve_local_destinations_in_physical_page_order()
    {
        const string page = "BT (Contents) Tj ET";
        string file = $"""
            %PDF-1.6
            1 0 obj << /Type /Catalog /Pages 2 0 R /Outlines << /First 6 0 R >>
                /Dests << /Summary [4 0 R /FitH 200] >>
                /Names << /Dests << /Kids [10 0 R] >> >> >> endobj
            2 0 obj << /Type /Pages /Kids [4 0 R 3 0 R] /Count 2 /MediaBox [0 0 300 400] >> endobj
            3 0 obj << /Type /Page /CropBox [10 20 280 350] >> endobj
            4 0 obj << /Type /Page /Contents 5 0 R >> endobj
            5 0 obj << /Length {page.Length} >> stream
            {page}
            endstream endobj
            6 0 obj << /Title <FEFF00CD006E0064006900630065> /Dest /Summary /First 7 0 R /Next 8 0 R >> endobj
            7 0 obj << /Title (Part A) /A << /S /GoTo /D (chapter) >> >> endobj
            8 0 obj << /Title (End) /Dest [3 0 R /Fit] /Next 9 0 R >> endobj
            9 0 obj << /Title (External) /A << /S /GoToR /D [4 0 R /Fit] >> /Next 11 0 R >> endobj
            10 0 obj << /Names [(chapter) << /D [3 0 R /XYZ 60 290 null] >>] /Kids [10 0 R] >> endobj
            11 0 obj << /Title (Missing) /Dest 99 0 R /Next 6 0 R >> endobj
            trailer << /Root 1 0 R >>
            %%EOF
            """;
        var doc = DocumentConverter.Convert(Encoding.Latin1.GetBytes(file), "outline.pdf");
        Assert.Equal("Índice", doc.Metadata["bookmark.1"]);
        Assert.Equal([
            new DocumentBookmark("Índice", 1, 1, null, 200),
            new DocumentBookmark("Part A", 2, 2, 50, 60),
            new DocumentBookmark("End", 1, 2),
            new DocumentBookmark("External", 1, null),
            new DocumentBookmark("Missing", 1, null)
        ], doc.Bookmarks);
        var restored = DocumentConverter.Convert(Encoding.UTF8.GetBytes(doc.ToJson(true)), "outline.json");
        Assert.Equal(doc.Bookmarks, restored.Bookmarks);
        Assert.Empty(DocumentConverter.Convert(Encoding.UTF8.GetBytes(doc.ToJson()), "plain.json").Bookmarks);
    }

    [Fact]
    public void Form_coordinates_bookmarks_and_gray_images_survive_extraction()
    {
        const string page = "q 10 0 0 20 40 80 cm /Img Do Q /Form Do";
        const string form = "BT 1 0 0 1 10 60 Tm (Inside) Tj ET";
        string file = $"""
            %PDF-1.6
            1 0 obj << /Type /Catalog /Pages 2 0 R /Outlines << /First << /Title (Index) >> >> >> endobj
            2 0 obj << /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 250 200] >> endobj
            3 0 obj << /Type /Page /Contents 4 0 R /Resources << /XObject << /Img 5 0 R /Form 6 0 R >> >> >> endobj
            4 0 obj << /Length {page.Length} >> stream
            {page}
            endstream endobj
            5 0 obj << /Subtype /Image /ColorSpace /DeviceGray /Width 2 /Height 1 /BitsPerComponent 8 /Length 2 >> stream
            AB
            endstream endobj
            6 0 obj << /Subtype /Form /Matrix [1 0 0 1 12 0] /Length {form.Length} >> stream
            {form}
            endstream endobj
            trailer << /Root 1 0 R >>
            %%EOF
            """;
        var doc = DocumentConverter.Convert(Encoding.Latin1.GetBytes(file), "forms.pdf");
        Assert.Equal("Index", doc.Metadata["bookmark.1"]);
        Assert.Equal(new DocumentBookmark("Index", 1, null), Assert.Single(doc.Bookmarks));
        Assert.Equal("image/png", Assert.Single(doc.Images).MediaType);
        Assert.Equal(new DocumentBox(40, 100, 50, 120), doc.Blocks[0].Box);
        Assert.Equal("Inside", doc.Blocks[1].Text);
        Assert.Equal(22, doc.Blocks[1].Box!.Left);
        using var pixels = new MemoryStream(doc.Images[0].Bytes.ToArray(), 41, doc.Images[0].Bytes.Length - 57);
        using var decoder = new ZLibStream(pixels, CompressionMode.Decompress);
        byte[] values = new byte[3];
        decoder.ReadExactly(values);
        Assert.Equal(new byte[] { 0, 65, 66 }, values);
        var restored = DocumentConverter.Convert(Encoding.UTF8.GetBytes(doc.ToJson(true)), "copy.json");
        Assert.Equal(doc.Name, restored.Name);
        Assert.Equal(doc.Metadata, restored.Metadata);
        Assert.Equal(doc.ToMarkdown(true), restored.ToMarkdown(true));
        Assert.Equal(doc.Blocks[1].Words, restored.Blocks[1].Words);
    }

    [Fact]
    public void Pdf_uses_the_latest_indexed_revision()
    {
        string original = Encoding.Latin1.GetString(Pdf("BT (old) Tj ET", "", ""));
        var previous = original.Split("startxref\n")[1].Split('\n')[0];
        const string latest = "BT (new) Tj ET";
        string replacement = $"5 0 obj\n<< /Length {latest.Length} >>\nstream\n{latest}\nendstream\nendobj\n";
        string update = $"xref\n5 1\n{original.Length:D10} 00000 n \ntrailer\n<< /Size 10 /Root 1 0 R /Prev {previous} >>\nstartxref\n{original.Length + replacement.Length}\n%%EOF\n";
        var doc = DocumentConverter.Convert(Encoding.Latin1.GetBytes(original + replacement + update), "latest.pdf");
        Assert.Equal("new", doc.ToMarkdown());
        Assert.Equal(1,doc.PdfUpdateCount);
        int offset = original.Length + replacement.Length;
        byte[] entries = [1,0,0,0,0,0,1,0,0,0,0,0];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(entries.AsSpan(1), original.Length);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(entries.AsSpan(7), offset);
        byte[] Updated() => Encoding.Latin1.GetBytes(original + replacement +
            $"10 0 obj\n<< /Type /XRef /Size 11 /Index [5 1 10 1] /W [1 4 1] /Length 12 /Prev {previous} >>\nstream\n" +
            Encoding.Latin1.GetString(entries) + $"\nendstream\nendobj\nstartxref\n{offset}\n%%EOF\n");
        Assert.Equal("new", DocumentConverter.Convert(Updated(), "stream.pdf").ToMarkdown());
        byte[] predicted = [2,..entries[..6],2,..entries[6..]];
        for (int i = 0; i < 6; i++) predicted[i+8] -= entries[i];
        using var buffer = new MemoryStream();
        using (var z = new ZLibStream(buffer,CompressionLevel.Optimal,true)) z.Write(predicted);
        var revision = Encoding.Latin1.GetBytes(original+replacement+
            $"10 0 obj\n<< /Type /XRef /Size 11 /Index [5 1 10 1] /W [1 4 1] /Length {buffer.Length} /Prev {previous} "+
            "/Filter /FlateDecode /DecodeParms << /Predictor 12 /Columns 6 >> >>\nstream\n"+
            Encoding.Latin1.GetString(buffer.ToArray())+$"\nendstream\nendobj\nstartxref\n{offset}\n%%EOF\n");
        Assert.Equal("new",DocumentConverter.Convert(revision,"predicted.pdf").ToMarkdown());
        string hex = Convert.ToHexString(buffer.ToArray())+">";
        var chained = Encoding.Latin1.GetBytes(original+replacement+
            $"10 0 obj\n<< /Type /XRef /Size 11 /Index [5 1 10 1] /W [1 4 1] /Length {hex.Length} /Prev {previous} "+
            "/Filter [/ASCIIHexDecode /FlateDecode] /DecodeParms [null << /Predictor 12 /Columns 6 >>] >>\nstream\n"+
            hex+$"\nendstream\nendobj\nstartxref\n{offset}\n%%EOF\n");
        Assert.Equal("new",DocumentConverter.Convert(chained,"predicted-chain.pdf").ToMarkdown());
        entries[0] = 2;
        Assert.Throws<NotSupportedException>(() => DocumentConverter.Convert(Updated(), "invalid.pdf"));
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

    [Fact]
    public void Embedded_glyphs_follow_the_pdf_transform_kerning_and_color_before_ligature_expansion()
    {
        const string font = """
            << /Subtype /Type0 /Encoding /Identity-H /ToUnicode 9 0 R /DescendantFonts [
                << /Subtype /CIDFontType2 /CIDToGIDMap /Identity /DW 500 /FontDescriptor << /FontFile2 10 0 R >> >> ] >>
            """;
        const string map = "2 beginbfchar <0001> <0041> <0002> <FB01> endbfchar";
        var doc = DocumentConverter.Convert(Pdf("", """
            1 0 0 rg BT /F1 20 Tf 50 Tz 2 Ts 10 692 Td [<0001> -100 <0002>] TJ ET
            """, "", map, font, TestFont()), "outline.pdf");
        var word = Assert.Single(Assert.Single(doc.Blocks).Words);
        Assert.Equal("Afi", word.Text);
        Assert.Equal(2, word.Glyphs.Count);
        var first = word.Glyphs[0];
        Assert.Equal(0xff0000, first.Rgb);
        Assert.Equal(3, first.PointCount);
        Assert.Equal((10d, 98d, true, false), first.GetPoint(0));
        Assert.Equal((12.5, 88d, false, false), first.GetPoint(1));
        Assert.Equal((15d, 98d, true, true), first.GetPoint(2));
        // The compound glyph adds a 100-unit translation after the 6pt PDF advance.
        Assert.Equal((17d, 98d, true, false), word.Glyphs[1].GetPoint(0));
        Assert.Empty(doc.WithText(0, "edit").Blocks[0].Words);
    }

    [Fact]
    public void Text_modes_clip_only_after_the_text_object_and_keep_stroke_paint_separate()
    {
        const string font = """
            << /Subtype /Type0 /Encoding /Identity-H /ToUnicode 9 0 R /DescendantFonts [
                << /Subtype /CIDFontType2 /DW 500 /FontDescriptor << /FontFile2 10 0 R >> >> ] >>
            """;
        var doc = DocumentConverter.Convert(Pdf("", """
            q 0 0 100 750 re W n
            /Paint gs 1 0 0 rg 0 0 1 RG 2 w
            BT /F1 20 Tf 6 Tr 10 692 Td <0001> Tj 20 0 Td 7 Tr <0001> Tj ET
            0 0 100 750 re f Q 10 10 10 10 re f
            """, "", "1 beginbfchar <0001> <0041> endbfchar", font, TestFont(),
            resources: "/ExtGState << /Paint << /ca .25 /CA .5 >> >>"), "lettering.pdf");
        foreach (var value in new[] { doc, DocumentConverter.Convert(Encoding.UTF8.GetBytes(doc.ToJson(true)), "lettering.json") })
        {
            var words = value.Blocks.SelectMany(b => b.Words).OrderBy(w => w.Box.Left).ToArray();
            Assert.Equal(2, words.Length);
            Assert.Equal(6, words[0].RenderingMode);
            Assert.Equal(0xff0000, words[0].Style!.Rgb);
            Assert.Equal((0x0000ff,2d,.5), words[0].Stroke!.Value);
            Assert.Equal(.25, words[0].Paint!.Value.Opacity);
            Assert.Equal(1, words[0].Paint!.Value.Clip);
            Assert.Equal(7, words[1].RenderingMode);
            Assert.Equal(0, words[1].Paint!.Value.Opacity);
            Assert.Equal("A", words[1].Text);
            var page = value.Pages[0];
            Assert.Equal(2,page.Clips.Count);
            Assert.Equal(1,page.Clips[1].Parent);
            var path = page.Clips[1].Path;
            Assert.False(path.EvenOdd);
            Assert.Contains(path.Segments, edge => edge.X1 == 10 && edge.Y1 == 100);
            Assert.Contains(path.Segments, edge => edge.X1 == 30 && edge.Y1 == 100);
            Assert.Equal(2,page.Shapes[0].Paint!.Value.Clip);
            Assert.Equal(0,page.Shapes[1].Paint!.Value.Clip);
        }
    }

    [Fact]
    public void Type1C_curves_and_global_subroutines_are_bounded_and_keep_text_on_failure()
    {
        const string font = """
            << /Subtype /Type1 /BaseFont /Example /Encoding /WinAnsiEncoding /FirstChar 65 /Widths [600]
               /FontDescriptor << /FontFile3 10 0 R >> >>
            """;
        // A two-glyph font. Glyph A calls global subroutine zero for the curved side.
        byte[] Cff(byte[] sub) => [
            1,0,4,4, 0,1,1,1,2,65, 0,1,1,1,5,(byte)(139+26+sub.Length),15,(byte)(139+29+sub.Length),17, 0,0,
            0,1,1,1,(byte)(sub.Length+1), .. sub, 0,0,34,
            0,2,1,1,2,8, 14, 139,139,21,32,29,14
        ];
        DocumentWord Read(byte[] program) => DocumentConverter.Convert(Pdf("", "BT /F1 20 Tf 10 692 Td (A) Tj ET", "",
            font:font, fontFile:program), "compact.pdf").Blocks[0].Words[0];
        var glyph = Assert.Single(Read(Cff([139,248,136,248,136,139,139,252,136,8,11])).Glyphs);
        Assert.True(glyph.PointCount >= 5);
        Assert.Equal((10d,100d,true,false), glyph.GetPoint(0));
        Assert.Equal((20d,100d,true,true), glyph.GetPoint(glyph.PointCount-1));
        Assert.Contains(Enumerable.Range(0,glyph.PointCount), i => !glyph.GetPoint(i).OnCurve);
        foreach (var invalid in new[] { Cff([32,29,11]), Cff([12,99,11]), Cff([11])[..16] })
        {
            var word = Read(invalid);
            Assert.Equal("A", word.Text);
            Assert.Empty(word.Glyphs);
        }
    }

    [Fact]
    public void Cid_cff_uses_the_charset_and_selected_font_dictionary_for_local_subroutines()
    {
        const string font = """
            << /Subtype /Type0 /Encoding /Identity-H /ToUnicode 9 0 R /DescendantFonts [
                << /Subtype /CIDFontType0 /DW 500 /FontDescriptor << /FontFile3 10 0 R >> >> ] >>
            """;
        // CID 42 maps to GID 1. FDSelect format 3 chooses the private DICT at byte 66.
        byte[] cff = [
            1,0,4,4, 0,1,1,1,2,65, 0,1,1,1,16, 139,139,139,12,30, 173,15, 176,17, 189,12,36, 197,12,37,
            0,0,0,0, 0,0,42, 0,2,1,1,2,8,14,139,139,21,32,10,14,
            0,1,1,1,4,141,205,18, 3,0,1,0,0,0,0,2, 141,19,
            0,1,1,1,11,247,142,248,136,247,142,252,136,5,11
        ];
        DocumentWord Word() => DocumentConverter.Convert(Pdf("", "BT /F1 20 Tf 10 692 Td <002A> Tj ET", "",
            "1 beginbfchar <002A> <005A> endbfchar", font, cff), "cid-cff.pdf").Blocks[0].Words[0];
        var word = Word();
        Assert.Equal("Z", word.Text);
        var glyph = Assert.Single(word.Glyphs);
        Assert.Equal((15d,90d,true,false), glyph.GetPoint(1));
        cff[63] = 3; // no such font dictionary
        Assert.Empty(Word().Glyphs);
    }

    [Fact]
    public void OpenType_cff2_selects_the_default_variation_and_stops_at_the_charstring_boundary()
    {
        const string font = """
            << /Subtype /Type0 /Encoding /Identity-H /ToUnicode 9 0 R /DescendantFonts [
                << /Subtype /CIDFontType0 /DW 500 /FontDescriptor << /FontFile3 10 0 R >> >> ] >>
            """;
        // A single positive region has zero influence at the default instance.
        // The last drawing operator terminates implicitly. There is no endchar.
        byte[] table = [
            2,0,5,0,7, 155,17,181,12,36,191,24, 0,0,0,0,
            0,0,0,2,1,1,1,19, 139,15,139,139,21,247,142,248,136,149,159,141,16,247,142,252,136,5,
            0,0,0,1,1,1,4,139,139,18,
            0,30, 0,1,0,0,0,20,0,1,0,0,0,12, 0,0,0,0,0,1,0,0, 0,1,0,1,0,0,64,0,64,0
        ];
        DocumentWord Word()
        {
            byte[] fontData = [.. "OTTO"u8, 0,1,0,16,0,0,0,0, .. "CFF2"u8, 0,0,0,0,0,0,0,28,0,0,0,(byte)table.Length, .. table];
            return DocumentConverter.Convert(Pdf("", "BT /F1 20 Tf 10 692 Td <0001> Tj ET", "",
                "1 beginbfchar <0001> <0041> endbfchar", font, fontData), "cff2.pdf").Blocks[0].Words[0];
        }
        var glyph = Assert.Single(Word().Glyphs);
        Assert.Equal((15d,90d,true,false), glyph.GetPoint(1));
        Assert.Equal((20d,100d,true,true), glyph.GetPoint(2));
        table[24] = 140; // No second variation region list.
        Assert.Empty(Word().Glyphs);
        table[24] = 139;
        table[16] = 127; // Unreasonable INDEX count.
        Assert.Empty(Word().Glyphs);
        Assert.Equal("A", Word().Text);
    }

    [Fact]
    public void Cff2_coordinates_use_axis_defaults_ranges_and_piecewise_mapping()
    {
        byte[] cff = [
            2,0,5,0,7, 155,17,181,12,36,191,24, 0,0,0,0,
            0,0,0,2,1,1,1,19, 139,15,139,139,21,247,142,248,136,149,159,141,16,247,142,252,136,5,
            0,0,0,1,1,1,4,139,139,18,
            0,30, 0,1,0,0,0,20,0,1,0,0,0,12, 0,0,0,0,0,1,0,0, 0,1,0,1,0,0,64,0,64,0
        ];
        byte[] otf = [.. "OTTO"u8, 0,3,0,32,0,1,0,16,
            .. "CFF2"u8, 0,0,0,0, 0,0,0,124, 0,0,0,(byte)cff.Length,
            .. "avar"u8, 0,0,0,0, 0,0,0,96, 0,0,0,26,
            .. "fvar"u8, 0,0,0,0, 0,0,0,60, 0,0,0,36,
            0,1,0,0,0,16,0,2,0,1,0,20,0,0,0,8,
            .. "wght"u8, 0,100,0,0, 1,144,0,0, 3,132,0,0, 0,0,1,0,
            0,1,0,0,0,0,0,1,0,4, 192,0,192,0, 0,0,0,0, 32,0,48,0, 64,0,64,0, 0,0,
            .. cff];
        byte[] FileBytes() => Pdf("", "BT /F1 20 Tf 10 692 Td <0001> Tj ET", "", "1 beginbfchar <0001> <0041> endbfchar", """
            << /BaseFont /ABCDEF+Example /Subtype /Type0 /Encoding /Identity-H /ToUnicode 9 0 R /DescendantFonts [
                << /Subtype /CIDFontType0 /DW 500 /FontDescriptor << /FontFile3 10 0 R >> >> ] >>
            """, otf);
        var pdf = FileBytes();
        var doc = DocumentConverter.Convert(pdf, "variable.pdf");
        Assert.Equal(new DocumentFontAxis("Example","wght",100,400,900), Assert.Single(doc.FontAxes));
        var original = doc.Blocks[0].Words[0];
        Assert.Equal(15,original.Glyphs[0].GetPoint(1).X);
        DocumentWord Word(double value, string name = "Example") => DocumentConverter.ConvertPdf(pdf, "variable.pdf",
            new Dictionary<(string,string),double> { [(name,"wght")] = value }).Blocks[0].Words[0];
        var middle = Word(650); // 50% along the upper range maps to 75% in avar.
        Assert.Equal(15.15,middle.Glyphs[0].GetPoint(1).X,6);
        Assert.Equal(89.70,middle.Glyphs[0].GetPoint(1).Y,6);
        Assert.Equal(original.Text,middle.Text);
        Assert.Equal(original.Box,middle.Box);
        Assert.Equal(15.2,Word(1000).Glyphs[0].GetPoint(1).X,6);
        Assert.Equal(15,Word(0).Glyphs[0].GetPoint(1).X,6);
        Assert.Equal(15,Word(900,"Other").Glyphs[0].GetPoint(1).X,6);
        Assert.Throws<ArgumentOutOfRangeException>(() => Word(double.NaN));
        otf[68] = 127; // Invalid fvar count still leaves the default instance usable.
        var malformed = DocumentConverter.Convert(FileBytes(),"bad-axis.pdf");
        Assert.Empty(malformed.FontAxes);
        Assert.Equal(15,malformed.Blocks[0].Words[0].Glyphs[0].GetPoint(1).X);
    }

    [Fact]
    public void Invalid_or_cyclic_embedded_outlines_leave_the_text_readable()
    {
        const string font = """
            << /Subtype /Type0 /Encoding /Identity-H /ToUnicode 9 0 R /DescendantFonts [
                << /Subtype /CIDFontType2 /FontDescriptor << /FontFile2 10 0 R >> >> ] >>
            """;
        foreach (var bytes in new[] { TestFont(cycle: true), TestFont()[..60], new byte[10] })
        {
            var doc = DocumentConverter.Convert(Pdf("", "BT /F1 12 Tf 32 32 Td <0002> Tj ET", "",
                "1 beginbfchar <0002> <0042> endbfchar", font, bytes), "bad-font.pdf");
            var word = Assert.Single(Assert.Single(doc.Blocks).Words);
            Assert.Equal("B", word.Text);
            Assert.Empty(word.Glyphs);
        }
    }

    // A three-point quadratic contour, a translated component and a short loca table.
    [Fact]
    public void TrueType_variations_interpolate_omitted_points_and_translate_components()
    {
        const string font = """
            << /Subtype /Type0 /BaseFont /Example /Encoding /Identity-H /ToUnicode 9 0 R /DescendantFonts [
                << /Subtype /CIDFontType2 /DW 500 /FontDescriptor << /FontFile2 10 0 R >> >> ] >>
            """;
        byte[] gvar = [
            0,1,0,0,0,1,0,1,0,0,0,28,0,3,0,0,0,0,0,30, 0,0,0,0,0,8,0,16, 64,0,
            0,1,0,8, 0,8,32,0, 2,1,0,2, 1,0,100,129,
            0,1,0,10, 0,6,128,0,64,0, 0,40,131,0,236,131];
        byte[] Source() => Pdf("","BT /F1 100 Tf 10 692 Td <00010002> Tj ET","",
            "2 beginbfchar <0001> <0041> <0002> <0042> endbfchar",font,TestFont(gvar:gvar));
        var basis = DocumentConverter.Convert(Source(),"variable.pdf");
        var axis = Assert.Single(basis.FontAxes);
        Assert.Equal(("Example","wdth",100d), (axis.Font,axis.Tag,axis.DefaultValue));
        var settings = new Dictionary<(string,string),double> { [("Example","wdth")] = 150 };
        var adjusted = DocumentConverter.ConvertPdf(Source(),"variable.pdf",settings);
        var word = Assert.Single(adjusted.Blocks[0].Words);
        Assert.Equal(basis.Blocks[0].Words[0].Box,word.Box);
        Assert.Equal(37.5,word.Glyphs[0].GetPoint(1).X,5);
        Assert.Equal(65,word.Glyphs[0].GetPoint(2).X,5);
        Assert.Equal(72,word.Glyphs[1].GetPoint(0).X,5);
        Assert.Equal(101,word.Glyphs[1].GetPoint(0).Y,5);
        gvar[41] = 100;
        var damaged = DocumentConverter.ConvertPdf(Source(),"variable.pdf",settings);
        Assert.Equal(60,damaged.Blocks[0].Words[0].Glyphs[0].GetPoint(2).X,5);
    }

    [Theory]
    [InlineData(3,0,0xf041,6)]
    [InlineData(1,0,0x0041,0)]
    [InlineData(3,0,0xf041)]
    [InlineData(3,0,0x0041)]
    [InlineData(1,0,0x0041)]
    public void Embedded_byte_cmaps_use_pdf_code_even_when_unicode_text_differs(int platform,int encoding,int first,int format = 4)
    {
        byte[] cmap = [0,0,0,1, 0,(byte)platform,0,(byte)encoding,0,0,0,12,
            0,4,0,32,0,0,0,4,0,4,0,1,0,0,
            (byte)(first>>8),(byte)first,255,255,0,0,(byte)(first>>8),(byte)first,255,255,
            (byte)((1-first)>>8),(byte)(1-first),0,1,0,0,0,0];
        if (format == 6) cmap = [..cmap[..12],0,6,0,12,0,0,(byte)(first>>8),(byte)first,0,1,0,1];
        if (format == 0)
        {
            cmap = [..cmap[..12],0,0,1,6,0,0,..new byte[256]];
            cmap[18+first] = 1;
        }
        const string font = """
            << /Subtype /TrueType /BaseFont /ABCDEF+Test /ToUnicode 9 0 R
               /FontDescriptor << /Flags 4 /FontFile2 10 0 R >> >>
            """;
        var doc = DocumentConverter.Convert(Pdf("","BT /F1 20 Tf 10 692 Td (A) Tj ET","",
            "1 beginbfchar <41> <03A9> endbfchar",font,TestFont(cmap:cmap)),"symbol.pdf");
        var word = Assert.Single(doc.Blocks[0].Words);
        Assert.Equal("Ω",word.Text);
        Assert.Equal((15d,90d,false,false),Assert.Single(word.Glyphs).GetPoint(1));
        Assert.Equal(1,doc.RenderPage(1).OutlinedWords);
    }

    [Theory]
    [InlineData("000100010002")]
    [InlineData("00020001000200020000")]
    public void One_pdf_code_uses_one_opentype_ligature_and_retains_logical_text(string coverage)
    {
        byte[] cmap = [0,0,0,1,0,3,0,1,0,0,0,12,0,0,1,6,0,0,..new byte[256]];
        cmap[18+'f'] = cmap[18+'i'] = 2;
        var gsub = Convert.FromHexString("000100000000000a001800016c696761000800000001000000010004"+
            "0004000000010008000100120001000800010004000100020002"+coverage);
        const string font = "<< /Subtype /TrueType /BaseFont /Test /ToUnicode 9 0 R /FontDescriptor << /FontFile2 10 0 R >> >>";
        DocumentWord Word(byte[] table) => Assert.Single(DocumentConverter.Convert(Pdf("","BT /F1 20 Tf 10 692 Td (A) Tj ET","",
            "1 beginbfchar <41> <00660069> endbfchar",font,TestFont(cmap:cmap,gsub:table)),"liga.pdf").Blocks[0].Words);
        var word = Word(gsub);
        Assert.Equal("fi",word.Text);
        Assert.Equal((15d,90d,false,false),Assert.Single(word.Glyphs).GetPoint(1));
        Assert.Empty(Word(gsub[..^2]).Glyphs);
    }

    private static DocumentWord FieldWord(string value,byte[] font)
    {
        var pdf = Pdf("","","",catalog:"/AcroForm << /Fields [10 0 R] /DA (/Helv 20 Tf) >>",
            pageOne:"/Annots [10 0 R]",extraObjects:["<< /FT /Tx /T (name) /Subtype /Widget /Rect [20 20 300 60] >>"]);
        var doc = DocumentConverter.ConvertPdfWithFields(pdf,"font.pdf",new Dictionary<string,string> { ["name"]=value },
            new Dictionary<string,byte[]> { ["Helvetica"]=font });
        Assert.Equal(value,Assert.Single(doc.PdfFields).Value);
        return Assert.Single(doc.Pages[0].ArtifactWords);
    }

    [Theory]
    [InlineData("00010012000400000001000c00010002ff9c000100010001")]
    [InlineData("00020012000400000018001e00010001ff9c000100010001000100010000000100020000")]
    public void Regenerated_fields_use_true_type_advances_and_gpos_pair_kerning(string pair)
    {
        byte[] cmap = [0,0,0,1,0,3,0,1,0,0,0,12,0,0,1,6,0,0,..new byte[256]];
        cmap[18+'A'] = 1;
        cmap[18+'V'] = 2;
        var gpos = Convert.FromHexString("000100000000000a001800016b65726e0008000000010000000100040002000000010008"+pair);
        var word = FieldWord("AV",TestFont(cmap:cmap,gpos:gpos));
        Assert.Equal(2,word.Glyphs.Count);
        Assert.Equal(22,word.Box.Right-word.Box.Left,4); // 600+600-100 at 20pt
        Assert.Equal(12,word.Glyphs[1].GetPoint(0).X-word.Glyphs[0].GetPoint(0).X,4);
        var truncated = FieldWord("AV",TestFont(cmap:cmap,gpos:gpos[..^4]));
        Assert.Equal(24,truncated.Box.Right-truncated.Box.Left,4);
    }

    [Fact]
    public void Pair_positioning_reads_both_value_records_and_preserves_the_next_origin()
    {
        byte[] cmap = [0,0,0,1,0,3,0,1,0,0,0,12,0,0,1,6,0,0,..new byte[256]];
        cmap[18+'A'] = 1;
        cmap[18+'V'] = 2;
        var gpos = Convert.FromHexString("000100000000000a001800016b65726e0008000000010000000100040002000000010008"+
            "0001001c000700070001000c0001000200320064ff9cffceff9c0032000100010001");
        var word = FieldWord("AVA",TestFont(cmap:cmap,gpos:gpos));
        var origin = word.Glyphs[2].GetPoint(0);
        Assert.Equal(origin.X-22,word.Glyphs[0].GetPoint(0).X,4);
        Assert.Equal(origin.Y-2,word.Glyphs[0].GetPoint(0).Y,4);
        Assert.Equal(origin.X-12,word.Glyphs[1].GetPoint(0).X,4);
        Assert.Equal(origin.Y+2,word.Glyphs[1].GetPoint(0).Y,4);
    }

    [Fact]
    public void Field_shaping_places_and_stacks_marks_without_advancing_the_pen()
    {
        var cmap = Convert.FromHexString("000000010003000a0000000c000c0000000000280000000000000002000000410000004100000001000003010000030100000002");
        static string Mark(string basis,string xy) => "0001000c0012000100180024"+"000100010002"+"00010001"+basis+
            "000100000006000100320064"+"000100040001"+xy;
        var gpos = Convert.FromHexString("000100000000000a0024"+"00026D61726B000E6D6B6D6B0014000000010000000000010001"+
            "00020006003C"+"0004000000010008"+Mark("0001","00fa02bc")+"0006000000010008"+Mark("0002","0032012c"));
        const string text = "A\u0301\u0301A";
        var font = TestFont(cmap:cmap,gpos:gpos);
        var word = FieldWord(text,font);
        Assert.Equal(text,word.Text);
        Assert.Equal(4,word.Glyphs.Count);
        var origin = word.Glyphs[0].GetPoint(0);
        Assert.Equal(origin.X+6,word.Glyphs[1].GetPoint(0).X,4);
        Assert.Equal(origin.Y-12,word.Glyphs[1].GetPoint(0).Y,4);
        Assert.Equal(origin.Y-16,word.Glyphs[2].GetPoint(0).Y,4);
        Assert.Equal(origin.X+12,word.Glyphs[3].GetPoint(0).X,4);
        Assert.Equal(origin.Y,word.Glyphs[3].GetPoint(0).Y,4);
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer,ZipArchiveMode.Create,true))
        using (var writer = new StreamWriter(zip.CreateEntry("word/document.xml").Open()))
            writer.Write($"""
                <document><body><p><r><rPr><rFonts ascii="Test"/><sz val="40"/></rPr><t>{text}</t></r></p>
                <sectPr><pgSz w="8000" h="12000"/></sectPr></body></document>
                """);
        var doc = DocumentConverter.ConvertPackageWithFonts(buffer,"marks.docx",new Dictionary<string,byte[]> { ["Test"]=font });
        var painted = Assert.Single(Assert.Single(doc.Blocks).Words);
        Assert.Equal(text,painted.Text);
        Assert.Equal(4,painted.Glyphs.Count);
        var start = painted.Glyphs[0].GetPoint(0);
        Assert.Equal(start.Y-12,painted.Glyphs[1].GetPoint(0).Y,4);
        Assert.Equal(start.Y-16,painted.Glyphs[2].GetPoint(0).Y,4);
        Assert.Equal(start.X+12,painted.Glyphs[3].GetPoint(0).X,4);
        var truncated = FieldWord(text,TestFont(cmap:cmap,gpos:gpos[..^2]));
        Assert.Equal(origin.Y-12,truncated.Glyphs[2].GetPoint(0).Y,4);
    }

    [Fact]
    public void Field_ligatures_anchor_marks_to_the_last_component()
    {
        var cmap = Convert.FromHexString("000000010003000a0000000c000c0000000000340000000000000003"+
            "000000630000006300000002000000740000007400000002000003010000030100000002");
        var liga = Convert.FromHexString("000100000000000a001800016c696761000800000001000000010004"+
            "0004000000010008000100120001000800010004000100020002000100010002");
        var gpos = Convert.FromHexString("000100000000000a001800016d61726b000800000001000000010004"+
            "00050000000100080001000c0012000100180024000100010002000100010001"+
            "0001000000060001003200640001000400020006000c000100320064000101c202bc");
        var word = FieldWord("ct\u0301",TestFont(cmap:cmap,gsub:liga,gpos:gpos));
        Assert.Equal("ct\u0301",word.Text);
        Assert.Equal(2,word.Glyphs.Count);
        var origin = word.Glyphs[0].GetPoint(0);
        Assert.Equal(origin.X+10,word.Glyphs[1].GetPoint(0).X,4);
        Assert.Equal(origin.Y-12,word.Glyphs[1].GetPoint(0).Y,4);
        var fallback = FieldWord("ct\u0301",TestFont(cmap:cmap,gsub:liga,gpos:gpos[..^2]));
        Assert.Equal(origin.Y,fallback.Glyphs[1].GetPoint(0).Y,4);
    }

    [Fact]
    public void Contextual_alternates_match_lookahead_and_matra_precedes_the_consonant_visually()
    {
        byte[] cmap = [0,0,0,1,0,3,0,1,0,0,0,12,0,0,1,6,0,0,..new byte[256]];
        cmap[18+'A'] = 1;
        cmap[18+'B'] = 2;
        var calt = Convert.FromHexString("000100000000000a0018000163616c74000800000001000000020006002c"+
            "0006000000010008000300000001001200010018000100000001000100010001000100010002"+
            "0001000000010008000100060001000100010001");
        var font = TestFont(cmap:cmap,gsub:calt,gpos:[]);
        var ab = FieldWord("AB",font);
        var aa = FieldWord("AA",font);
        Assert.Equal(aa.Glyphs[0].GetPoint(0).X+2,ab.Glyphs[0].GetPoint(0).X,4);
        var hindi = Convert.FromHexString("000000010003000a0000000c000c00000000002800000000000000020000091500000915000000010000093f0000093f00000002");
        var syllable = FieldWord("कि",TestFont(cmap:hindi,gpos:[0]));
        Assert.Equal("कि",syllable.Text);
        Assert.Equal(2,syllable.Glyphs.Count);
        Assert.True(syllable.Glyphs[1].GetPoint(0).X < syllable.Glyphs[0].GetPoint(0).X);
    }

    [Fact]
    public void Field_shaping_uses_ligatures_and_arabic_initial_substitutions()
    {
        byte[] cmap = [0,0,0,1,0,3,0,1,0,0,0,12,0,0,1,6,0,0,..new byte[256]];
        cmap[18+'f'] = cmap[18+'i'] = 2;
        var liga = Convert.FromHexString("000100000000000a001800016c696761000800000001000000010004"+
            "0004000000010008000100120001000800010004000100020002000100010002");
        var fi = FieldWord("fi",TestFont(cmap:cmap,gsub:liga));
        Assert.Single(fi.Glyphs);
        Assert.Equal("fi",fi.Text);
        "clig"u8.CopyTo(liga.AsSpan(12));
        Assert.Single(FieldWord("fi",TestFont(cmap:cmap,gsub:liga)).Glyphs);
        byte[] arabic = [0,0,0,1,0,3,0,1,0,0,0,12,0,6,0,12,0,0,6,40,0,1,0,1];
        var init = Convert.FromHexString("000100000000000a00180001696e6974000800000001000000010004"+
            "0001000000010008000100060001000100010001");
        var joined = FieldWord("بب",TestFont(cmap:arabic,gsub:init));
        Assert.Equal(2,joined.Glyphs.Count);
        Assert.Equal(12,joined.Glyphs[1].GetPoint(0).X-joined.Glyphs[0].GetPoint(0).X,4);
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer,ZipArchiveMode.Create,true))
        using (var writer = new StreamWriter(zip.CreateEntry("word/document.xml").Open()))
            writer.Write("""
                <document><body><p><pPr><bidi/></pPr>
                <r><rPr><rFonts cs="Test"/><sz val="40"/></rPr><t>ب</t></r>
                <r><rPr><rFonts cs="Test"/><sz val="40"/><color val="aa0000"/></rPr><t>ب</t></r></p>
                <sectPr><pgSz w="8000" h="12000"/></sectPr></body></document>
                """);
        var runs = DocumentConverter.ConvertPackageWithFonts(buffer,"joined.docx",
            new Dictionary<string,byte[]> { ["Test"] = TestFont(cmap:arabic,gsub:init) }).Blocks[0].Words;
        Assert.Equal(2,runs.Count);
        Assert.Equal(2,runs[0].Glyphs[0].GetPoint(0).X-runs[0].Box.Left,4);
        Assert.Equal(0,runs[1].Glyphs[0].GetPoint(0).X-runs[1].Box.Left,4);
        var isolated = FieldWord("ب\u200cب",TestFont(cmap:arabic,gsub:init));
        Assert.Equal(10,isolated.Glyphs[1].GetPoint(0).X-isolated.Glyphs[0].GetPoint(0).X,4);
    }

    [Fact]
    public void Word_selects_a_collection_face_and_prefers_compatible_substitutes_in_any_order()
    {
        byte[] cmap = Convert.FromHexString("000000010003000a0000000c000c00000000001c0000000000000001000000410000004100000001");
        byte[] a = TestFont(cmap:cmap,gpos:[],fullName:"Neutral"), b = TestFont(cmap:cmap,gpos:[],fullName:"Cambria");
        int metrics = BinaryPrimitives.ReadInt32BigEndian(b.AsSpan(12+16*6+8));
        BinaryPrimitives.WriteUInt16BigEndian(b.AsSpan(metrics),800);
        byte[] collection = [.. "ttcf"u8,0,1,0,0,0,0,0,2,.. new byte[8],..a,..b];
        for (int face = 0; face < 2; face++)
        {
            int offset = 20+face*a.Length;
            BinaryPrimitives.WriteInt32BigEndian(collection.AsSpan(12+4*face),offset);
            for (int i = 0; i < a[5]; i++)
            {
                int at = offset+12+16*i+8;
                BinaryPrimitives.WriteInt32BigEndian(collection.AsSpan(at),BinaryPrimitives.ReadInt32BigEndian(collection.AsSpan(at))+offset);
            }
        }
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer,ZipArchiveMode.Create,true))
        using (var writer = new StreamWriter(zip.CreateEntry("word/document.xml").Open()))
            writer.Write("""
                <document><body><p><r><rPr><rFonts ascii="Cambria"/><sz val="40"/></rPr><t>A</t></r></p>
                <sectPr><pgSz w="8000" h="12000"/></sectPr></body></document>
                """);
        double Width(Dictionary<string,byte[]> fonts)
        {
            var word = DocumentConverter.ConvertPackageWithFonts(buffer,"fonts.docx",fonts).Blocks[0].Words[0];
            return word.Box.Right-word.Box.Left;
        }
        Assert.Equal(16,Width(new() { ["Office"]=collection }),4);
        Assert.Equal(16,Width(new() { ["Cambria#1"]=collection }),4);
        Assert.Equal(12,Width(new() { ["Cambria#0"]=collection }),4);
        Assert.Throws<InvalidDataException>(()=>Width(new() { ["Cambria#2"]=collection }));
        Assert.Equal(12*1.055,Width(new() { ["Calibri"]=a }),4);
        Assert.Equal(16,Width(new() { ["Calibri"]=a,["Caladea"]=b }),4);
        Assert.Equal(12,Width(new() { ["Caladea"]=b,["Cambria"]=a }),4);
    }

    [Fact]
    public void Word_reads_first_truetype_collection_face_and_validates_directory_offsets()
    {
        byte[] cmap = Convert.FromHexString("000000010003000a0000000c000c00000000001c0000000000000001000000410000004100000001");
        byte[] font = TestFont(cmap:cmap,gpos:[]);
        byte[] collection = [.. "ttcf"u8,0,1,0,0,0,0,0,1,0,0,0,16,..font];
        for (int i = 0; i < font[5]; i++)
        {
            int at = 16+12+16*i+8;
            BinaryPrimitives.WriteInt32BigEndian(collection.AsSpan(at),BinaryPrimitives.ReadInt32BigEndian(collection.AsSpan(at))+16);
        }
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer,ZipArchiveMode.Create,true))
        using (var writer = new StreamWriter(zip.CreateEntry("word/document.xml").Open()))
            writer.Write("""
                <document><body><p><r><rPr><rFonts ascii="Test"/><sz val="40"/></rPr><t>A</t></r></p>
                <sectPr><pgSz w="8000" h="12000"/></sectPr></body></document>
                """);
        DoclingDocument Read() => DocumentConverter.ConvertPackageWithFonts(buffer,"fonts.docx",
            new Dictionary<string,byte[]> { ["Test"] = collection });
        var word = Assert.Single(Assert.Single(Read().Blocks).Words);
        Assert.Equal(12,word.Box.Right-word.Box.Left,4);
        Assert.Single(word.Glyphs);
        BinaryPrimitives.WriteInt32BigEndian(collection.AsSpan(12),int.MaxValue);
        Assert.Throws<InvalidDataException>(()=>Read());
    }

    [Theory]
    [InlineData(true,16,24)]
    [InlineData(false,18,26)]
    public void Word_uses_font_baselines_line_gap_and_independent_script_dimensions(bool typo,int baseline,int lineHeight)
    {
        byte[] cmap = Convert.FromHexString("000000010003000a0000000c000c00000000001c0000000000000001000000410000004100000001");
        var os2 = new byte[96];
        static void Set(byte[] table,int offset,short value) => BinaryPrimitives.WriteInt16BigEndian(table.AsSpan(offset),value);
        Set(os2,0,4);
        Set(os2,10,500); Set(os2,12,600); Set(os2,14,50); Set(os2,16,100);
        Set(os2,18,700); Set(os2,20,650); Set(os2,22,25); Set(os2,24,300);
        if (typo) Set(os2,62,128);
        Set(os2,68,800); Set(os2,70,-200); Set(os2,72,200);
        var hhea = new byte[36];
        Set(hhea,4,900); Set(hhea,6,-300); Set(hhea,8,100); Set(hhea,34,1);
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer,ZipArchiveMode.Create,true))
        using (var writer = new StreamWriter(zip.CreateEntry("word/document.xml").Open()))
            writer.Write("""
                <document><body><p><r><rPr><rFonts ascii="Test"/><sz val="40"/></rPr><t>A</t><br/><t>A</t></r></p>
                <p><r><rPr><rFonts ascii="Test"/><sz val="40"/></rPr><t>A</t></r>
                <r><rPr><rFonts ascii="Test"/><sz val="40"/><vertAlign val="superscript"/></rPr><t>A</t></r>
                <r><rPr><rFonts ascii="Test"/><sz val="40"/><vertAlign val="subscript"/></rPr><t>A</t></r></p>
                <sectPr><pgSz w="8000" h="12000"/></sectPr></body></document>
                """);
        DoclingDocument Read(byte[] data) => DocumentConverter.ConvertPackageWithFonts(buffer,"line.docx",
            new Dictionary<string,byte[]> { ["Test"] = TestFont(cmap:cmap,gpos:[],os2:data,hhea:hhea) });
        var doc = Read(os2);
        var first = doc.Blocks[0].Words;
        Assert.Equal(72+baseline,first[0].Glyphs[0].GetPoint(0).Y,4);
        Assert.Equal(lineHeight,first[1].Box.Top-first[0].Box.Top,4);
        var words = doc.Blocks[1].Words;
        var basis = words[0].Glyphs[0].GetPoint(0);
        Assert.Equal(13,words[1].Style!.Size,4);
        Assert.Equal(12,words[2].Style!.Size,4);
        Assert.Equal(basis.Y-6,words[1].Glyphs[0].GetPoint(0).Y,4);
        Assert.Equal(basis.Y+2,words[2].Glyphs[0].GetPoint(0).Y,4);
        Assert.Equal(basis.X+12+.5,words[1].Glyphs[0].GetPoint(0).X,4);
        Assert.Equal(basis.X+12+8.4+1,words[2].Glyphs[0].GetPoint(0).X,4);
        Assert.Equal(8.4,words[1].Box.Right-words[1].Box.Left,4);
        Assert.Equal(6,words[2].Box.Right-words[2].Box.Left,4);
        var fallback = Read(os2[..12]);
        Assert.Equal(20*2d/3,fallback.Blocks[1].Words[1].Style!.Size,4);
        Assert.Equal(90,fallback.Blocks[0].Words[0].Glyphs[0].GetPoint(0).Y,4);
    }

    private static byte[] TestFont(bool cycle = false, byte[]? gvar = null,byte[]? cmap = null,byte[]? gsub = null,byte[]? gpos = null,
        byte[]? os2 = null,byte[]? hhea = null,string? fullName = null)
    {
        byte[] head = new byte[54];
        head[18] = 3; head[19] = 232;
        (string Name, byte[] Data)[] tables = [
            ("head", head), ("maxp", [0,1,0,0,0,3]), ("loca", [0,0,0,0,0,12,0,21]),
            ("glyf", [0,1, 0,0,0,0,1,244,1,244, 0,2, 0,0, 49,18,19, 250,250, 1,244,254,12,0,
                      255,255, 0,0,0,0,2,88,1,244, 0,3, 0,(byte)(cycle ? 2 : 1), 0,100,0,0])
        ];
        if (gpos != null) tables = [..tables, ("GPOS",gpos), ("hhea",hhea ?? [..new byte[34],0,1]), ("hmtx",[2,88,0,0])];
        if (fullName != null) tables = [..tables, ("name",[0,0,0,1,0,18,0,3,0,1,4,9,0,4,0,(byte)(2*fullName.Length),0,0,
            ..Encoding.BigEndianUnicode.GetBytes(fullName)])];
        if (os2 != null) tables = [..tables, ("OS/2",os2)];
        if (gsub != null) tables = [..tables, ("GSUB",gsub)];
        if (cmap != null) tables = [..tables, ("cmap",cmap)];
        if (gvar != null) tables = [..tables, ("fvar", [0,1,0,0,0,16,0,2,0,1,0,20,0,0,0,8,
            .. "wdth"u8, 0,50,0,0, 0,100,0,0, 0,200,0,0, 0,0,1,0]), ("gvar",gvar)];
        int pos = 12+16*tables.Length, slot = 12;
        var result = new byte[pos + tables.Sum(t => t.Data.Length)];
        result[1] = 1; result[5] = (byte)tables.Length;
        foreach (var (name, data) in tables)
        {
            Encoding.ASCII.GetBytes(name).CopyTo(result, slot);
            BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(slot+8),pos);
            BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(slot+12),data.Length);
            data.CopyTo(result, pos);
            pos += data.Length;
            slot += 16;
        }
        return result;
    }

    [Fact]
    public void Sampled_multichannel_pdf_gradients_mix_in_source_space_and_keep_opacity()
    {
        const string resources = "/ExtGState << /Soft << /ca .5 >> >> /Shading << /Ramp << /ShadingType 2 /ColorSpace /DeviceRGB /Coords [0 0 255 0] /Function 10 0 R >> >>";
        string samples = Encoding.Latin1.GetString([255,0,0,0,255,0,0,0,255]);
        var doc = DocumentConverter.Convert(Pdf("","/Soft gs /Ramp sh","",resources:resources,extraObjects:[
            $"<< /FunctionType 0 /Domain [0 1] /Range [0 1 0 1 0 1] /Encode [2 0] /BitsPerSample 8 /Size [3] /Length 9 >>\nstream\n{samples}\nendstream"]),"sampled.pdf");
        foreach (var model in new[] { doc,DocumentConverter.Convert(Encoding.UTF8.GetBytes(doc.ToJson(true)),"color.json") })
        {
            var shape = Assert.Single(model.Pages[0].Shapes);
            Assert.Equal(0x0000ff,shape.ColorAt(0,20));
            Assert.Equal(0x01fe00,shape.ColorAt(128,20));
            Assert.Equal(0xff0000,shape.ColorAt(255,20));
            Assert.Equal(.5,shape.Paint!.Value.Opacity);
        }
    }

    [Fact]
    public void Cubic_gray_gradient_preserves_knots_and_opacity()
    {
        var doc = DocumentConverter.Convert(Pdf("","/S gs /Ramp sh","",
            resources:"/ExtGState << /S << /ca .25 >> >> /Shading << /Ramp << /ShadingType 2 /ColorSpace /DeviceGray /Coords [0 0 255 0] /Function 10 0 R >> >>",
            extraObjects:["<< /FunctionType 0 /Domain [0 1] /Range [0 1] /Order 3 /BitsPerSample 8 /Size [4] /Length 4 >>\nstream\n\0\0ÿ\0\nendstream"]),"cubic.pdf");
        var shape = Assert.Single(doc.Pages[0].Shapes);
        Assert.Equal(0xffffff,shape.ColorAt(170,20));
        Assert.Equal(0x919191,shape.ColorAt(128,20));
        Assert.Equal(.25,shape.Paint!.Value.Opacity);
    }

    [Fact]
    public void Axial_radial_shadings_and_pattern_fills_survive_page_transforms_and_json()
    {
        const string resources = """
            /Shading << /Linear << /ShadingType 2 /ColorSpace /DeviceRGB /Coords [0 0 100 0] /Function 10 0 R /Extend [false true] >> >>
            /Pattern << /Spot << /PatternType 2 /Matrix [2 0 0 2 0 0] /Shading
              << /ShadingType 3 /ColorSpace /DeviceRGB /Coords [50 50 0 50 50 40] /Function 10 0 R >> >> >>
            """;
        var doc = DocumentConverter.Convert(Pdf("", """
            q 2 0 0 1 10 0 cm /Linear sh Q
            /Pattern cs /Spot scn 0 0 200 200 re f 0 g 0 0 5 5 re f
            ""","",resources:resources,extraObjects:["<< /FunctionType 2 /Domain [0 1] /C0 [1 0 0] /C1 [0 0 1] /N 1 >>"]), "gradient.pdf");
        foreach (var d in new[] { doc, DocumentConverter.Convert(Encoding.UTF8.GetBytes(doc.ToJson(true)),"color.json") })
        {
            var shapes = d.Pages[0].Shapes;
            Assert.Null(shapes[0].ColorAt(0,20));
            Assert.Equal(0x7f0080, shapes[0].ColorAt(110,20));
            Assert.Equal(255, shapes[0].ColorAt(400,20));
            Assert.Equal(0xff0000, shapes[1].ColorAt(100,692));
            Assert.Equal(255, shapes[1].ColorAt(180,692));
            Assert.Null(shapes[1].ColorAt(181,692));
            Assert.Equal(0, shapes[2].ColorAt(0,0));
        }
    }

    [Fact]
    public void Rotated_fallback_cells_preserve_baseline_direction_kerning_and_rise()
    {
        var doc = DocumentConverter.Convert(Pdf("", """
            BT /F1 20 Tf 0 1 -1 0 200 100 Tm [(FO) 100 (RM)] TJ ET
            BT /F1 20 Tf 2 Tr 2 Ts 1 0 .5 1 30 500 Tm (AB) Tj ET
            BT /F1 20 Tf 0 Tr 0 Ts -1 0 0 1 115 620 Tm (CD) Tj ET
            """,""),"oriented.pdf");
        foreach (var copy in new[] { doc,DocumentConverter.Convert(Encoding.UTF8.GetBytes(doc.ToJson(true)),"copy.json") })
        {
            var words = copy.Blocks.SelectMany(b => b.Words).ToDictionary(w => w.Text);
            var form = words["FORM"].TextTransform!;
            Assert.Equal(-56.88,form.B,6); // (611+778+722+833-100)*20/1000
            Assert.Equal(new DocumentTextTransform(0,form.B,20,0,183,692),form);
            var box = words["FORM"].Box;
            Assert.Equal(635.12,box.Top,6);
            Assert.Equal(new DocumentBox(183,box.Top,203,692),box);
            var ab = words["AB"].TextTransform!;
            Assert.Equal(26.68,ab.A,6);
            Assert.Equal(new DocumentTextTransform(ab.A,0,-10,20,39.5,273),ab);
            Assert.NotNull(words["AB"].Stroke);
            var cd = words["CD"].TextTransform!;
            Assert.Equal(-28.88,cd.A,6);
            Assert.Equal(new DocumentTextTransform(cd.A,0,0,20,115,155),cd);
        }
    }

    [Fact]
    public void Stroke_state_preserves_subpaths_affine_pen_and_graphics_restore_through_json()
    {
        var doc = DocumentConverter.Convert(Pdf("", """
            q /Pen gs 2 0 .25 3 0 0 cm 1 1 m 5 1 l 5 6 l h 1 1 m 3 1 l S Q
            12 21 5 8 re S
            q 2 J 2 j 4 M 3 w 1 1 m 6 1 l S Q
            ""","",resources:"/ExtGState << /Pen << /LW 4 /LC 1 /LJ 1 /ML 3 >> >>"),"styles.pdf");
        var shapes = doc.Pages[0].Shapes;
        Assert.Equal(9,shapes.Count);
        Assert.Equal(new DocumentStroke(1,1,3,4,0,.5,-6,true,false),shapes[0].Stroke);
        Assert.False(shapes[1].Stroke!.StartsContour);
        Assert.True(shapes[2].Stroke!.ClosesContour);
        Assert.True(shapes[3].Stroke!.StartsContour);
        Assert.False(shapes[3].Stroke!.ClosesContour);
        Assert.Equal(shapes[0].Paint,shapes[3].Paint);
        Assert.Equal(new DocumentStroke(0,0,10,.5,0,0,-.5,true,false),shapes[4].Stroke);
        Assert.True(shapes[7].Stroke!.ClosesContour);
        Assert.Equal(new DocumentStroke(2,2,4,1.5,0,0,-1.5,true,false),shapes[8].Stroke);
        var copy = DocumentConverter.Convert(Encoding.UTF8.GetBytes(doc.ToJson(true)),"styles.json");
        Assert.Equal(shapes,copy.Pages[0].Shapes);
    }

    [Theory]
    [InlineData(1,1)]
    [InlineData(3,1)]
    [InlineData(32,2)]
    public void Subpixel_rules_keep_one_device_pixel_until_the_geometric_width_is_visible(int scale,int width)
    {
        var doc = DocumentConverter.Convert(Pdf("","0.0625 w 10 781.5 m 40 781.5 l S 20.5 790 m 20.5 760 l S",""),"grid.pdf");
        Assert.All(doc.Pages[0].Shapes,s => Assert.Equal(.0625,s.StrokeWidth));
        int left = 19*scale, top = 9*scale, side = 3*scale;
        var pixels = doc.RenderPage(1,scale,new PageRegion(left,top,side,side)).Pixels;
        int horizontal = 0, vertical = 0;
        for (int i = 0; i < side; i++)
        {
            horizontal += 255-pixels[4*i*side];
            vertical += 255-pixels[4*i];
        }
        Assert.Equal(255*width,horizontal);
        Assert.Equal(255*width,vertical);
    }

    [Fact]
    public void Anisotropic_thin_pen_preserves_the_wider_axis_on_rotated_and_reflected_grids()
    {
        var doc = DocumentConverter.Convert(Pdf("","""
            q 0 4 .125 0 20.5 750 cm 1 w 0 0 m 8 0 l 8 96 l S Q
            q .125 0 0 4 40.5 750 cm 1 w 0 0 m 0 8 l 96 8 l S Q
            """,""),"grid.pdf");
        var pixels = doc.RenderPage(1,region:new PageRegion(0,0,60,45)).Pixels;
        foreach (int x in new[] {20,40})
        {
            Assert.Equal(0,pixels[4*(60*30+x)]);
            Assert.Equal(255,pixels[4*(60*30+x+1)]);
            for (int y = 7; y <= 12; y++)
                Assert.Equal(y is >= 8 and < 12 ? 0 : 255,pixels[4*(60*y+x+6)]);
        }
    }

    [Fact]
    public void Shear_keeps_a_thin_horizontal_rule_visible_without_extending_its_caps()
    {
        var doc = DocumentConverter.Convert(Pdf("","q 1 0 1 .00001 0 781.5 cm 2 w 10 0 m 30 0 l S Q",""),"skew.pdf");
        var pixels = doc.RenderPage(1,region:new PageRegion(0,8,40,5)).Pixels;
        Assert.Equal(0,pixels[4*(2*40+20)]);
        Assert.Equal(255,pixels[4*(2*40+8)]);
        Assert.Equal(255,pixels[4*(2*40+32)]);
        Assert.Equal(255,pixels[4*(3*40+20)]);
    }

    [Fact]
    public void Thin_dashes_keep_their_phase_opacity_and_clip_across_tiles()
    {
        var doc = DocumentConverter.Convert(Pdf("","""
            q /Transparent gs 11 774 26 10 re W n
            .06 w [4 4] 0 d 8 779.5 m 40 779.5 l S Q
            ""","",resources:"/ExtGState << /Transparent << /CA .5 >> >>"),"dashes.pdf");
        var first = doc.RenderPage(1,region:new PageRegion(8,12,10,1)).Pixels;
        var second = doc.RenderPage(1,region:new PageRegion(18,12,22,1)).Pixels;
        for (int x = 8; x < 40; x++)
        {
            int value = x < 18 ? first[4*(x-8)] : second[4*(x-18)];
            Assert.Equal(x >= 11 && x%8 < 4 ? 127 : 255,value);
        }
    }

    [Fact]
    public void Fractional_widget_borders_retain_one_pixel_of_coverage()
    {
        var doc = DocumentConverter.Convert(Pdf("","","",pageOne:"""
            /Annots [<< /Subtype /Widget /Rect [20 700.45 70 740] /FT /Tx
                /MK << /BC [0] >> /BS << /W .1 /S /U >> >>]
            """),"border.pdf");
        var pixels = doc.RenderPage(1,region:new PageRegion(30,90,1,3)).Pixels;
        Assert.Equal(255,pixels[0]);
        Assert.Equal(0,pixels[4]);
        Assert.Equal(255,pixels[8]);
    }

    [Fact]
    public void Round_dots_and_dash_phase_restart_at_each_explicit_move()
    {
        var doc = DocumentConverter.Convert(Pdf("", """
            /Dots gs 10 5 m 26 5 l 26 5 m 33 5 l S
            [] 0 d 10 10 m 10 10 l S
            ""","",resources:"/ExtGState << /Dots << /LC 1 /D [[0 6] 0] >> >>"),"dots.pdf");
        var shapes = doc.Pages[0].Shapes;
        Assert.Equal([10d,16,22,26,32,10],shapes.Select(s => s.X1));
        Assert.All(shapes,s => { Assert.True(s.Stroke!.StartsContour); Assert.Equal(s.X1,s.X2); });
    }

    [Fact]
    public void Dashes_continue_around_corners_and_restore_the_solid_pen()
    {
        var doc = DocumentConverter.Convert(Pdf("", "q [4 2] 1 d 0 0 m 8 0 l 8 8 l S Q 0 10 m 16 10 l S",""), "dashes.pdf");
        var lines = doc.Pages[0].Shapes;
        Assert.Equal([3d,8,8,8,16], lines.Select(s => s.X2));
        Assert.Equal([792d,792,791,785,782], lines.Select(s => s.Y2));
    }

    [Fact]
    public void Type3_uses_the_encoding_matrix_and_filled_character_program()
    {
        const string font = """
            << /Subtype /Type3 /FontMatrix [.002 0 0 .002 0 0] /FirstChar 65 /LastChar 65 /Widths [300]
            /Encoding << /Differences [65 /uni00D1] >> /CharProcs << /uni00D1 10 0 R >> >>
            """;
        const string path = "300 0 0 0 200 400 d1 0 0 200 400 re f";
        var doc = DocumentConverter.Convert(Pdf("","BT /F1 10 Tf 10 700 Td (AA) Tj ET","",font:font,
            extraObjects:[$"<< /Length {path.Length} >>\nstream\n{path}\nendstream"]), "type3.pdf");
        var word = Assert.Single(doc.Blocks[0].Words);
        Assert.Equal("ÑÑ",word.Text);
        Assert.Equal(22,word.Box.Right,4);
        Assert.Equal(2,word.Glyphs.Count);
        Assert.Equal((16d,92d,true,false),word.Glyphs[1].GetPoint(0));
    }

    [Theory]
    [InlineData("1 [-1500 500 880]")]
    [InlineData("2 3 -1000 500 880 1 [-1500 500 880]")]
    public void Vertical_identity_uses_vertical_origins_and_advances(string metrics)
    {
        string font = $"""
            << /Subtype /Type0 /Encoding /Identity-V /ToUnicode 9 0 R
              /DescendantFonts [<< /Subtype /CIDFontType2 /DW 1000 /W2 [{metrics}] >>] >>
            """;
        var d = DocumentConverter.Convert(Pdf("","BT /F1 10 Tf 100 700 Td <00010002> Tj ET","",
            "2 beginbfchar <0001> <65E5> <0002> <672C> endbfchar",font), "vertical.pdf");
        var word = Assert.Single(d.Blocks[0].Words);
        Assert.Equal("日本",word.Text);
        Assert.Equal(95,word.Box.Left,4);
        Assert.Equal(25,word.Box.Bottom-word.Box.Top,4);
        var cells = word.VerticalCells;
        Assert.Equal(2,cells.Count);
        Assert.Equal(15,cells[1].Transform.F-cells[0].Transform.F,6);
        Assert.Equal(cells,DocumentConverter.Convert(Encoding.UTF8.GetBytes(d.ToJson(true)),"copy.json")
            .Blocks[0].Words[0].VerticalCells);
    }

    [Theory]
    [InlineData(2,"14FC","000055AA00FFAA55")]
    [InlineData(8,"010203FF0101","0001030600FF0001")]
    [InlineData(16,"123400010001FFFF00010001","0012121200FF0000")]
    public void Pdf_images_apply_tiff_prediction_after_transport_and_deflation(int bits,string delta,string expected)
    {
        using var buffer = new MemoryStream();
        using (var z = new ZLibStream(buffer,CompressionLevel.Optimal,true)) z.Write(Convert.FromHexString(delta));
        string payload = Convert.ToHexString(buffer.ToArray())+">";
        var pdf = FilteredPage("/Im Do"u8.ToArray(),"","/Resources << /XObject << /Im 5 0 R >> >>",
            $"5 0 obj << /Type /XObject /Subtype /Image /ColorSpace /DeviceGray /Width 3 /Height 2 /BitsPerComponent {bits} "+
            $"/Filter [/AHx /Fl] /DecodeParms [null << /Predictor 2 /Columns 3 /BitsPerComponent {bits} >>] "+
            $"/Length {payload.Length} >> stream\n{payload}\nendstream\nendobj");
        var png = Assert.Single(DocumentConverter.Convert(pdf,"predicted.pdf").Images).Bytes.ToArray();
        using var decoder = new ZLibStream(new MemoryStream(png,41,BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(33))),CompressionMode.Decompress);
        using var pixels = new MemoryStream();
        decoder.CopyTo(pixels);
        Assert.Equal(expected,Convert.ToHexString(pixels.ToArray()));
    }

    [Fact]
    public void Image_stencils_use_current_color_and_sub_byte_samples_obey_row_padding()
    {
        var doc = DocumentConverter.Convert(Pdf("", """
            1 0 0 rg BI /W 3 /H 1 /IM true /F /AHx ID 40> EI
            0 0 1 rg BI /W 1 /H 1 /IM true /D [1 0] /F /AHx ID 80> EI
            BI /W 3 /H 2 /CS /G /BPC 2 /F /AHx ID 18E4> EI
            """,""),"packed.pdf");
        Assert.Equal(3,doc.Images.Count);
        Assert.Equal(new byte[] {0,255,0,0,255,255,0,0,0,255,0,0,255},Pixels(doc.Images[0]));
        Assert.Equal(new byte[] {0,0,0,255,255},Pixels(doc.Images[1]));
        Assert.Equal(new byte[] {0,0,85,170,0,255,170,85},Pixels(doc.Images[2]));
        static byte[] Pixels(DocumentImage image)
        {
            var png = image.Bytes.ToArray();
            using var z = new ZLibStream(new MemoryStream(png,41,BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(33))),CompressionMode.Decompress);
            using var data = new MemoryStream();
            z.CopyTo(data);
            return data.ToArray();
        }
    }

    [Theory]
    [InlineData("/DeviceGray",2,"18","1 1",0,255,255)]
    [InlineData("/DeviceGray",16,"000100020003","2 2",0,255,255)]
    [InlineData("/DeviceRGB",8,"010203040506070809","4 4 5 5 6 6",0,255,255)]
    [InlineData("[/Indexed /DeviceRGB 2 <ff000000ff000000ff>]",2,"18","1 1",0,255,255)]
    public void Color_key_compares_raw_samples_before_color_and_depth_conversion(string space,int depth,string hex,
        string range,int middle,int left,int right)
    {
        var doc = DocumentConverter.Convert(Pdf("","/Pic Do","",resources:"/XObject << /Pic 10 0 R >>",
            extraObjects:[$"<< /Subtype /Image /ColorSpace {space} /BitsPerComponent {depth} /Width 3 /Height 1 /Mask [{range}] "+
                $"/Filter /ASCIIHexDecode /Length {hex.Length+1} >>\nstream\n{hex}>\nendstream"]),"key.pdf");
        byte[] png = Assert.Single(doc.Images).Bytes.ToArray();
        Assert.Equal(6,png[25]);
        using var z = new ZLibStream(new MemoryStream(png,41,BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(33))),CompressionMode.Decompress);
        byte[] row = new byte[13];
        z.ReadExactly(row);
        Assert.Equal(left,row[4]);
        Assert.Equal(middle,row[8]);
        Assert.Equal(right,row[12]);
    }

    [Fact]
    public void Soft_masks_override_color_keys_and_keep_matte_and_stencil_polarity()
    {
        const string image = "/Subtype /Image /ColorSpace /DeviceRGB /BitsPerComponent 8 /Width 1 /Height 1";
        var doc = DocumentConverter.Convert(Pdf("","/Soft Do /Stencil Do /Inverted Do","",
            resources:"/XObject << /Soft 10 0 R /Stencil 12 0 R /Inverted 14 0 R >>",
            extraObjects:[
                $"<< {image} /Mask [0 255 0 255 0 255] /SMask 11 0 R /Length 3 >>\nstream\nÿ\u007f\u007f\nendstream",
                "<< /Subtype /Image /ColorSpace /DeviceGray /Width 1 /Height 1 /BitsPerComponent 8 /Matte [1 1 1] /Length 1 >>\nstream\n\u0080\nendstream",
                $"<< {image} /Mask 13 0 R /Length 3 >>\nstream\nÿ\0\0\nendstream",
                "<< /Subtype /Image /ImageMask true /Width 1 /Height 1 /Length 1 >>\nstream\n\0\nendstream",
                $"<< {image} /Mask 15 0 R /Length 3 >>\nstream\nÿ\0\0\nendstream",
                "<< /Subtype /Image /ImageMask true /Decode [1 0] /Width 1 /Height 1 /Length 1 >>\nstream\n\0\nendstream"
            ]),"transparency.pdf");
        foreach (var copy in new[] { doc,DocumentConverter.Convert(Encoding.UTF8.GetBytes(doc.ToJson(true)),"images.json") })
        {
            Assert.Equal(0xffffff,copy.Images[0].MatteRgb);
            Assert.Equal(128,FirstSample(copy.Images[0].SoftMask!));
            Assert.Equal(2,copy.Images[0].Bytes.Span[25]);
            Assert.True(copy.Images[1].InvertMask);
            Assert.False(copy.Images[2].InvertMask);
            Assert.Equal(0,FirstSample(copy.Images[1].SoftMask!));
        }
    }

    [Fact]
    public void Borderless_table_keeps_missing_interior_values()
    {
        var doc = DocumentConverter.Convert(Pdf("", """
            BT /F1 10 Tf 10 100 Td (Item) Tj 100 0 Td (Units) Tj 100 0 Td (Price) Tj
            -200 -18 Td (First) Tj 200 0 Td (10) Tj
            -200 -18 Td (Second) Tj 100 0 Td (2) Tj 100 0 Td (20) Tj ET
            """,""),"sparse.pdf");
        var table = Assert.Single(doc.Blocks);
        Assert.Equal(BlockKind.Table,table.Kind);
        Assert.Equal(["First","","10"],table.Rows[1]);
        Assert.Equal(8,table.Words.Count);
    }

    [Theory]
    [InlineData("<FEFF200B>", "\u200B")]
    [InlineData("(Accessible label)", "Accessible label")]
    public void ActualText_on_whitespace_preserves_logical_text_without_painting_it(string actual, string expected)
    {
        const string visible = "BT /F1 12 Tf 20 640 Td (Visible) Tj ET";
        string span = $"BT /Span << /ActualText {actual} >> BDC /F1 12 Tf 1 0 0 1 40 700 Tm ( ) Tj EMC ET\n";
        var bytes = Pdf("", span + visible, "");
        var doc = DocumentConverter.Convert(bytes, "accessible.pdf");
        var logical = Assert.Single(doc.Blocks, b => b.Text == expected);
        Assert.Empty(logical.Words);
        Assert.Equal(new DocumentBox(40, 92, 40, 92), logical.Box);
        Assert.Equal("Visible", Assert.Single(doc.Blocks.SelectMany(b => b.Words)).Text);
        var control = new Dnet.Pdf.Rendering.PdfPreview(Pdf("", visible, "")).Render(0);
        var preview = new Dnet.Pdf.Rendering.PdfPreview(bytes);
        Assert.Equal(control.ToPng(), preview.Render(0).ToPng());
        var saved = Dnet.Pdf.PdfDocument.Open(bytes).Save();
        Assert.Equal(control.ToPng(), new Dnet.Pdf.Rendering.PdfPreview(saved).Render(0).ToPng());
    }

    [Fact]
    public void Marked_text_and_forms_preserve_semantics_without_exporting_password_fields()
    {
        const string page = """
            /H2 BMC BT /F1 10 Tf 10 100 Td /Span << /ActualText <FEFF004E006900F1006F> >> BDC (Nino) Tj EMC ET EMC
            BT /F1 10 Tf 10 80 Td (Body) Tj ET
            """;
        const string form = """
            /AcroForm << /Fields [<< /T (client) /Kids [<< /T (city) /FT /Tx /V (Madrid) >>] >>
                << /T (accept) /FT /Btn /V /Yes >> << /T (secret) /FT /Tx /Ff 8192 /V (private) >>] >>
            """;
        var d = DocumentConverter.Convert(Pdf("",page,"",catalog:form),"fields.pdf");
        Assert.Equal("Niño",d.Blocks[0].Text);
        Assert.Equal(2,d.Blocks[0].HeadingLevel);
        Assert.Equal("Nino",Assert.Single(d.Blocks[0].Words).Text);
        Assert.Equal("Madrid",d.Metadata["form.client.city"]);
        Assert.Equal("Yes",d.Metadata["form.accept"]);
        Assert.DoesNotContain("private",d.ToJson(true));
    }

    [Fact]
    public void Incremental_xref_resolves_only_the_designated_object_stream_entries()
    {
        string original = Encoding.Latin1.GetString(Pdf("BT (old) Tj ET","BT (first) Tj ET",""));
        string prev = original.Split("startxref\n")[1].Split('\n')[0];
        const string obj = "3 0 << /Type /Page /Contents 6 0 R >>";
        string group = $"10 0 obj\n<< /Type /ObjStm /N 1 /First 4 /Length {obj.Length} >>\nstream\n{obj}\nendstream\nendobj\n";
        int pos = original.Length+group.Length;
        byte[] entries = [2,0,0,0,10,0,1,0,0,0,0,0,1,0,0,0,0,0];
        BinaryPrimitives.WriteInt32BigEndian(entries.AsSpan(7),original.Length);
        BinaryPrimitives.WriteInt32BigEndian(entries.AsSpan(13),pos);
        byte[] Updated() => Encoding.Latin1.GetBytes(original+group+
            $"11 0 obj\n<< /Type /XRef /Size 12 /Index [3 1 10 2] /W [1 4 1] /Length 18 /Prev {prev} >>\nstream\n"+
            Encoding.Latin1.GetString(entries)+$"\nendstream\nendobj\nstartxref\n{pos}\n%%EOF\n");
        Assert.Equal("first\n\nfirst",DocumentConverter.Convert(Updated(),"packed.pdf").ToMarkdown());
        string hybrid = Encoding.Latin1.GetString(Updated()).Split("startxref")[2];
        string body = Encoding.Latin1.GetString(Updated());
        body = body[..body.LastIndexOf("startxref",StringComparison.Ordinal)];
        byte[] Hybrid(int pointer) => Encoding.Latin1.GetBytes(body+
            $"xref\n3 1\n0000000000 00000 f\n10 2\n{original.Length:D10} 00000 n\n{pos:D10} 00000 n\n"+
            $"trailer\n<< /Size 12 /Prev {prev} /XRefStm {pointer} >>\nstartxref{hybrid.Replace(pos.ToString(),body.Length.ToString())}");
        Assert.Equal("first\n\nfirst",DocumentConverter.Convert(Hybrid(pos),"hybrid.pdf").ToMarkdown());
        using var input = new MemoryStream(Hybrid(pos));
        Assert.Equal(["first","first"],DocumentConverter.ReadPdfPages(input).Select(p => p.Blocks.Single().Text));
        Assert.Throws<NotSupportedException>(() => DocumentConverter.Convert(Hybrid(pos+1),"broken.pdf"));
        entries[5] = 1;
        Assert.Throws<NotSupportedException>(() => DocumentConverter.Convert(Updated(),"broken.pdf"));
    }

    private const string HuffmanGlyph =
        "000000010001010000001700010000000100000001e1d7f3802efd286e0020020040000000020720010100"+
        "00002d00000008000000040000000000000000000011000000000001010000000000000000000000000000"+
        "0000000004";
    private const string MmrPatterns =
        "000000051001010000002D0104040000000F20D184611845F2F97C8F11C39E45F2F97D42850AAA84622FEE"+
        "EC446222352A0A83B9DCEE7780000000061720050100000057000000200000002400000000000000000001"+
        "0000000800000009000000000000000004000000AAAAAAAA8008008036D5556B5AD40040042EE952D2D2D2"+
        "8AA54A00200223E09524B4928A4A925492D24A292A4940040040";

    [Theory]
    [InlineData("/CCITTFaxDecode","/DecodeParms << /Columns 8 /K 0 /EndOfLine true >>","00176e002edc004770003138")]
    [InlineData("/CCITTFaxDecode","/DecodeParms << /Columns 8 /K -1 >>","2efd286e002002")]
    [InlineData("/JBIG2Decode","","00000001260001000000190000000800000004000000000000000000012efd286e002002")]
    [InlineData("/JBIG2Decode","",HuffmanGlyph)]
    public void Bilevel_images_decode_horizontal_vertical_and_pass_codes(string filter,string options,string hex)
    {
        byte[] bytes = Convert.FromHexString(hex);
        var doc = DocumentConverter.Convert(Pdf("","/Pic Do","",resources:"/XObject << /Pic 10 0 R >>",
            extraObjects:[$"<< /Subtype /Image /ColorSpace /DeviceGray /Width 8 /Height 4 /BitsPerComponent 1 /Filter {filter} {options} /Length {bytes.Length} >>\nstream\n{Encoding.Latin1.GetString(bytes)}\nendstream"]), "fax.pdf");
        var png = Assert.Single(doc.Images).Bytes.ToArray();
        using var z = new ZLibStream(new MemoryStream(png,41,BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(33))),CompressionMode.Decompress);
        foreach (byte bits in new byte[] {0x3c,0x3c,0x78,0x1c})
        {
            Assert.Equal(0,z.ReadByte());
            for (int i = 7; i >= 0; i--) Assert.Equal((bits & (1<<i)) != 0 ? 0 : 255,z.ReadByte());
        }
    }

    [Fact]
    public void Partial_grid_rules_keep_merged_headings_and_row_labels()
    {
        var doc = DocumentConverter.Convert(Pdf("", """
            10 550 300 150 re S 10 650 m 310 650 l 110 600 m 310 600 l S
            110 550 m 110 700 l 210 550 m 210 650 l S
            BT /F1 12 Tf 20 680 Td (Area) Tj 200 0 Td (Sales) Tj
            -200 -50 Td (Madrid) Tj 100 0 Td (Jan) Tj 100 0 Td (30) Tj
            -100 -50 Td (Feb) Tj 100 0 Td (40) Tj ET
            """,""),"partial.pdf");
        var table = Assert.Single(doc.Blocks);
        Assert.Equal(["Area","Sales",""],table.Rows[0]);
        Assert.Equal(["","Feb","40"],table.Rows[2]);
        Assert.Equal((0,1,1,2),table.CellSpan(0,2));
        Assert.Equal((1,0,2,1),table.CellSpan(2,0));
        Assert.Contains("colspan=\"2\"",doc.ToHtml());
        var changed = doc.WithTable(0,[table.Rows[0],table.Rows[1],new[] {"","Feb","42"}]);
        var restored = DocumentConverter.Convert(Encoding.UTF8.GetBytes(changed.ToJson(true)),"table.json");
        Assert.Equal((1,0,2,1),restored.Blocks[0].CellSpan(2,0));
        Assert.Equal("42",restored.Blocks[0].Rows[2][2]);
        Assert.Equal((0,1,1,1),doc.WithTable(0,[new[] {"City","Month","Volume"},table.Rows[1],table.Rows[2]]).Blocks[0].CellSpan(0,1));
    }

    [Theory]
    [InlineData("0000000c6a5020200d0a870a00000014667479706a703220000000006a703220","jp2")]
    [InlineData("ff4fff5100290000ffd9","j2c")]
    public void Jpx_signature_and_opaque_payload_survive_archival(string header,string suffix)
    {
        // Only the stream signature is inspected. No JPEG 2000 decoder is required.
        var raw = Convert.FromHexString(header);
        var doc = DocumentConverter.Convert(Pdf("","/Pic Do","",resources:"/XObject << /Pic 10 0 R >>",
            extraObjects:[$"<< /Subtype /Image /Width 1 /Height 1 /Filter /JPXDecode /Length {raw.Length} >>\nstream\n{Encoding.Latin1.GetString(raw)}\nendstream"]), "image.pdf");
        Assert.Equal("image-0."+suffix,Assert.Single(doc.Images).Name);
        var copy = DocumentConverter.Convert(Encoding.UTF8.GetBytes(doc.ToJson(true)),"image.json");
        var image = Assert.Single(copy.Images);
        Assert.Equal("image/"+suffix,image.MediaType);
        Assert.Equal(raw,image.Bytes.ToArray());
        Assert.Null(image.DecodeJpeg2000());
    }

    // OpenJPEG 2.5.4, lossless gray codestream and multilevel RGB JP2 with reversible color transform.
    [Theory]
    [InlineData(7,5,1,"/0//UQApAAAAAAAHAAAABQAAAAAAAAAAAAAABwAAAAUAAAAAAAAAAAABBwEB/1IADAAAAAEAAAQEAAH/XAAEQED/ZAAlAAFDcmVhdGVkIGJ5IE9wZW5KUEVHIHZlcnNpb24gMi41LjT/kAAKAAAAAAA0AAH/k8+0jBF/oLJQHVMA3w1FMontaEFkri63SigaY2+QZ70IuO1aT44//9k=")]
    [InlineData(9,7,3,"AAAADGpQICANCocKAAAAFGZ0eXBqcDIgAAAAAGpwMiAAAAAtanAyaAAAABZpaGRyAAAABwAAAAkAAwcHAAAAAAAPY29scgEAAAAAABAAAAGmanAyY/9P/1EALwAAAAAACQAAAAcAAAAAAAAAAAAAAAkAAAAHAAAAAAAAAAAAAwcBAQcBAQcBAf9SAAwAAAABAQIEBAAB/1wACkBASEhQSEhQ/2QAJQABQ3JlYXRlZCBieSBPcGVuSlBFRyB2ZXJzaW9uIDIuNS40/5AACgAAAAABKAAB/5PPtBwHl9t5z/V/z7QcEOhogOC8l8PnDA2tByHJA8/AGj7QiPwBgA4yL26Rvwwb6XPm548fBpWV9k/vz8AWPtB4faCgBSo0hB0Ne+NKyKJBDinnzPPH2gkfaDx+AMANqYFrBFPQ3gGwyw1GwWRsv8/ASj7RGPwDwBmLXFnbuWARCULO4ed8q+q7kwtO5YtDY+XJRefwIuHY/IU/C3A1v7G/R/fEgKpmHyK3z8BGfgIT8w4af2AgzfLvmfDYOVF9NWn52wanr6jJ4MJE0NYXGlLIJz8UqXx6XVq8uhMrIc6VD8/ASj7RGfmHAA9IUenrBizfnlzLX1Znflj/fxWT0zkcwImcT656ON+CmHl/FitcDr3hYG6hQzPgru//2Q==")]
    [InlineData(132,15,1,"/0//UQApAAAAAACEAAAADwAAAAAAAAAAAAAAhAAAAA8AAAAAAAAAAAABBwEB/1IADAAAAAEAAQQEAAH/XAAHQEBISFD/ZAAlAAFDcmVhdGVkIGJ5IE9wZW5KUEVHIHZlcnNpb24gMi41LjT/kAAKAAAAAAHfAAH/k+/hsBfaHDF8JlcUpm24XCIaE8KfEg18KxGhGzv/DGvLF2GJT3/H7HcFWCR0cUEckUwx5MIon+e1E3ZlR6AFcucNDQReDmoAAAAAAAADGLz6l+IuYjEsmQzz/l4u2P8YNd9JRWP78Mds5juKx/fhjtnMdxWP78MaO13Pcquw7DEodcbtGh6IEmCQd9R/yLRUrxS0yG/hmyM5HzIFJSleVj9kT2eKWmQ38M2RnI+ZApKZDfwzZGcj5kClqAFmQ3dB7jtFYCx0BYHYJrq27RWAsTAqB2Ca6tu0VgKjVHPL0HuO0VgKAwOgdgmurbtFYCxUIYHYJrq27RWAq430xOZNzlcd183ziOwOsg3DerG3zfN84jsDrINw3qxt83zfOI7A1dbXcrvN83ziOwOsg3DerG3zfN84jsDrINw3qxt83zfOI7A7ezpOLgzebEFT3cS+w+4DPOHfYkqe7iX2IaiNeHfYkqe7g6h6cXEvsSVPdxL7ElLk8O+xJU93EvsSTOZw77ElT3b/fxQX35tjnRQ5B9w+772J5/Aw/gDgMXwQ1R6b7VQooQ6n7LNbBWz6OSoAHCOcirjtNkMO/UzVfeBMDzCIInJTwVGCbpp3Fy/KlYtSx//Z")]
    public void Jpx_lossless_samples_match_the_original(int width, int height, int channels, string encoded)
    {
        byte[] raw = Convert.FromBase64String(encoded);
        var doc = DocumentConverter.Convert(Pdf("","/Pic Do","",resources:"/XObject << /Pic 10 0 R >>",
            extraObjects:[$"<< /Subtype /Image /Width {width} /Height {height} /Filter /JPXDecode /Length {raw.Length} >>\nstream\n{Encoding.Latin1.GetString(raw)}\nendstream"]), "image.pdf");
        var image = Assert.Single(doc.Images);
        var png = Assert.IsType<DocumentImage>(image.DecodeJpeg2000()).Bytes.ToArray();
        Assert.Equal(raw,image.Bytes.ToArray());
        using var z = new ZLibStream(new MemoryStream(png,41,BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(33))),CompressionMode.Decompress);
        int i = 0;
        for (int y = 0; y < height; y++)
        {
            Assert.Equal(0,z.ReadByte());
            for (int x = 0; x < width*channels; x++,i++) Assert.Equal((17*i+5*(i/11)+23)%256,z.ReadByte());
        }
    }

    // Generic region reference masks independently decoded with MuPDF.
    [Theory]
    [InlineData("0003fffdff02fefefe","08ff85c2f0b215e663395b99f4c6b4ea")]
    [InlineData("0203ff","082e7041f18f9765fb6eefbd9195a9cf")]
    [InlineData("0402ff","0830a4281c6053ac24a415be1ae5277c")]
    [InlineData("0602ff","08ff85c2f0b215e663395b99fe721501")]
    public void Arithmetic_generic_regions_match_reference_pixels(string settings,string mask)
    {
        var region = Convert.FromHexString("0000001000000008000000000000000000"+settings+
            "56c8192bd613bf284c45800ec2b4a727afa22871aeabcc98573477a4ffac");
        var data = Convert.FromHexString("00000001300001000000130000001000000008000000000000000000000000000002260001000000"+
            region.Length.ToString("x2")+Convert.ToHexString(region));
        var doc = DocumentConverter.Convert(Pdf("","/Pic Do","",resources:"/XObject << /Pic 10 0 R >>",
            extraObjects:[$"<< /Subtype /Image /ColorSpace /DeviceGray /Width 16 /Height 8 /BitsPerComponent 1 /Filter /JBIG2Decode /Length {data.Length} >>\nstream\n{Encoding.Latin1.GetString(data)}\nendstream"]), "image.pdf");
        var png = Assert.Single(doc.Images).Bytes.ToArray();
        using var z = new ZLibStream(new MemoryStream(png,41,BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(33))),CompressionMode.Decompress);
        foreach (var row in Convert.FromHexString(mask).Chunk(2))
        {
            Assert.Equal(0,z.ReadByte());
            foreach (byte b in row)
                for (int i = 7; i >= 0; i--) Assert.Equal((b & (1<<i)) != 0 ? 0 : 255,z.ReadByte());
        }
    }

    [Theory]
    [InlineData(false,false)]
    [InlineData(true,false)]
    [InlineData(false,true)]
    [InlineData(true,true)]
    public void Jbig2_text_regions_resolve_global_and_local_symbol_dictionaries(bool huffmanDictionary,bool huffmanText)
    {
        // Equivalent T.88 Annex H encodings of the same glyphs and text, with a shared global dictionary.
        var globals = Convert.FromHexString("0000000200010000000016080002ff00000001000000014FE78D681B142F3FFFAC");
        var data = Convert.FromHexString("0000000130000100000013000000300000000a0000000000000000000000"+
            (huffmanDictionary
                ? "000000090001010000001C00010000000200000002E5CDF80079E0841081F08210861079F00080"
                : "000000090001010000001B080002ff00000002000000024FE78C200E1DC7CF0111C4B26FFFAC")+
            (huffmanText
                ? "0000000a07400209010000003100000025000000080000000400000001000C090010000000050110"+new string('0',30)+"0C4007087041D0"
                : "0000000a07400209010000001F00000025000000080000000400000001000c08000000058D6E5A124085FFAC"));
        var doc = DocumentConverter.Convert(Pdf("","/Pic Do","",resources:"/XObject << /Pic 10 0 R >>",
            extraObjects:[$"<< /Subtype /Image /ColorSpace /DeviceGray /Width 48 /Height 10 /BitsPerComponent 1 /Filter /JBIG2Decode /DecodeParms << /JBIG2Globals 11 0 R >> /Length {data.Length} >>\nstream\n{Encoding.Latin1.GetString(data)}\nendstream",
                $"<< /Length {globals.Length} >>\nstream\n{Encoding.Latin1.GetString(globals)}\nendstream"]), "symbols.pdf");
        var png = Assert.Single(doc.Images).Bytes.ToArray();
        using var z = new ZLibStream(new MemoryStream(png,41,BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(33))),CompressionMode.Decompress);
        var expected = Convert.FromHexString("0000000000000787800787800840400048000807c787c800080840484800084847c84800"+
            "0787c847c780000008400000000007c00000000000000000");
        foreach (var row in expected.Chunk(6))
        {
            Assert.Equal(0,z.ReadByte());
            foreach (byte value in row)
                for (int i = 7; i >= 0; i--) Assert.Equal((value & (1<<i)) != 0 ? 0 : 255,z.ReadByte());
        }
    }

    [Fact]
    public void Repeating_tiles_stitched_gradients_and_lattice_triangles_round_trip()
    {
        const string tile = "1 0 0 rg 0 0 5 10 re f 0 1 0 rg 0 0 5 5 re f";
        var points = Convert.FromHexString("0000ff0000ff0000ff0000ff0000ffffffffffff");
        const string resources = """
            /Pattern << /Grid 10 0 R >>
            /Shading << /Ramp << /ShadingType 2 /ColorSpace /DeviceRGB /Coords [0 0 255 0]
            /Function << /FunctionType 3 /Domain [0 1] /Bounds [.5] /Encode [0 1 1 0]
            /Functions [<< /FunctionType 2 /C0 [1 0 0] /C1 [0 1 0] /N 1 >>
                        << /FunctionType 2 /C0 [0 0 1] /C1 [0 1 0] /N 1 >>] >> >> /Mesh 11 0 R >>
            """;
        var doc = DocumentConverter.Convert(Pdf("","/Pattern cs /Grid scn 0 0 100 100 re f /Ramp sh /Mesh sh","",
            resources:resources,extraObjects:[
                $"<< /PatternType 1 /PaintType 1 /TilingType 1 /XStep 10 /YStep 10 /BBox [0 0 10 10] /Length {tile.Length} >>\nstream\n{tile}\nendstream",
                $"<< /ShadingType 5 /ColorSpace /DeviceRGB /VerticesPerRow 2 /BitsPerCoordinate 8 /BitsPerComponent 8 /Decode [0 100 0 100 0 1 0 1 0 1] /Length {points.Length} >>\nstream\n{Encoding.Latin1.GetString(points)}\nendstream"]),"paints.pdf");
        foreach (var d in new[] {doc,DocumentConverter.Convert(Encoding.UTF8.GetBytes(doc.ToJson(true)),"paints.json")})
        {
            var shapes = d.Pages[0].Shapes;
            Assert.Equal(0x00ff00,shapes[0].ColorAt(21,781));
            Assert.Equal(0xff0000,shapes[0].ColorAt(21,775));
            Assert.Null(shapes[0].ColorAt(28,781));
            Assert.Equal(0x01fe00,shapes[1].ColorAt(127,0));
            Assert.Equal(0x0000ff,shapes[1].ColorAt(255,0));
            Assert.Equal(0x804040,shapes[2].ColorAt(25,767));
            Assert.Equal(0xffffff,shapes[2].ColorAt(100,692));
            Assert.Null(shapes[2].ColorAt(101,692));
        }
    }

    [Fact]
    public void Unicode_cmaps_advance_supplementary_characters_once_and_type3_keeps_multiple_fills()
    {
        const string cjk = "<< /Subtype /Type0 /Encoding /UniJIS-UTF16-H /DescendantFonts [<< /DW 1000 >>] >>";
        var doc = DocumentConverter.Convert(Pdf("","BT /F1 10 Tf 10 700 Td <65e5d840dc00672c> Tj ET","",font:cjk),"cjk.pdf");
        var word = Assert.Single(doc.Blocks[0].Words);
        Assert.Equal("日𠀀本",word.Text);
        Assert.Equal(40,word.Box.Right,4);
        const string font = """
            << /Subtype /Type3 /FirstChar 65 /LastChar 65 /Widths [300]
            /Encoding << /Differences [65 /A] >> /CharProcs << /A 10 0 R >> >>
            """;
        const string program = "300 0 d0 0 0 200 200 re f q 1 0 0 1 0 300 cm 0 0 200 100 re f Q";
        var type3 = DocumentConverter.Convert(Pdf("","BT /F1 10 Tf 10 700 Td (A) Tj ET","",font:font,
            extraObjects:[$"<< /Length {program.Length} >>\nstream\n{program}\nendstream"]),"type3.pdf");
        var glyph = Assert.Single(type3.Blocks[0].Words[0].Glyphs);
        Assert.Equal(8,glyph.PointCount);
        Assert.Equal((10d,89d,true,false),glyph.GetPoint(4));
    }

    [Fact]
    public void A_missing_amount_and_right_aligned_totals_do_not_consume_following_text()
    {
        var doc = DocumentConverter.Convert(Pdf("", """
            BT /F1 10 Tf 10 100 Td (Item) Tj 100 0 Td (Amount) Tj
            -100 -18 Td (First) Tj 125 0 Td (1) Tj
            -125 -18 Td (Second) Tj
            0 -18 Td (Third) Tj 105 0 Td (12500) Tj
            -105 -18 Td (Notes) Tj ET
            """,""),"sparse.pdf");
        Assert.Equal(["Second",""],doc.Blocks[0].Rows[2]);
        Assert.Equal(["Third","12500"],doc.Blocks[0].Rows[3]);
        Assert.Equal("Notes",doc.Blocks[1].Text);
    }

    [Fact]
    public void Logical_order_groups_spans_and_list_parts_without_reordering_the_paint()
    {
        const string tree = """
            /StructTreeRoot << /RoleMap << /Intro /DocTitle /DocTitle /H2 >>
            /K << /S /Document /Lang (es) /K << /S /Sect /T (Resumen) /Pg 4 0 R /K [
              << /S /Intro /K 3 >>
              << /S /P /K [<< /S /Span /K 9 >> << /S /Link /K 4 >>] >>
              << /S /L /K << /S /LI /K [<< /S /Lbl /K 5 >> << /S /LBody /K << /S /P /K 6 >> >>] >> >>
            ] >> >> >>
            """;
        const string content = """
            /Span << /MCID 4 >> BDC BT /F1 10 Tf 10 710 Td (second) Tj ET EMC
            /Span << /MCID 6 >> BDC BT /F1 10 Tf 40 400 Td (item) Tj ET EMC
            /Span << /MCID 9 >> BDC BT /F1 10 Tf 310 710 Td (first) Tj ET EMC
            /Span << /MCID 5 >> BDC BT /F1 10 Tf 10 400 Td (1.) Tj ET EMC
            /Span << /MCID 3 >> BDC BT /F1 10 Tf 10 350 Td (Heading) Tj ET EMC
            """;
        byte[] file = Pdf("",content,"",catalog:tree);
        var doc = DocumentConverter.Convert(file,"ordered.pdf");
        Assert.Equal("## Heading\n\nfirst second\n\n1. item",doc.ToMarkdown());
        Assert.Equal([BlockKind.Heading, BlockKind.Paragraph, BlockKind.ListItem],doc.Blocks.Select(b => b.Kind));
        Assert.Equal(["Document","Sect","H2","P","Span","Link","L","LI","Lbl","LBody","P"],doc.Structure.Select(n => n.Role));
        Assert.Equal("es",doc.Structure[0].Language);
        Assert.Equal("Resumen",doc.Blocks[1].Structure!.Parent!.Title);
        Assert.Same(doc.Structure[7],doc.Blocks[2].Structure);
        Assert.Equal(0,doc.Blocks[2].ParentIndex);
        Assert.Equal(["Heading"],Assert.Single(doc.Chunk()).Headings);
        Assert.Equal(["second","item","first","1.","Heading"],doc.Blocks.SelectMany(b => b.Words).OrderBy(w => w.Paint!.Value.Order).Select(w => w.Text));
        Assert.Equal(doc.Blocks.Select(b => b.Text),DocumentConverter.ReadPdfPages(file).First().Blocks.Select(b => b.Text));
        var copy = DocumentConverter.Convert(Encoding.UTF8.GetBytes(doc.ToJson(true)),"doc.json");
        Assert.Equal(doc.ToMarkdown(),copy.ToMarkdown());
        Assert.Same(copy.Structure[1],copy.Blocks[0].Structure!.Parent);
        Assert.Same(copy.Structure[7],copy.MoveBlock(2,1).Blocks[1].Structure);
        Assert.DoesNotContain("\"structure\"",doc.ToJson());
    }

    [Fact]
    public void Tagged_figure_uses_alt_and_form_mcids_are_scoped_to_the_stream()
    {
        const string tree = """
            /StructTreeRoot << /K << /S /Document /Pg 4 0 R /K [
                << /S /P /K << /Type /MCR /Stm 10 0 R /MCID 0 >> >>
                << /S /Figure /Alt (Chart) /K 1 >>
                << /S /Caption /K 0 >>
            ] >> >>
            """;
        const string content = """
            /Span << /MCID 0 >> BDC BT 10 600 Td (Caption) Tj ET EMC
            /Figure << /MCID 1 >> BDC q 30 0 0 10 15 300 cm BI /W 1 /H 1 /BPC 8 /CS /RGB /F /AHx ID ff0000> EI Q EMC
            /Form1 Do
            """;
        const string form = "/Span << /MCID 0 >> BDC BT 10 150 Td (Inside) Tj ET EMC";
        var doc = DocumentConverter.Convert(Pdf("",content,"",resources:"/XObject << /Form1 10 0 R >>",catalog:tree,
            extraObjects: [$"<< /Subtype /Form /Length {form.Length} >>\nstream\n{form}\nendstream"]),"figure.pdf");
        Assert.Equal([BlockKind.Paragraph,BlockKind.Picture,BlockKind.Caption],doc.Blocks.Select(b=>b.Kind));
        Assert.Equal("Inside",doc.Blocks[0].Text);
        Assert.Equal("Chart",doc.Blocks[1].AlternativeText);
        Assert.Contains("![Chart]",doc.ToMarkdown());
        Assert.Equal("Figure",doc.Blocks[1].Structure!.Role);
        Assert.True(doc.Blocks[0].Words[0].Paint!.Value.Order > doc.Blocks[1].Paint!.Value.Order);
    }

    [Fact]
    public void Partial_structure_keeps_untagged_slots_and_stops_at_cycles()
    {
        const string tree = "/StructTreeRoot << /K 10 0 R >>";
        const string content = """
            /P << /MCID 2 >> BDC BT 10 600 Td (Last) Tj ET EMC
            BT 10 500 Td (Middle) Tj ET
            /P << /MCID 1 >> BDC BT 10 400 Td (First) Tj ET EMC
            """;
        var doc = DocumentConverter.Convert(Pdf("",content,"",catalog:tree,extraObjects:[
            "<< /S /Sect /Pg 4 0 R /K [10 0 R 999 0 R << /S /P /K 1 >> << /S /P /K 2 >>] >>"]),"partial.pdf");
        Assert.Equal(["First","Middle","Last"],doc.Blocks.Select(b=>b.Text));
        Assert.Null(doc.Blocks[1].Structure);
        Assert.Equal(3,doc.Structure.Count);
    }

    [Fact]
    public void Parent_tree_resolves_missing_page_and_repeated_ids_on_distinct_pages()
    {
        const string tree = """
            /StructTreeRoot << /K [10 0 R 11 0 R 12 0 R]
                /ParentTree << /Kids [<< /Nums [12 [12 0 R 10 0 R] 45 [11 0 R]] >>] >> >>
            """;
        const string content = "/Span << /MCID 0 >> BDC BT 10 500 Td (Body) Tj ET EMC";
        byte[] file = Pdf(content,content,"/Span << /MCID 1 >> BDC BT 10 200 Td (Title) Tj ET EMC",catalog:tree,
            extraObjects:["<< /S /H1 /K 1 >>","<< /S /Note /K 0 >>","<< /S /P /K 0 >>"],
            pageOne:"/StructParents 12",pageTwo:"/StructParents 45");
        var doc = DocumentConverter.Convert(file,"parents.pdf");
        Assert.Equal(["Title","Body","Body"],doc.Blocks.Select(b=>b.Text));
        Assert.Equal([BlockKind.Heading,BlockKind.Paragraph,BlockKind.Footnote],doc.Blocks.Select(b=>b.Kind));
        Assert.Equal([1,1,2],doc.Blocks.Select(b=>b.PageNumber!.Value));
    }

    [Fact]
    public void Artifact_text_and_images_render_but_do_not_pollute_semantic_content()
    {
        const string content = """
            /Artifact BMC q BT 10 740 Td (Draft) Tj ET
            12 0 0 12 12 700 cm BI /W 1 /H 1 /BPC 8 /CS /RGB /F /AHx ID ff0000> EI Q EMC
            /P << /MCID 0 >> BDC BT 10 650 Td (Body) Tj ET EMC
            """;
        const string tree = "/StructTreeRoot << /K << /S /P /Pg 4 0 R /K 0 >> >>";
        var original = DocumentConverter.Convert(Pdf("",content,"",catalog:tree),"artifacts.pdf");
        foreach (var doc in new[] { original, DocumentConverter.Convert(Encoding.UTF8.GetBytes(original.ToJson(true)),"copy.json") })
        {
            Assert.Equal("Body",doc.ToMarkdown());
            Assert.Equal("Body",Assert.Single(doc.Chunk()).Text);
            Assert.Equal("Draft",Assert.Single(doc.Pages[0].ArtifactWords).Text);
            var image = Assert.Single(doc.Pages[0].ArtifactPictures);
            Assert.Equal(0,image.ImageIndex);
            Assert.True(image.Paint!.Value.Order < doc.Blocks[0].Words[0].Paint!.Value.Order);
        }
    }

    [Fact]
    public void Structure_substitution_spanning_multiple_ids_occurs_once_in_logical_order()
    {
        const string tree = """
            /StructTreeRoot << /K << /S /P /Pg 4 0 R /K [
              << /S /Span /ActualText (Word) /K [4 2] >> << /S /Span /K 0 >>] >> >>
            """;
        const string content = """
            /Span << /MCID 2 >> BDC BT 35 600 Td (rd) Tj ET EMC
            /Span << /MCID 0 >> BDC BT 55 600 Td (after) Tj ET EMC
            /Span << /MCID 4 >> BDC BT 10 600 Td (Wo) Tj ET EMC
            """;
        var block = Assert.Single(DocumentConverter.Convert(Pdf("",content,"",catalog:tree),"multi.pdf").Blocks);
        Assert.Equal("Word after",block.Text);
        Assert.Equal(["Wo","rd","after"],block.Words.Select(w=>w.Text));
    }

    [Fact]
    public void Ambiguous_ids_fall_back_to_geometry_and_malformed_json_cannot_invent_parents()
    {
        const string tree = "/StructTreeRoot << /K << /S /Sect /Pg 4 0 R /K [<< /S /H1 /K 8 >> << /S /Note /K 8 >>] >> >>";
        const string text = "/Span << /MCID 8 >> BDC BT 10 410 Td (Unclear) Tj ET EMC";
        var doc = DocumentConverter.Convert(Pdf("",text,"",catalog:tree),"conflict.pdf");
        Assert.Null(Assert.Single(doc.Blocks).Structure);
        Assert.Equal(BlockKind.Paragraph,doc.Blocks[0].Kind);
        string json = doc.ToJson(true).Replace("\"parent\":0","\"parent\":1");
        Assert.Throws<InvalidDataException>(()=>DocumentConverter.Convert(Encoding.UTF8.GetBytes(json),"bad.json"));
    }

    [Fact]
    public void Generic_heading_levels_follow_nested_sections_and_inline_fragments_keep_word_boundaries()
    {
        const string tree = """
            /StructTreeRoot << /K << /S /Sect /Pg 4 0 R /K [
              << /S /H /K 1 >> << /S /Sect /K [<< /S /H /K 2 >> << /S /P /K [3 4 5] >>] >>
            ] >> >>
            """;
        const string content = """
            /Span << /MCID 1 >> BDC BT 10 740 Td (One) Tj ET EMC
            /Span << /MCID 2 >> BDC BT 10 600 Td (Two) Tj ET EMC
            BT /F1 14 Tf 10 300 Td /Span << /MCID 3 >> BDC (Doc) Tj EMC
            /Span << /MCID 4 >> BDC (ling ) Tj EMC /Span << /MCID 5 >> BDC (test) Tj EMC ET
            """;
        var doc = DocumentConverter.Convert(Pdf("",content,"",catalog:tree),"nested.pdf");
        Assert.Equal("# One\n\n## Two\n\nDocling test",doc.ToMarkdown());
        Assert.Equal(["One","Two"],Assert.Single(doc.Chunk()).Headings);
        Assert.Equal(1,doc.Blocks[2].ParentIndex);
    }

    [Fact]
    public void Structure_tree_resolves_named_properties_role_aliases_and_page_scoped_mcid()
    {
        const string tree = """
            /StructTreeRoot << /RoleMap << /TitleAlias /H3 >>
            /K [<< /S /TitleAlias /Pg 4 0 R /K [<< /S /Span /ActualText (Logical) /K 7 >>] >>
                << /S /Caption /K << /Type /MCR /Pg 3 0 R /MCID 7 >> >>] >>
            """;
        var doc = DocumentConverter.Convert(Pdf("/Span << /MCID 7 >> BDC BT /F1 10 Tf 10 650 Td (Photo) Tj ET EMC",
            "/Span /MC0 BDC BT /F1 10 Tf 10 700 Td (Painted) Tj ET EMC","",
            resources:"/Properties << /MC0 << /MCID 7 >> >>",catalog:tree),"structure.pdf");
        Assert.Equal(3,doc.Blocks[0].HeadingLevel);
        Assert.Equal("Logical",doc.Blocks[0].Text);
        Assert.Equal("Painted",doc.Blocks[0].Words[0].Text);
        Assert.Equal(BlockKind.Caption,doc.Blocks[1].Kind);
    }

    [Fact]
    public void Page_iteration_is_lazy_retains_previous_results_and_honors_cancellation()
    {
        var bytes = Pdf("BT (second) Tj ET","BT (first) Tj ET","");
        using var token = new CancellationTokenSource();
        using var pages = DocumentConverter.ReadPdfPages(bytes,cancellationToken:token.Token).GetEnumerator();
        Assert.True(pages.MoveNext());
        Assert.Equal("first",Assert.Single(pages.Current.Blocks).Text);
        token.Cancel();
        Assert.Throws<OperationCanceledException>(() => pages.MoveNext());
        var all = DocumentConverter.ReadPdfPages(bytes).ToArray();
        Assert.Equal([1,2],all.Select(p => p.Page.Number));
        Assert.Equal(["first","second"],all.Select(p => Assert.Single(p.Blocks).Text));
        Assert.Throws<InvalidDataException>(() => DocumentConverter.ReadPdfPages(bytes,1).ToArray());
        var broken = Pdf("BT /Bad 12 Tf (invalid) Tj ET","BT (ok) Tj ET","",
            resources:"/Font << /Bad 10 0 R >>",extraObjects:["<< /Subtype /Type0 /Encoding /Identity-H >>"]);
        Assert.Equal("ok",Assert.Single(DocumentConverter.ReadPdfPages(broken).First().Blocks).Text);
        Assert.Throws<NotSupportedException>(() => DocumentConverter.ReadPdfPages(broken).ToArray());
    }

    [Fact]
    public void Irreversible_97_and_color_transform_are_within_one_level_of_OpenJpeg()
    {
        var raw = Convert.FromBase64String("AAAADGpQICANCocKAAAAFGZ0eXBqcDIgAAAAAGpwMiAAAAAtanAyaAAAABZpaGRyAAAABwAAAAkAAwcHAAAAAAAPY29scgEAAAAAABAAAAGranAyY/9P/1EALwAAAAAACQAAAAcAAAAAAAAAAAAAAAkAAAAHAAAAAAAAAAAAAwcBAQcBAQcBAf9SAAwAAAABAQIEBAAA/1wAEUJfUlAFUAVQR1fTV9NXYv9kACUAAUNyZWF0ZWQgYnkgT3BlbkpQRUcgdmVyc2lvbiAyLjUuNP+QAAoAAAAAASYAAf+Tw/AIEoC95pDHigvB9oOAFNPWKpt1f8D6gcANsHJWXk4/x+AND7QiPwBgBn4UHFwjDB1vGU5vvTcGdWl1gS/D7QWH2g8H1AoFFk6RXxL84FWG98cNyIoAP8PtBYfaDw+0FA03keJ1BEwo4BSTDw1IBRN/x+AlD7RCH2hwGel6zU3TPaurTbf9TFxgQzxDJTZUdckaDbRnAzNCQvY6GwtigMP2muSDCKaHf1CPw+0Rh9ofD7Q4IxT8KJ700GgGa/YEQzO94FEG6a7fhu+U3f8NxzZHhzEUqXx4FBe5e9fOUanTn8PtEYPqD4faGg9I4t/4AyZ+uL1GBLpyZYI/DDCTd45Q69p2QSv2yAs7FjYWwEQw3z/aCg3Ry//Z");
        var reference = Convert.FromBase64String("Fyg5SVxrfY6fr8HX6PkKHCw9Tl9xgZaousrb7P4PHzBBV2h5iputvc7e7wEWKDlKWm19jp6vwtfp+QoaKz1NX3GBl6i5ytvr/Q4fMEJYaHmKm6y8zt/wARcoOUpbbH2Pn7DC1+j5ChstPU9fcIGXqLnK2+z9Dh8wQVdoeYqcrL3O3/AAFyg6SltsfY6fsMHY6PkKGys9TV9wgJeoucnb7P0OHzBBV2l5ipqrvc7e8AEWKDlKWmx+jqCwwNfo");
        var doc = DocumentConverter.Convert(Pdf("","/Pic Do","",resources:"/XObject << /Pic 10 0 R >>",
            extraObjects:[$"<< /Subtype /Image /Width 9 /Height 7 /Filter /JPXDecode /Length {raw.Length} >>\nstream\n{Encoding.Latin1.GetString(raw)}\nendstream"]), "lossy.pdf");
        var png = Assert.IsType<DocumentImage>(Assert.Single(doc.Images).DecodeJpeg2000()).Bytes.ToArray();
        using var z = new ZLibStream(new MemoryStream(png,41,BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(33))),CompressionMode.Decompress);
        for (int i = 0; i < reference.Length; i++)
        {
            if (i%27 == 0) Assert.Equal(0,z.ReadByte());
            Assert.InRange(Math.Abs(z.ReadByte()-reference[i]),0,1);
        }
    }

    private static byte[] WaveletFixture(string name) =>
        File.ReadAllBytes(Path.Combine(LocalizationTests.FindRoot(),"tools/e2e/docling/fixtures/jpeg2000",name));

    private static DocumentImage WaveletImage(byte[] data,int width,int height)
    {
        var doc = DocumentConverter.Convert(Pdf("","/Pic Do","",resources:"/XObject << /Pic 10 0 R >>",
            extraObjects:[$"<< /Subtype /Image /Width {width} /Height {height} /Filter /JPXDecode /Length {data.Length} >>\nstream\n{Encoding.Latin1.GetString(data)}\nendstream"]), "wavelet.pdf");
        return Assert.Single(doc.Images);
    }

    private static byte[] WaveletPixels(byte[] data,int width,int height,int channels)
    {
        var image = WaveletImage(data,width,height);
        var png = Assert.IsType<DocumentImage>(image.DecodeJpeg2000()).Bytes.ToArray();
        Assert.Equal(data,image.Bytes.ToArray());
        Assert.Equal(width,BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16)));
        Assert.Equal(height,BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20)));
        Assert.Equal(channels == 1 ? 0 : 2,png[25]);
        using var z = new ZLibStream(new MemoryStream(png,41,BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(33))),CompressionMode.Decompress);
        var pixels = new byte[width*height*channels];
        for (int y = 0; y < height; y++)
        {
            Assert.Equal(0,z.ReadByte());
            z.ReadExactly(pixels.AsSpan(y*width*channels,width*channels));
        }
        Assert.Equal(-1,z.ReadByte());
        return pixels;
    }

    [Theory]
    [InlineData("small.j2c",7,5,1)]
    [InlineData("outer.j2c",129,65,1)]
    [InlineData("smallblocks.j2c",41,29,1)]
    [InlineData("rgb.jp2",17,12,3)]
    [InlineData("rpcl.jp2",35,33,3)]
    [InlineData("pcrl.jp2",43,29,3)]
    [InlineData("cprl.jp2",17,12,3)]
    public void Jpx_tiles_and_quality_layers_recover_the_source_samples(string name,int width,int height,int channels)
    {
        byte[] pixels = WaveletPixels(WaveletFixture(name),width,height,channels);
        for (int i = 0; i < pixels.Length; i++) Assert.Equal((17*i+5*(i/11)+23)%256,pixels[i]);
    }

    [Fact]
    public void Irreversible_color_tiles_are_within_one_level_of_OpenJpeg()
    {
        var pixels = WaveletPixels(WaveletFixture("tinyLossy.jp2"),15,15,3);
        var expected = WaveletFixture("tinyLossy.rgb");
        Assert.Equal(pixels.Length,expected.Length);
        for (int i = 0; i < pixels.Length; i++) Assert.InRange(Math.Abs(pixels[i]-expected[i]),0,1);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Subsampled_sycc_uses_the_last_chroma_sample_on_odd_edges(int vertical)
    {
        var pixels = WaveletPixels(WaveletFixture($"sycc{vertical}.jp2"),9,7,3);
        for (int y = 0; y < 7; y++)
        for (int x = 0; x < 9; x++)
        {
            int i = y*9+x, k = y/vertical*5+x/2;
            int luma = 64+32*(i%4), cb = 16*(k%5-2), cr = 8*(k%7-3);
            Assert.Equal(luma+(int)(1.402*cr),pixels[3*i]);
            Assert.Equal(luma-(int)(.344*cb+.714*cr),pixels[3*i+1]);
            Assert.Equal(luma+(int)(1.772*cb),pixels[3*i+2]);
        }
    }

    [Fact]
    public void Tile_identifiers_control_placement_and_invalid_segments_keep_original_bytes()
    {
        var data = WaveletFixture("small.j2c");
        int a = data.AsSpan().IndexOf((ReadOnlySpan<byte>)[255,144]);
        int b = a+BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(a+6));
        int c = b+BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(b+6));
        byte[] reordered = [..data[..a],..data[b..c],..data[a..b],..data[c..]];
        Assert.Equal(WaveletPixels(data,7,5,1),WaveletPixels(reordered,7,5,1));
        var duplicate = data.ToArray();
        duplicate[b+5] = 0;
        var oversized = data.ToArray();
        BinaryPrimitives.WriteInt32BigEndian(oversized.AsSpan(a+6),int.MaxValue);
        var truncated = data[..c].Concat(new byte[] {255,217}).ToArray();
        var layers = data.ToArray();
        int cod = layers.AsSpan().IndexOf((ReadOnlySpan<byte>)[255,82]);
        layers[cod+7] = 255;
        foreach (var broken in new[] {duplicate,oversized,truncated,layers})
        {
            var image = WaveletImage(broken,7,5);
            Assert.Null(image.DecodeJpeg2000());
            Assert.Equal(broken,image.Bytes.ToArray());
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Jbig2_halftones_recover_four_gray_planes_and_sixteen_patterns(bool mmr)
    {
        // T.88 Annex H, segments 5/6 and 12/13. Move the region to the origin and compare with Poppler.
        var data = Convert.FromHexString(mmr
            ? MmrPatterns
            : "0000000C1001020000001C0604040000000F90716B6D99A7AA497DF2E5481FDC68BC6E40BBFFAC0000000D17"+
              "200C020000003E00000020000000240000000000000000000200000008000000090000000000000000040000"+
              "0087CB821E66A414EB3C4A15FACCD6F3B16F4CEDBFA7BFFFAC");
        var doc = DocumentConverter.Convert(Jbig2Pdf(data,32,36),"halftone.pdf");
        var png = Assert.Single(doc.Images).Bytes.ToArray();
        using var z = new ZLibStream(new MemoryStream(png,41,BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(33))),CompressionMode.Decompress);
        var expected = Convert.FromHexString(
            "00000222026666ee00026666000000040000222226666eee002666670000004400022226"+
            "6666eeee0266667f0000044400222266666eeeee266667ff000044460222266666eeeeef"+
            "66667fff000444662222666e6eeeeeff6667ffff00444666222666efeeeeefff667fffff"+
            "0444666622666effeeeeffff67ffffff444666672666efffeeefffff7fffffff4466667f");
        foreach (var row in expected.Chunk(4))
        {
            Assert.Equal(0,z.ReadByte());
            foreach (byte value in row)
                for (int i = 7; i >= 0; i--) Assert.Equal((value & (1<<i)) != 0 ? 0 : 255,z.ReadByte());
        }
    }

    private static byte[] Jbig2Pdf(byte[] data,int width,int height) =>
        Pdf("","/Pic Do","BT /F1 12 Tf (Readable) Tj ET",resources:"/XObject << /Pic 10 0 R >>",
            extraObjects:[$"<< /Subtype /Image /ColorSpace /DeviceGray /Width {width} /Height {height} /BitsPerComponent 1 /Filter /JBIG2Decode /Length {data.Length} >>\nstream\n{Encoding.Latin1.GetString(data)}\nendstream"]);

    [Fact]
    public void Jbig2_transposed_strips_advance_by_glyph_height()
    {
        var data = Convert.FromHexString(HuffmanGlyph);
        data[53] = 8; // Eight rows for two 8x4 glyphs
        data[64] = 0x51; // Top left, transposed
        data[70] = 2;
        data[90] = 2; // Delta S of 1, then symbol 0
        var doc = DocumentConverter.Convert(Jbig2Pdf(data,8,8),"vertical.pdf");
        var png = Assert.Single(doc.Images).Bytes.ToArray();
        using var z = new ZLibStream(new MemoryStream(png,41,BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(33))),CompressionMode.Decompress);
        foreach (byte bits in new byte[] {0x3c,0x3c,0x78,0x1c,0x3c,0x3c,0x78,0x1c})
        {
            Assert.Equal(0,z.ReadByte());
            for (int i = 7; i >= 0; i--) Assert.Equal((bits & (1<<i)) != 0 ? 0 : 255,z.ReadByte());
        }
    }

    [Theory]
    [InlineData(false,12,9)] // Unsupported custom table
    [InlineData(false,23,247)] // MMR size exceeds the dictionary
    [InlineData(false,33,128)] // Invalid export count
    [InlineData(false,72,17)] // Three one-bit codes
    [InlineData(false,90,20)] // Unassigned symbol code
    [InlineData(true,14,127)] // Excessive pattern count
    [InlineData(true,62,7)] // Missing dictionary
    [InlineData(true,86,127)] // Excessive grid width
    [InlineData(true,154,0)] // Corrupt end of final plane
    public void Invalid_jbig2_segments_leave_surrounding_pdf_text_readable(bool patterns,int offset,byte replacement)
    {
        var data = Convert.FromHexString(patterns ? MmrPatterns : HuffmanGlyph);
        data[offset] = replacement;
        var doc = DocumentConverter.Convert(Jbig2Pdf(data,32,36),"broken.pdf");
        Assert.Empty(doc.Images);
        Assert.Contains("Readable",doc.ToMarkdown());
    }

    [Fact]
    public void Jbig2_aggregates_refined_symbols_and_resizes_the_third_instance()
    {
        // T.88 Annex H, segments 16–18. Reuse an imported glyph, then reference a new glyph in the same class.
        AssertJbig2Pixels(
            "0000001000010000000016080002FF00000001000000014FE78D681B142F3FFFAC00000011002110030000"+
            "0020080202FFFFFFFFFF00000003000000024FE9D7D590C3B526A7FB6D14983FFFAC000000120720110300"+
            "00002500000025000000080000000000000000008C1200000004A95C8BF4C37D966A28E5768FFFAC",
            37,8,"7878f0f0f08404880908807c88f90080848909008484f10908787c80f8f000008000000000800000");
    }

    private static void AssertJbig2Pixels(string encoded,int width,int height,string expected)
    {
        var doc = DocumentConverter.Convert(Jbig2Pdf(Convert.FromHexString(encoded),width,height),"refined.pdf");
        var png = Assert.Single(doc.Images).Bytes.ToArray();
        using var z = new ZLibStream(new MemoryStream(png,41,BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(33))),CompressionMode.Decompress);
        int stride = (width+7)/8;
        var pixels = new byte[stride*height];
        for (int y = 0; y < height; y++)
        {
            Assert.Equal(0,z.ReadByte());
            for (int x = 0; x < width; x++)
            {
                int sample = z.ReadByte();
                Assert.True(sample is 0 or 255);
                if (sample == 0) pixels[y*stride+x/8] |= (byte)(128>>(x%8));
            }
        }
        Assert.Equal(expected,Convert.ToHexStringLower(pixels));
    }

    [Theory]
    [InlineData(4,0,188)]
    [InlineData(2,0,128)]
    [InlineData(2,1,128)]
    [InlineData(4,1,128)]
    [InlineData(4,2,255)]
    public void Jpx_alpha_survives_extended_json_and_unpremultiplies_before_compositing(int components,int mask,int intensity)
    {
        // Empty packets decode to the midpoint of each unsigned plane.
        string siz = (38+3*components).ToString("X4");
        var raw = Convert.FromHexString("ff4fff51"+siz+"00000000000100000001000000000000000000000001000000010000000000000000000"+
            components+string.Concat(Enumerable.Repeat("070101",components))+
            "ff52000c00000001000004040001ff5c00044040ff90000a0000000000000001ff93"+new string('0',2*components)+"ffd9");
        if (mask == 0)
        {
            // JP2 header with CDEF: the last channel is straight opacity.
            byte[] profile = components == 4 ? [0,0,0,0,.."colr"u8,2,0,0,..LinearProfile()] : [];
            if (profile.Length > 0) BinaryPrimitives.WriteInt32BigEndian(profile,profile.Length);
            raw = [..Convert.FromHexString("0000000c6a5020200d0a870a000000006a703268"),..profile,
                ..Convert.FromHexString("00000010636465660001000000010000"),0,0,0,0,.."jp2c"u8,..raw];
            raw[31+profile.Length] = (byte)(components-1);
            BinaryPrimitives.WriteInt32BigEndian(raw.AsSpan(12),24+profile.Length);
            BinaryPrimitives.WriteInt32BigEndian(raw.AsSpan(36+profile.Length),raw.Length-36-profile.Length);
        }
        var doc = DocumentConverter.Convert(Pdf("","/Pic Do","",resources:"/XObject << /Pic 10 0 R >>",
            extraObjects:[$"<< /Subtype /Image /Width 1 /Height 1 /SMaskInData {mask} /Filter /JPXDecode /Length {raw.Length} >>\nstream\n{Encoding.Latin1.GetString(raw)}\nendstream"]),"alpha.pdf");
        foreach (var model in new[] { doc,DocumentConverter.Convert(Encoding.UTF8.GetBytes(doc.ToJson(true)),"alpha.json") })
        {
            var png = Assert.IsType<DocumentImage>(Assert.Single(model.Images).DecodeJpeg2000()).Bytes.ToArray();
            Assert.Equal(6,png[25]);
            using var z = new ZLibStream(new MemoryStream(png,41,BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(33))),CompressionMode.Decompress);
            Assert.Equal(0,z.ReadByte());
            for (int c = 0; c < 3; c++) Assert.Equal(intensity,z.ReadByte());
            Assert.Equal(128,z.ReadByte());
        }
    }

    [Fact]
    public void Jbig2_custom_bitmap_size_table_matches_standard_table_A()
    {
        // T.88 B.2 example for table A, referenced before the glyph dictionary.
        const string table = "000000003500000000000d42000000000001011049238180";
        string glyph = GlyphDictionary.Replace("00000001000101000000170001","0000000100200001000000170041");
        AssertJbig2Pixels(table+glyph+RefinedGlyph[GlyphDictionary.Length..],8,4,"40242a4e");
    }

    [Fact]
    public void Jbig2_retained_refinement_statistics_are_available_to_following_dictionaries()
    {
        const string first = "00000002002001010000001712030000000100000001e1d420e04fe9d7d590ffacfc21";
        string second = first.Replace("0000000200200101000000171203","0000000300200201000000171103");
        string text = "0000000407200201"+RefinedGlyph[(GlyphDictionary.Length+first.Length+16)..];
        AssertJbig2Pixels(GlyphDictionary+first+second+text,8,4,"40242a4e");
    }

    [Fact]
    public void Transparent_tile_composites_overlapping_marks_and_keeps_alpha_in_json()
    {
        const string ops = "/Fade gs 1 0 0 rg 0 0 6 8 re f 0 0 1 rg 4 0 4 8 re f";
        var doc = DocumentConverter.Convert(Pdf("","/Pattern cs /Tile scn 0 0 20 8 re f","",
            resources:"/Pattern << /Tile 10 0 R >>",
            extraObjects:[$"<< /PatternType 1 /PaintType 1 /TilingType 1 /XStep 10 /YStep 8 /BBox [0 0 8 8] /Resources << /ExtGState << /Fade << /ca .5 >> >> >> /Length {ops.Length} >>\nstream\n{ops}\nendstream"]),"pattern.pdf");
        foreach (var model in new[] { doc,DocumentConverter.Convert(Encoding.UTF8.GetBytes(doc.ToJson(true)),"pattern.json") })
        {
            var row = model.RenderPage(1,region:new PageRegion(0,790,20,1)).Pixels;
            Assert.True(row.Slice(4,4).SequenceEqual((ReadOnlySpan<byte>)[255,127,127,255]));
            Assert.True(row.Slice(20,4).SequenceEqual((ReadOnlySpan<byte>)[128,64,191,255]));
            Assert.Equal(255,row[36]);
            Assert.True(row[..40].SequenceEqual(row[40..]));
        }
    }

    [Fact]
    public void Saved_pdf_reopens_with_unicode_updated_appearance_and_two_revisions()
    {
        var input = Pdf("","BT (body) Tj ET","",catalog:"/AcroForm << /Fields [10 0 R 11 0 R 12 0 R] >>",
            pageOne:"/Annots [<< /Subtype /Widget /Parent 10 0 R /Rect [20 20 300 44] /AP << /N 13 0 R >> >> 11 0 R 12 0 R]",
            extraObjects:["<< /FT /Tx /T (name) /V (Ana) >>",
                "<< /Subtype /Widget /Rect [20 50 130 72] /T (country) /FT /Ch /Ff 131072 /Opt [[(gb) (UK)] [(es) (Spain)]] /V (gb) /I [0] >>",
                "<< /Subtype /Widget /Rect [20 90 40 110] /T (ok) /FT /Btn /AS /Off /V /Off >>",
                "<< /BBox [0 0 40 20] /Length 0 >>\nstream\n\nendstream"]);
        var original = input.ToArray();
        const string name = "María (王)\\ >>> /V (other)";
        var saved = DocumentConverter.WritePdfFields(input,new Dictionary<string,string>
            { ["name"]=name, ["country"]="es", ["ok"]="Yes" });
        Assert.Equal(original,input);
        Assert.True(saved.AsSpan().StartsWith(original));
        var doc = DocumentConverter.Convert(saved,"saved.pdf");
        Assert.Equal(1,doc.PdfUpdateCount);
        Assert.Equal([name,"es","Yes"],doc.PdfFields.Select(f => f.Value));
        Assert.Contains(doc.Pages[0].ArtifactWords,w=>w.Text=="María");
        Assert.Contains(doc.Pages[0].ArtifactWords,w=>w.Text=="Spain");
        Assert.Contains("/AS /Yes",Encoding.Latin1.GetString(saved.AsSpan(original.Length)));
        var next = DocumentConverter.WritePdfFields(saved,new Dictionary<string,string> { ["name"]="Bob" });
        var reopened = DocumentConverter.Convert(next,"second.pdf");
        Assert.Equal(2,reopened.PdfUpdateCount);
        Assert.Equal(["Bob","es","Yes"],reopened.PdfFields.Select(f => f.Value));
        Assert.Equal("body",Assert.Single(reopened.Blocks).Text);
        Assert.Throws<ArgumentException>(() => DocumentConverter.WritePdfFields(input,new Dictionary<string,string> { ["ok"]="No" }));
    }

    [Theory]
    [InlineData("/XFA 12 0 R","<< >>")]
    [InlineData("","<< /FT /Sig /T (sig) /V << /Type /Sig >> >>")]
    public void Saving_rejects_signed_and_xfa_sources(string extra,string signature)
    {
        var pdf = Pdf("","","",catalog:$"/AcroForm << /Fields [10 0 R 11 0 R] {extra} >>",
            extraObjects:["<< /FT /Tx /T (name) >>",signature,"<< >>"]);
        Assert.Throws<NotSupportedException>(() => DocumentConverter.WritePdfFields(pdf,new Dictionary<string,string> { ["name"]="Test" }));
    }

    [Fact]
    public void Field_edits_rebuild_the_snapshot_and_reject_read_only_unknown_or_password_values()
    {
        var bytes = Pdf("","BT (body) Tj ET","",catalog:"/AcroForm << /Fields [10 0 R 11 0 R 12 0 R 13 0 R 14 0 R] >>",
            pageOne:"/Annots [10 0 R 11 0 R 12 0 R]",extraObjects:[
            "<< /Subtype /Widget /Rect [20 20 100 40] /T (name) /FT /Tx /MaxLen 6 /V (Ana) >>",
            "<< /Subtype /Widget /Rect [20 60 100 80] /T (code) /FT /Ch /Ff 131072 /Opt [[(us) (America)] [(es) (Spain)]] /V (us) >>",
            "<< /Subtype /Widget /Rect [20 100 40 120] /T (ok) /FT /Btn /AS /Off /V /Off >>",
            "<< /T (fixed) /FT /Tx /Ff 1 /V (Locked) >>", "<< /T (password) /FT /Tx /Ff 8192 /V (Secret) >>"]);
        var original = bytes.ToArray();
        var doc = DocumentConverter.ConvertPdfWithFields(bytes,"fields.pdf",new Dictionary<string,string>
            { ["name"]="María",["code"]="es",["ok"]="Yes" });
        Assert.Equal(["name","code","ok"],doc.PdfFields.Select(f => f.Name));
        Assert.Equal("Spain",doc.PdfFields[1].Options["es"]);
        Assert.Equal(["María","Spain"],doc.Pages[0].ArtifactWords.Select(w=>w.Text));
        Assert.Equal(2,doc.Pages[0].Shapes.Count);
        Assert.Equal("María",doc.Metadata["form.name"]);
        Assert.Equal("body",Assert.Single(doc.Blocks).Text);
        Assert.Equal(original,bytes);
        Assert.DoesNotContain("Secret",doc.ToJson(true));
        foreach (var key in new[] {"fixed","password","unknown","name","code","ok"})
            Assert.Throws<ArgumentException>(() => DocumentConverter.ConvertPdfWithFields(bytes,"fields.pdf",
                new Dictionary<string,string> { [key]="invalid" }));
    }

    [Fact]
    public void Rtl_widget_preserves_logical_value_and_positions_numbers_left_to_right()
    {
        var bytes = Pdf("","","",catalog:"/AcroForm << /Fields [10 0 R] >>",pageOne:"/Annots [10 0 R]",
            extraObjects:["<< /Subtype /Widget /Rect [20 20 240 40] /T (name) /FT /Tx >>"]);
        var doc = DocumentConverter.ConvertPdfWithFields(bytes,"rtl.pdf",new Dictionary<string,string> { ["name"]="אב 123 CD" });
        Assert.Equal("אב 123 CD",Assert.Single(doc.PdfFields).Value);
        Assert.Equal(["CD","123","בא"],doc.Pages[0].ArtifactWords.Select(w=>w.Text));
        var amount = DocumentConverter.ConvertPdfWithFields(bytes,"rtl.pdf",new Dictionary<string,string> { ["name"]="אב $12.30 10:45" });
        Assert.Equal(["10:45","$12.30","בא"],amount.Pages[0].ArtifactWords.Select(w=>w.Text));
    }

    [Fact]
    public void Dynamic_xfa_flows_repeating_rows_across_pages_without_evaluating_scripts()
    {
        const string packet = """
            <xdp><template><subform name="root" layout="tb">
              <pageSet><pageArea><medium short="5in" long="6in"/></pageArea></pageSet>
              <subform name="row" layout="tb"><occur min="0" max="-1"/>
                <field name="name" h="3in"><ui><textEdit/></ui></field>
                <field name="secret"><ui><passwordEdit/></ui></field>
              </subform>
            </subform></template>
            <datasets><data><root><row><name>A</name><secret>secret</secret></row><row><name>B</name></row></root></data></datasets></xdp>
            """;
        var pdf = Pdf("","BT (placeholder) Tj ET","",catalog:"/NeedsRendering true /AcroForm << /XFA 10 0 R >>",
            extraObjects:[$"<< /Length {packet.Length} >>\nstream\n{packet}\nendstream"]);
        var doc = DocumentConverter.ConvertPdfWithFields(pdf,"flow.pdf",new Dictionary<string,string> { ["root[0].row[1].name[0]"]="C" });
        Assert.Equal("top-to-bottom",doc.Metadata["xfa.layout"]);
        Assert.Equal(["A","C"],doc.PdfFields.Select(f => f.Value));
        Assert.Equal(["A","C"],doc.Pages.Select(p => Assert.Single(p.ArtifactWords).Text));
        Assert.All(doc.Pages,p => Assert.Equal(360,p.Width));
        Assert.DoesNotContain("secret",doc.ToJson(true));
    }

    [Fact]
    public void Positioned_xfa_maps_bindings_draws_captions_choices_and_checkbox_values()
    {
        const string packet = """
            <xdp><template><subform name="form" layout="position">
              <pageSet><pageArea><medium short="400pt" long="500pt"/><contentArea x="10pt" y="12pt" w="370pt" h="460pt"/></pageArea></pageSet>
              <draw x="1in" y="10pt" w="160pt" h="20pt"><value><text>Invoice</text></value></draw>
              <field name="client" x="30pt" y="50pt" w="220pt" h="24pt"><bind ref="$record.invoice.client"/>
                <caption reserve="60pt"><value><text>Name</text></value></caption><ui><textEdit/></ui></field>
              <field name="city" x="30pt" y="90pt" w="100pt"><ui><choiceList/></ui><value><text>m</text></value>
                <items><text>Madrid</text><text>Toledo</text></items><items save="1"><text>m</text><text>t</text></items></field>
              <field name="paid" x="30pt" y="120pt" w="20pt"><ui><checkButton/></ui><value><integer>1</integer></value></field>
            </subform></template><datasets><data><invoice><client>Ana</client></invoice></data></datasets></xdp>
            """;
        var pdf = Pdf("","","",catalog:"/NeedsRendering true /AcroForm << /XFA 10 0 R >>",
            extraObjects:[$"<< /Length {packet.Length} >>\nstream\n{packet}\nendstream"]);
        var doc = DocumentConverter.Convert(pdf,"form.pdf");
        Assert.Equal("positioned",doc.Metadata["xfa.layout"]);
        Assert.Equal(["Ana","m","Yes"],doc.PdfFields.Select(f => f.Value));
        Assert.Equal(["text","choice","checkbox"],doc.PdfFields.Select(f => f.Kind));
        var page = Assert.Single(doc.Pages);
        Assert.Equal(["Invoice","Name","Ana","Madrid"],page.ArtifactWords.Select(w=>w.Text));
        Assert.Equal(84,page.ArtifactWords[0].Box.Left,3);
        Assert.Equal(102,page.ArtifactWords[2].Box.Left,3);
        var edited = DocumentConverter.ConvertPdfWithFields(pdf,"form.pdf",new Dictionary<string,string>
            { ["form[0].city[0]"]="t", ["form[0].paid[0]"]="Off" });
        Assert.Equal("Toledo",edited.Pages[0].ArtifactWords.Last().Text);
        Assert.Equal(edited.Pages[0].Shapes.Count+2,page.Shapes.Count);
    }

    [Fact]
    public void Horizontal_xfa_wraps_labels_and_honors_explicit_page_breaks()
    {
        const string packet = """
            <xdp><template><subform layout="tb">
              <subform layout="lr-tb" w="200pt"><breakAfter targetType="pageArea"/>
                <field name="a" w="90pt"><value><text>Left</text></value></field>
                <field name="b" w="90pt"><value><text>Right</text></value></field>
                <field name="c" w="90pt"><value><text>Below</text></value></field>
              </subform><field name="d"><value><text>Next</text></value></field>
            </subform></template></xdp>
            """;
        var pdf = Pdf("","","",catalog:"/NeedsRendering true /AcroForm << /XFA 10 0 R >>",
            extraObjects:[$"<< /Length {packet.Length} >>\nstream\n{packet}\nendstream"]);
        var doc = DocumentConverter.Convert(pdf,"flow.pdf");
        Assert.Equal(2,doc.Pages.Count);
        var words = doc.Pages[0].ArtifactWords;
        Assert.Equal(90,words[1].Box.Left-words[0].Box.Left,3);
        Assert.Equal(22,words[2].Box.Top-words[0].Box.Top,3);
        Assert.Equal("Next",Assert.Single(doc.Pages[1].ArtifactWords).Text);
    }

    [Fact]
    public void Xfa_scopes_resolve_nested_repeats_and_bound_records_without_exposing_unbound_data()
    {
        var input = XfaPdf("""
            <xdp><template><subform name="order" layout="tb">
              <field name="tax"><value><integer>2</integer></value></field>
              <subform name="group" layout="tb"><occur min="0" max="-1"/>
                <subform name="row" layout="tb"><occur min="0" max="-1"/>
                  <field name="qty"/>
                  <field name="gross"><calculate><script>Ref(qty) * tax</script></calculate></field>
                </subform>
              </subform>
              <field name="sum"><calculate><script>Sum($form.order.group[*].row[*].gross)</script></calculate></field>
              <field name="qtyTotal"><calculate><script>Sum($record.order.group[*].row[*].qty)</script></calculate></field>
              <field name="private"><calculate><script>Exists($record.order.secret)</script></calculate></field>
            </subform></template>
            <datasets><data><order><secret>unbound</secret>
              <group><row><qty>3</qty></row><row><qty>4</qty></row></group>
              <group><row><qty>5</qty></row></group>
            </order></data></datasets></xdp>
            """);
        var doc = DocumentConverter.Convert(input,"order.pdf");
        Assert.Equal("24",doc.Metadata["form.order[0].sum[0]"]);
        Assert.Equal("12",doc.Metadata["form.order[0].qtyTotal[0]"]);
        Assert.Equal("0",doc.Metadata["form.order[0].private[0]"]);
        var edited = DocumentConverter.ConvertPdfWithFields(input,"order.pdf",
            new Dictionary<string,string> { ["order[0].group[1].row[0].qty[0]"]="10" });
        Assert.Equal("34",edited.Metadata["form.order[0].sum[0]"]);
        Assert.Equal("17",edited.Metadata["form.order[0].qtyTotal[0]"]);
    }

    [Fact]
    public void Xfa_resolves_descendant_and_relative_references_only_in_their_bound_scope()
    {
        var input = XfaPdf("""
            <xdp><template><subform name="order" layout="tb">
              <subform name="row" layout="tb"><occur max="-1"/><field name="qty"/>
                <field name="prior"><calculate><script>If(Exists(row[-1].qty), row[-1].qty, 0)</script></calculate></field>
              </subform>
              <field name="total"><calculate><script>Sum($form.order..qty[*])</script></calculate></field>
              <field name="count"><calculate><script>Count($record.order..qty[*])</script></calculate></field>
              <field name="unused"><calculate><script>Exists($record.order..secret)</script></calculate></field>
              <field name="ambiguous"><calculate><script>Ref($form.order..qty)</script></calculate></field>
            </subform></template><datasets><data><order><row><qty>4</qty><secret>9</secret></row>
            <row><qty>7</qty></row></order></data></datasets></xdp>
            """);
        var doc = DocumentConverter.Convert(input,"rows.pdf");
        Assert.Equal("4",doc.Metadata["form.order[0].row[1].prior[0]"]);
        Assert.Equal("0",doc.Metadata["form.order[0].row[0].prior[0]"]);
        Assert.Equal("11",doc.Metadata["form.order[0].total[0]"]);
        Assert.Equal("2",doc.Metadata["form.order[0].count[0]"]);
        Assert.Equal("0",doc.Metadata["form.order[0].unused[0]"]);
        Assert.Contains("xfa.unresolved.order[0].ambiguous[0]",doc.Metadata.Keys);
    }

    [Fact]
    public void Xfa_handles_local_javascript_assignments_without_running_host_code()
    {
        var pdf = XfaPdf("""
            <xdp><template><subform layout="tb"><field name="qty"><value><integer>3</integer></value></field>
            <field name="gross"><calculate><script contentType="application/x-javascript">
              this.rawValue = this.parent.qty.rawValue * 2;
            </script></calculate></field>
            <field name="sum"><calculate><script contentType="application/javascript">
              this.rawValue = Number(qty.rawValue) + Number(gross.rawValue);
            </script></calculate></field>
            <field name="message"><value><text>Shown</text></value>
              <event activity="ready"><script contentType="application/x-javascript">
                this.presence = gross.rawValue >= 6 ? 'visible' : 'hidden';
              </script></event>
            </field>
            <field name="unsafe"><value><text>original</text></value>
              <calculate><script contentType="application/x-javascript">this.rawValue = 2; app.alert(1);</script></calculate>
            </field></subform></template></xdp>
            """);
        var doc = DocumentConverter.Convert(pdf,"local.pdf");
        Assert.Equal("6",doc.Metadata["form.gross[0]"]);
        Assert.Equal("9",doc.Metadata["form.sum[0]"]);
        Assert.Equal("visible",doc.Metadata["xfa.presence.message[0]"]);
        Assert.Equal("original",doc.Metadata["form.unsafe[0]"]);
        Assert.Contains("xfa.unresolved.unsafe[0]",doc.Metadata.Keys);
        var edit = DocumentConverter.ConvertPdfWithFields(pdf,"local.pdf",new Dictionary<string,string> { ["qty[0]"]="2" });
        Assert.Equal("4",edit.Metadata["form.gross[0]"]);
        Assert.Equal("6",edit.Metadata["form.sum[0]"]);
        Assert.Equal("hidden",edit.Metadata["xfa.presence.message[0]"]);
        Assert.DoesNotContain(edit.Pages[0].ArtifactWords,w=>w.Text=="Shown");
    }

    [Fact]
    public void Xfa_multiline_continuations_keep_one_value_and_the_following_field_in_flow()
    {
        var input = XfaPdf("""
            <xdp><template><subform layout="tb"><pageSet><pageArea><medium short="200pt" long="140pt"/>
              <contentArea x="20pt" y="20pt" w="160pt" h="100pt"/></pageArea></pageSet>
              <field name="notes"><ui><textEdit multiLine="1"/></ui><caption placement="top"><value><text>Title</text></value></caption></field>
              <field name="end"><value><text>Finish</text></value></field>
            </subform></template></xdp>
            """);
        string[] lines = Enumerable.Range(1,14).Select(i=>"Line"+i).ToArray();
        string value = string.Join("\n",lines);
        var edited = DocumentConverter.ConvertPdfWithFields(input,"long.pdf",new Dictionary<string,string> { ["notes[0]"]=value });
        Assert.Equal(3,edited.Pages.Count);
        Assert.Equal(value,Assert.Single(edited.PdfFields,f=>f.Name=="notes[0]").Value);
        Assert.Equal(value,edited.Metadata["form.notes[0]"]);
        Assert.Equal(new[]{"Title"}.Concat(lines).Append("Finish"),edited.Pages.SelectMany(p=>p.ArtifactWords).Select(w=>w.Text));
        Assert.All(edited.Pages.SelectMany(p=>p.ArtifactWords),w=>Assert.InRange(w.Box.Bottom,20,120));
    }

    [Fact]
    public void Xfa_doc_ready_sees_ready_values_and_converts_measurement_units()
    {
        var input = XfaPdf("""
            <xdp><template><subform layout="tb">
              <field name="distance">
                <event activity="docReady"><script>$ = Concat(UnitValue($.rawValue,"cm"),"cm")</script></event>
                <event activity="ready"><script>$ = "2in"</script></event>
              </field>
              <field name="unit"><calculate><script>UnitType(distance)</script></calculate></field>
              <field name="points"><calculate><script>UnitValue("6","pt")</script></calculate></field>
              <field name="small"><calculate><script>UnitValue("1000mp","pt")</script></calculate></field>
            </subform></template></xdp>
            """);
        var doc = DocumentConverter.Convert(input,"measurements.pdf");
        Assert.Equal("5.08cm",doc.Metadata["form.distance[0]"]);
        Assert.Equal("cm",doc.Metadata["form.unit[0]"]);
        Assert.Equal("432",doc.Metadata["form.points[0]"]);
        Assert.Equal("1",doc.Metadata["form.small[0]"]);
    }

    [Fact]
    public void Xfa_lifecycle_orders_events_and_uses_the_final_property_state_once()
    {
        var input = XfaPdf("""
            <xdp><template><subform layout="tb">
              <field name="value">
                <event activity="ready"><script>$ = Concat($.rawValue,"R")</script></event>
                <event activity="exit"><script>$ = Concat($.rawValue,"X")</script></event>
                <event activity="change"><script>$ = Concat($.rawValue,"C")</script></event>
                <event activity="enter"><script>$ = Concat($.rawValue,"E")</script></event>
                <event activity="initialize"><script>$ = "I"</script></event>
              </field>
              <field name="empty"><validate nullTest="error"/>
                <event activity="ready"><script>$.mandatory = "disabled"</script></event></field>
              <field name="result"><calculate><script>If(HasValue(value), Len(value), 0)</script></calculate></field>
            </subform></template></xdp>
            """);
        var doc = DocumentConverter.Convert(input,"events.pdf");
        Assert.Equal("IR",doc.Metadata["form.value[0]"]);
        Assert.False(doc.Metadata.ContainsKey("xfa.invalid.empty[0]"));
        var edited = DocumentConverter.ConvertPdfWithFields(input,"events.pdf",new Dictionary<string,string> { ["value[0]"]="P" });
        Assert.Equal("PECXR",edited.Metadata["form.value[0]"]);
        Assert.Equal("5",edited.Metadata["form.result[0]"]);
    }

    [Fact]
    public void Xfa_calculations_follow_dependencies_repeated_rows_and_edits()
    {
        const string packet = """
            <xdp><template><subform name="order" layout="tb">
              <field name="due"><calculate><script contentType="application/x-formcalc">$ = Round(total * 1.21, 2)</script></calculate></field>
              <field name="total"><calculate><script>Sum(row[*].amount)</script></calculate></field>
              <subform name="row" layout="tb"><occur min="0" max="-1"/>
                <field name="price"/><field name="units"/>
                <field name="amount"><calculate><script>price * units</script></calculate></field>
              </subform>
              <field name="avg"><calculate><script>Avg(row[*].amount) + Count(row[*].price)</script></calculate></field>
              <field name="stat"><calculate><script>Max(row[*].amount) - Min(row[*].amount) + Abs(-2)</script></calculate></field>
            </subform></template>
            <datasets><data><order><row><price>1.25</price><units>4</units></row>
            <row><price>2</price><units>3</units></row></order></data></datasets></xdp>
            """;
        var pdf = Pdf("","","",catalog:"/NeedsRendering true /AcroForm << /XFA 10 0 R >>",
            extraObjects:[$"<< /Length {packet.Length} >>\nstream\n{packet}\nendstream"]);
        var original = DocumentConverter.Convert(pdf,"order.pdf");
        Assert.Equal("13.31",original.Metadata["form.order[0].due[0]"]);
        Assert.Equal("3",original.Metadata["form.order[0].stat[0]"]);
        Assert.Equal("7.5",original.Metadata["form.order[0].avg[0]"]);
        Assert.Equal(4,original.PdfFields.Count);
        var changed = DocumentConverter.ConvertPdfWithFields(pdf,"order.pdf",new Dictionary<string,string>
            { ["order[0].row[1].units[0]"]="2" });
        Assert.Equal("9",changed.Metadata["xfa.calculated.order[0].total[0]"]);
        Assert.Equal("10.89",changed.Pages[0].ArtifactWords.First().Text);
        Assert.Throws<ArgumentException>(()=>DocumentConverter.ConvertPdfWithFields(pdf,"order.pdf",
            new Dictionary<string,string> { ["order[0].total[0]"]="10" }));
    }

    [Fact]
    public void Xfa_conditions_variables_and_text_ignore_inactive_dependencies()
    {
        const string packet = """
            <xdp><template><subform layout="tb">
              <field name="units"><value><integer>5</integer></value></field>
              <field name="label"><value><text>abc</text></value></field>
              <field name="rate"><calculate><script>
                var n = units * 2 ; quantity
                if (n ge 20 and not (n == 30)) then
                  $ = Floor(n / 3)
                elseif (n &gt; 0) then
                  $ = If(n eq 10, Ceil(n / 3) + Mod(n, 3), 1 / 0)
                else
                  $ = rate
                endif
              </script></calculate></field>
              <field name="description"><calculate><script>Concat(Upper(Left(label,2)), "-", rate)</script></calculate></field>
            </subform></template></xdp>
            """;
        var pdf = Pdf("","","",catalog:"/NeedsRendering true /AcroForm << /XFA 10 0 R >>",
            extraObjects:[$"<< /Length {packet.Length} >>\nstream\n{packet}\nendstream"]);
        var original = DocumentConverter.Convert(pdf,"tiers.pdf");
        Assert.Equal("AB-5",original.Metadata["xfa.calculated.description[0]"]);
        var changed = DocumentConverter.ConvertPdfWithFields(pdf,"tiers.pdf",new Dictionary<string,string> { ["units[0]"]="10" });
        Assert.Equal("AB-6",changed.Metadata["xfa.calculated.description[0]"]);
        var cycle = DocumentConverter.ConvertPdfWithFields(pdf,"tiers.pdf",new Dictionary<string,string> { ["units[0]"]="0" });
        Assert.Equal("true",cycle.Metadata["xfa.unresolved.description[0]"]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Bound_xfa_events_and_dataset_revisions_reopen_with_escaped_values(bool packets)
    {
        const string template = """
            <template><subform name="order" layout="tb">
              <field name="name"><event activity="exit"><script>$ = Upper($.rawValue)</script></event></field>
              <field name="empty"><event activity="initialize"><script>$ = "ready"</script></event></field>
              <field name="quantity"><validate><script>$.rawValue gt 0</script></validate></field>
              <field name="total"><calculate><script>$ = parent.quantity.rawValue * 2</script></calculate></field>
            </subform></template>
            """;
        const string data = """
            <x:datasets xmlns:x="urn:xfa"><x:data><order><name>A</name><quantity>1</quantity><total>2</total></order></x:data></x:datasets>
            """;
        static string Stream(string s) => $"<< /Length {s.Length} >>\nstream\n{s}\nendstream";
        var pdf = packets ? Pdf("","","",catalog:"/NeedsRendering true /AcroForm << /XFA [(template) 10 0 R (datasets) 11 0 R] >>",
            extraObjects:[Stream(template),Stream(data)]) : XfaPdf("<xdp>"+template+data+"</xdp>");
        var values = new Dictionary<string,string> { ["order[0].name[0]"]="abc & <王>", ["order[0].quantity[0]"]="5" };
        var preview = DocumentConverter.ConvertPdfWithFields(pdf,"form.pdf",values);
        Assert.DoesNotContain(preview.Metadata.Keys,key=>key.StartsWith("xfa.invalid.") || key.StartsWith("xfa.unresolved."));
        var saved = DocumentConverter.WritePdfFields(pdf,values);
        Assert.True(saved.AsSpan().StartsWith(pdf));
        Assert.Contains("<total>10</total>",Encoding.UTF8.GetString(saved.AsSpan(pdf.Length)));
        var doc = DocumentConverter.Convert(saved,"order.pdf");
        Assert.Equal("ABC & <王>",doc.Metadata["form.order[0].name[0]"]);
        Assert.Equal("ready",doc.Metadata["form.order[0].empty[0]"]);
        Assert.Equal("10",doc.Metadata["form.order[0].total[0]"]);
        var second = DocumentConverter.WritePdfFields(saved,new Dictionary<string,string> { ["order[0].quantity[0]"]="6" });
        Assert.Equal("12",DocumentConverter.Convert(second,"order.pdf").Metadata["form.order[0].total[0]"]);
        values["order[0].quantity[0]"]="0";
        Assert.Throws<NotSupportedException>(() => DocumentConverter.WritePdfFields(pdf,values));
    }

    [Fact]
    public void Xfa_presence_reacts_to_other_controls_during_recalculation()
    {
        var input = XfaPdf("""
            <xdp><template><subform name="order" layout="tb">
              <field name="units"><value><integer>1</integer></value></field>
              <field name="message"><value><text>bulk</text></value>
                <event activity="initialize"><script>$.presence = If($form.order.units.rawValue ge 10, "visible", "hidden")</script></event>
              </field>
            </subform></template></xdp>
            """);
        var doc = DocumentConverter.Convert(input,"presence.pdf");
        Assert.Single(doc.PdfFields);
        Assert.DoesNotContain(doc.Pages[0].ArtifactWords,w=>w.Text == "bulk");
        var bulk = DocumentConverter.ConvertPdfWithFields(input,"presence.pdf",new Dictionary<string,string> { ["order[0].units[0]"]="15" });
        Assert.Equal(2,bulk.PdfFields.Count);
        Assert.Contains(bulk.Pages[0].ArtifactWords,w=>w.Text == "bulk");
    }

    [Theory]
    [InlineData("hidden",1)]
    [InlineData("invisible",2)]
    public void Xfa_reflows_captions_and_pages_after_presence_rules(string state,int pages)
    {
        var input = XfaPdf($"""
            <xdp><template><subform layout="tb"><pageSet><pageArea>
              <medium short="240pt" long="160pt"/><contentArea x="20pt" y="20pt" w="200pt" h="120pt"/>
            </pageArea></pageSet>
            <field name="units" h="40pt"><value><integer>1</integer></value></field>
            <field name="discount" h="60pt" presence="hidden">
              <caption><value><text>Promo</text></value></caption><value><text>Bulk</text></value>
              <event activity="ready"><script>$.presence = If(units gt 9, "visible", "{state}")</script></event>
            </field>
            <field name="tail" h="40pt"><value><text>Finish</text></value></field>
            </subform></template></xdp>
            """);
        var doc = DocumentConverter.Convert(input,"presence.pdf");
        Assert.Equal(pages,doc.Pages.Count);
        Assert.DoesNotContain(doc.Pages.SelectMany(p=>p.ArtifactWords),w=>w.Text is "Promo" or "Bulk");
        Assert.Contains(doc.Pages[^1].ArtifactWords,w=>w.Text == "Finish");
        var expanded = DocumentConverter.ConvertPdfWithFields(input,"presence.pdf",new Dictionary<string,string> { ["units[0]"]="15" });
        Assert.Equal(2,expanded.Pages.Count);
        Assert.Contains(expanded.Pages[0].ArtifactWords,w=>w.Text == "Promo");
        Assert.Contains(expanded.Pages[1].ArtifactWords,w=>w.Text == "Finish");
    }

    [Fact]
    public void Xfa_doc_ready_resolves_each_repeated_subforms_index_and_reflows_after_an_edit()
    {
        var input = XfaPdf("""
            <xdp><template><subform layout="tb">
              <field name="skip"><value><integer>1</integer></value></field>
              <subform name="line" layout="tb" presence="hidden">
                <occur min="2" initial="3" max="-1"/>
                <event activity="docReady"><script>$.presence = If($.index eq skip, "hidden", "visible")</script></event>
                <field name="note"><value><text>Line</text></value></field>
              </subform>
              <subform name="empty" layout="tb"><occur min="0" max="-1"/><field name="missing"/></subform>
            </subform></template></xdp>
            """);
        var doc = DocumentConverter.Convert(input,"repeat.pdf");
        Assert.Equal(["skip[0]","line[0].note[0]","line[2].note[0]"],doc.PdfFields.Select(f=>f.Name));
        var edited = DocumentConverter.ConvertPdfWithFields(input,"repeat.pdf",new Dictionary<string,string> { ["skip[0]"]="0" });
        Assert.Equal(["skip[0]","line[1].note[0]","line[2].note[0]"],edited.PdfFields.Select(f=>f.Name));
        Assert.Equal(2,edited.Pages[0].ArtifactWords.Count(w=>w.Text=="Line"));
    }

    [Fact]
    public void Xfa_reflows_a_named_subform_and_keeps_unsupported_presence_scripts_hidden()
    {
        var input = XfaPdf("""
            <xdp><template><subform layout="tb">
              <field name="units"><value><integer>1</integer></value></field>
              <subform name="extra" layout="tb" presence="hidden">
                <event activity="ready"><script>$.presence = If(units gt 1, "visible", "hidden")</script></event>
                <field name="note"><value><text>Discount</text></value></field>
              </subform>
              <field name="bad" presence="hidden"><value><text>Blocked</text></value>
                <event activity="ready"><script contentType="application/x-javascript">$.presence = "visible"</script></event>
              </field>
              <field name="broken" presence="hidden"><value><text>Blocked</text></value>
                <event activity="initialize"><script>$.presence = Missing()</script></event>
              </field>
              <field name="end"><value><text>Finish</text></value></field>
            </subform></template></xdp>
            """);
        var doc = DocumentConverter.Convert(input,"subform.pdf");
        Assert.Equal(["units[0]","end[0]"],doc.PdfFields.Select(f=>f.Name));
        Assert.DoesNotContain(doc.Pages[0].ArtifactWords,w=>w.Text is "Discount" or "Blocked");
        var edited = DocumentConverter.ConvertPdfWithFields(input,"subform.pdf",new Dictionary<string,string> { ["units[0]"]="2" });
        Assert.Contains(edited.PdfFields,f=>f.Name == "extra[0].note[0]");
        Assert.Contains(edited.Pages[0].ArtifactWords,w=>w.Text == "Discount");
        Assert.DoesNotContain(edited.Pages[0].ArtifactWords,w=>w.Text == "Blocked");
        Assert.Equal("true",edited.Metadata["xfa.unresolved.broken[0]"]);
    }

    [Fact]
    public void Xfa_change_properties_require_an_edit_and_override_initial_presence()
    {
        var input = XfaPdf("""
            <xdp><template><subform layout="tb">
              <field name="campaign"><value><text>Offer</text></value>
                <event activity="initialize"><script>$.presence = "visible"</script></event>
                <event activity="change"><script>$.presence = "hidden"</script></event>
              </field>
              <field name="end"><value><text>Finish</text></value></field>
            </subform></template></xdp>
            """);
        var doc = DocumentConverter.Convert(input,"campaign.pdf");
        Assert.Equal(2,doc.PdfFields.Count);
        Assert.Contains(doc.Pages[0].ArtifactWords,w=>w.Text == "Offer");
        var edited = DocumentConverter.ConvertPdfWithFields(input,"campaign.pdf",new Dictionary<string,string> { ["campaign[0]"]="Done" });
        Assert.Equal("end[0]",Assert.Single(edited.PdfFields).Name);
        Assert.DoesNotContain(edited.Pages[0].ArtifactWords,w=>w.Text == "Done");
    }

    [Fact]
    public void Xfa_grows_multiline_fields_and_runs_change_once_before_exit()
    {
        var input = XfaPdf("""
            <xdp><template><subform layout="tb">
              <field name="notes" w="160pt" minH="22pt" maxH="120pt">
                <ui><textEdit multiLine="1"/></ui><validate nullTest="error"/>
                <event activity="exit"><script>$ = Concat($.rawValue,"Y")</script></event>
                <event activity="change"><script>$ = Concat($.rawValue,"X")</script></event>
              </field>
              <field name="end"><value><text>Finish</text></value></field>
            </subform></template></xdp>
            """);
        var blank = DocumentConverter.Convert(input,"grow.pdf");
        Assert.Equal("true",blank.Metadata["xfa.invalid.notes[0]"]);
        var edited = DocumentConverter.ConvertPdfWithFields(input,"grow.pdf",new Dictionary<string,string> { ["notes[0]"]="a\nb\nc" });
        Assert.Equal("a\nb\ncXY",edited.Metadata["form.notes[0]"]);
        Assert.False(edited.Metadata.ContainsKey("xfa.invalid.notes[0]"));
        double Top(DoclingDocument doc) => doc.Pages[0].ArtifactWords.Single(w=>w.Text=="Finish").Box.Top;
        Assert.True(Top(edited)>Top(blank)+20);
    }

    [Fact]
    public void Xfa_access_mandatory_and_string_operations_follow_edits()
    {
        var pdf = XfaPdf("""
            <xdp><template><subform name="order" layout="tb">
              <field name="units"><value><integer>1</integer></value></field>
              <field name="label">
                <event activity="initialize"><script>$.access = If(units gt 1, "open", "readOnly")</script></event>
                <event activity="initialize"><script>$.mandatory = If(units gt 1, "error", "disabled")</script></event>
              </field>
              <field name="result"><calculate><script>Stuff("abc", At("abc", "b"), 1, "XX")</script></calculate></field>
            </subform></template></xdp>
            """);
        var doc = DocumentConverter.Convert(pdf,"rules.pdf");
        Assert.Single(doc.PdfFields);
        Assert.Equal("aXXc",doc.Metadata["form.order[0].result[0]"]);
        Assert.Throws<ArgumentException>(()=>DocumentConverter.ConvertPdfWithFields(pdf,"rules.pdf",
            new Dictionary<string,string> { ["order[0].label[0]"]="bad" }));
        var active = DocumentConverter.ConvertPdfWithFields(pdf,"rules.pdf",new Dictionary<string,string> { ["order[0].units[0]"]="2" });
        Assert.Equal(2,active.PdfFields.Count);
        Assert.Equal("true",active.Metadata["xfa.invalid.order[0].label[0]"]);
    }

    [Fact]
    public void Xfa_local_functions_dates_and_finance_have_bounded_call_frames()
    {
        const string packet = """
            <xdp><template><subform layout="tb">
              <field name="due"><calculate><script>
                func next(d) do Num2Date(Date2Num(d, "DD/MM/YYYY")+1,"DD/MM/YYYY") endfunc
                next("28/02/2024")
              </script></calculate></field>
              <field name="rate"><calculate><script>
                func payment(amount,n) do var monthly = 0.12/12 Round(Pmt(amount,monthly,n),2) endfunc
                payment(1000,12)
              </script></calculate></field>
              <field name="net"><calculate><script>Round(NPV(0.1,110,121),2)</script></calculate></field>
              <field name="day"><calculate><script>IsoDate2Num("19000101")</script></calculate></field>
              <field name="bad"><calculate><script>func loop() do loop() endfunc loop()</script></calculate></field>
            </subform></template></xdp>
            """;
        var doc = DocumentConverter.Convert(XfaPdf(packet),"invoice.pdf");
        Assert.Equal("29/02/2024",doc.Metadata["xfa.calculated.due[0]"]);
        Assert.Equal("88.85",doc.Metadata["xfa.calculated.rate[0]"]);
        Assert.Equal("200",doc.Metadata["xfa.calculated.net[0]"]);
        Assert.Equal("1",doc.Metadata["xfa.calculated.day[0]"]);
        Assert.Equal("true",doc.Metadata["xfa.unresolved.bad[0]"]);
    }

    private static byte[] XfaPdf(string packet) => Pdf("","","",catalog:"/NeedsRendering true /AcroForm << /XFA 10 0 R >>",
        extraObjects:[$"<< /Length {packet.Length} >>\nstream\n{packet}\nendstream"]);

    [Fact]
    public void Xfa_loops_use_local_variables_and_bound_work_without_mutating_other_fields()
    {
        const string packet = """
            <xdp><template><subform name="order" layout="tb">
              <subform name="row" layout="tb"><occur min="0" max="-1"/><field name="amount"/></subform>
              <field name="payment"><calculate><script>
                var total = 0
                for i = 1 downto 0 step 1 do
                  var amount = row[i].amount
                  total = total + amount
                endfor
                while (total lt 10) do total = total + 1 endwhile
                $ = Concat(Substr("ABCD",2,2),Space(1),Choose(2,"A","B"),total)
              </script></calculate></field>
              <field name="empty"><calculate><script>for i = 2 upto 0 do 1 / 0 endfor 5</script></calculate></field>
              <field name="infinite"><calculate><script>while (1) do 1 endwhile</script></calculate></field>
              <field name="bad"><calculate><script>payment = 2</script></calculate></field>
              <field name="ok"><calculate><script>For i = 1 upto 3 do i endfor</script></calculate></field>
            </subform></template>
            <datasets><data><order><row><amount>3</amount></row><row><amount>5</amount></row></order></data></datasets></xdp>
            """;
        var pdf = Pdf("","","",catalog:"/NeedsRendering true /AcroForm << /XFA 10 0 R >>",
            extraObjects:[$"<< /Length {packet.Length} >>\nstream\n{packet}\nendstream"]);
        var original = DocumentConverter.Convert(pdf,"tiers.pdf");
        Assert.Equal("BC B10",original.Metadata["xfa.calculated.order[0].payment[0]"]);
        Assert.Equal("5",original.Metadata["xfa.calculated.order[0].empty[0]"]);
        Assert.Equal("3",original.Metadata["xfa.calculated.order[0].ok[0]"]);
        Assert.Equal(2,original.Metadata.Keys.Count(k=>k.StartsWith("xfa.unresolved.",StringComparison.Ordinal)));
        var changed = DocumentConverter.ConvertPdfWithFields(pdf,"tiers.pdf",new Dictionary<string,string> { ["order[0].row[1].amount[0]"]="15" });
        Assert.Equal("BC B18",changed.Metadata["xfa.calculated.order[0].payment[0]"]);
    }

    [Fact]
    public void Xfa_rejects_cycles_scripts_invalid_arithmetic_and_unbounded_nesting()
    {
        string formula = new string('(',100)+ "7"+new string(')',100);
        string packet = $"""
            <xdp><template><subform layout="tb">
              <field name="a"><value><text>old</text></value><calculate><script>b + 1</script></calculate></field>
              <field name="b"><calculate><script>a</script></calculate></field>
              <field name="c"><calculate><script contentType="application/x-javascript">5+3</script></calculate></field>
              <field name="d"><calculate><script>1 / 0</script></calculate></field>
              <field name="e"><calculate><script>{formula}</script></calculate></field>
              <field name="f"><calculate><script>Get("example")</script></calculate></field>
              <field name="ok"><calculate><script>Round((1+2)*3.125,2)</script></calculate></field>
            </subform></template></xdp>
            """;
        var pdf = Pdf("","","",catalog:"/NeedsRendering true /AcroForm << /XFA 10 0 R >>",
            extraObjects:[$"<< /Length {packet.Length} >>\nstream\n{packet}\nendstream"]);
        var doc = DocumentConverter.Convert(pdf,"cycle.pdf");
        Assert.Equal("old",doc.Metadata["form.a[0]"]);
        Assert.Equal(6,doc.Metadata.Keys.Count(k=>k.StartsWith("xfa.unresolved.",StringComparison.Ordinal)));
        Assert.Equal("9.38",doc.Metadata["form.ok[0]"]);
        Assert.Empty(doc.PdfFields);
    }

    [Fact]
    public void Hybrid_xfa_binds_indexed_repeated_data_to_empty_text_fields_and_prefers_user_values()
    {
        const string data = "<xfa:datasets xmlns:xfa='http://www.xfa.org/schema/xfa-data/1.0/'><xfa:data><root><row><name>A</name></row><row><name>B</name></row></root></xfa:data></xfa:datasets>";
        var pdf = Pdf("","","",catalog:"/AcroForm << /Fields [10 0 R] /XFA [(datasets) 11 0 R] >>",
            pageOne:"/Annots [10 0 R]",extraObjects:[
                "<< /Subtype /Widget /Rect [20 20 100 40] /T (root[0].row[1].name[0]) /FT /Tx >>",
                $"<< /Length {data.Length} >>\nstream\n{data}\nendstream"]);
        var original = DocumentConverter.Convert(pdf,"xfa.pdf");
        Assert.Equal("B",Assert.Single(original.Pages[0].ArtifactWords).Text);
        var field = Assert.Single(original.PdfFields);
        var changed = DocumentConverter.ConvertPdfWithFields(pdf,"xfa.pdf",new Dictionary<string,string> { [field.Name]="C" });
        Assert.Equal("C",Assert.Single(changed.Pages[0].ArtifactWords).Text);
    }

    [Fact]
    public void Pdf_trust_requires_the_supplied_root_valid_time_and_an_intact_signature()
    {
        string directory = Path.Combine(LocalizationTests.FindRoot(),"tools/e2e/docling-corpus");
        var pdf = File.ReadAllBytes(Path.Combine(directory,"signed-chain.pdf"));
        byte[] root = File.ReadAllBytes(Path.Combine(directory,"signed-root.der"));
        using var certificate = X509CertificateLoader.LoadCertificate(root);
        var time = new DateTimeOffset(certificate.NotBefore).AddDays(1);
        const string prefix = "signature.approval.";
        Assert.False(DocumentConverter.Convert(pdf,"original.pdf").Metadata.ContainsKey(prefix+"chain"));
        var result = DocumentConverter.ConvertPdfWithTrust(pdf,"original.pdf",[root],time).Metadata;
        Assert.Equal("verified",result[prefix+"integrity"]);
        Assert.Equal("trusted",result[prefix+"chain"]);
        var expired = DocumentConverter.ConvertPdfWithTrust(pdf,"original.pdf",[root],time.AddYears(12)).Metadata;
        Assert.Equal("time-invalid",expired[prefix+"chain"]);
        Assert.Equal("verified",expired[prefix+"integrity"]);
        using var key = RSA.Create(2048);
        var request = new CertificateRequest(certificate.SubjectName,key,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true,false,0,true));
        using var other = request.CreateSelfSigned(time.AddDays(-1),time.AddYears(1));
        var wrong = DocumentConverter.ConvertPdfWithTrust(pdf,"original.pdf",[other.RawData],time).Metadata;
        Assert.Equal("untrusted",wrong[prefix+"chain"]);
        var appended = DocumentConverter.ConvertPdfWithTrust([..pdf,10],"changed.pdf",[root],time).Metadata;
        Assert.Equal("partial",appended[prefix+"coverage"]);
        Assert.Equal("trusted",appended[prefix+"chain"]);
        pdf[pdf.AsSpan().IndexOf("Receipt 100"u8)+8] = (byte)'9';
        var damaged = DocumentConverter.ConvertPdfWithTrust(pdf,"changed.pdf",[root],time).Metadata;
        Assert.Equal("invalid",damaged[prefix+"integrity"]);
        Assert.False(damaged.ContainsKey(prefix+"chain"));
        Assert.Throws<ArgumentOutOfRangeException>(() => DocumentConverter.ConvertPdfWithTrust(pdf,"changed.pdf",[]));
    }

    [Theory]
    [InlineData("signed.pdf")]
    [InlineData("signed384.pdf")]
    [InlineData("signed512.pdf")]
    public void Detached_cms_signature_covers_original_bytes_and_detects_both_kinds_of_change(string filename)
    {
        var bytes = File.ReadAllBytes(Path.Combine(LocalizationTests.FindRoot(),"tools/e2e/docling-corpus",filename));
        const string prefix = "signature.approval.";
        static IReadOnlyDictionary<string,string> Read(byte[] data) => DocumentConverter.Convert(data,"receipt.pdf").Metadata;
        var result = Read(bytes);
        Assert.Equal("verified",result[prefix+"integrity"]);
        Assert.Equal("whole-file",result[prefix+"coverage"]);
        Assert.Equal(64,result[prefix+"certificateSha256"].Length);
        var appended = Read([..bytes,10]);
        Assert.Equal("partial",appended[prefix+"coverage"]);
        Assert.Equal("verified",appended[prefix+"integrity"]);
        var modified = bytes.ToArray();
        modified[modified.AsSpan().IndexOf("Receipt 100"u8)+8] = (byte)'9';
        Assert.Equal("invalid",Read(modified)[prefix+"integrity"]);
        int start = bytes.AsSpan().IndexOf("/Contents <"u8)+11;
        int end = start+4096;
        while (bytes[end-1] == '0') end--;
        bytes[end-2] = bytes[end-2] == '2' ? (byte)'3' : (byte)'2';
        Assert.Equal("invalid",Read(bytes)[prefix+"integrity"]);
        bytes[start] = (byte)'f';
        Assert.Equal("invalid",Read(bytes)[prefix+"integrity"]);
    }

    [Fact]
    public void Offline_ocsp_binds_to_the_issuer_and_archived_pdf_keeps_the_two_revisions_separate()
    {
        string directory = Path.Combine(LocalizationTests.FindRoot(),"tools/e2e/docling-corpus");
        byte[] Fixture(string name) => File.ReadAllBytes(Path.Combine(directory,"signed-"+name));
        byte[] pdf = Fixture("archive.pdf"), root = Fixture("archive-root.der");
        byte[] good = Fixture("good-ocsp.der"), parent = Fixture("parent-ocsp.der"), revoked = Fixture("revoked-ocsp.der");
        using var ca = X509CertificateLoader.LoadCertificate(root);
        var instant = new DateTimeOffset(ca.NotBefore).AddDays(1);
        const string prefix = "signature.approval.";
        string Status(params byte[][] responses) => DocumentConverter.ConvertPdfWithEvidence(pdf,"archive.pdf",[root],responses,instant)
            .Metadata[prefix+"revocation"];
        Assert.Equal("good",Status(parent,good));
        Assert.Equal("unknown",Status(good));
        Assert.Equal("revoked",Status(parent,revoked,good));
        var tampered = good.ToArray();
        tampered[^1] ^= 1;
        Assert.Equal("unknown",Status(parent,tampered));
        var doc = DocumentConverter.ConvertPdfWithEmbeddedEvidence(pdf,"archive.pdf",[root],verificationTime:instant);
        Assert.Equal(1,doc.PdfUpdateCount);
        Assert.Equal("2",doc.Metadata["dss.OCSPs"]);
        Assert.Equal("partial",doc.Metadata[prefix+"coverage"]);
        Assert.Equal("trusted",doc.Metadata[prefix+"chain"]);
        Assert.Equal("whole-file",doc.Metadata["signature.archive.coverage"]);
        Assert.Equal("verified",doc.Metadata["signature.archive.timestamp"]);
        Assert.Equal("trusted",doc.Metadata["signature.archive.chain"]);
        Assert.Equal("archive",doc.Metadata[prefix+"coveredByTimestamp"]);
        var appended = DocumentConverter.ConvertPdfWithEmbeddedEvidence([..pdf,10],"extra.pdf",[root],verificationTime:instant);
        Assert.False(appended.Metadata.ContainsKey(prefix+"coveredByTimestamp"));
        Assert.Equal("revoked",DocumentConverter.ConvertPdfWithEmbeddedEvidence(pdf,"archive.pdf",[root],[revoked],instant)
            .Metadata[prefix+"chain"]);
        instant = instant.AddDays(40);
        Assert.Equal("unknown",Status(parent,good));
    }

    [Fact]
    public void Archive_policy_requires_the_right_role_at_the_authenticated_time_and_fresh_evidence()
    {
        string directory = Path.Combine(LocalizationTests.FindRoot(),"tools/e2e/docling-corpus");
        byte[] Fixture(string name) => File.ReadAllBytes(Path.Combine(directory,"signed-"+name));
        byte[] pdf = Fixture("renewal.pdf"), root = Fixture("renewal-root.der");
        using var ca = X509CertificateLoader.LoadCertificate(root);
        var from = new DateTimeOffset(ca.NotBefore);
        var now = from.AddDays(1);
        var signer = new PdfArchiveAnchor(root,from,now,Timestamps:false);
        var tsa = new PdfArchiveAnchor(root,from,now,Signatures:false);
        PdfArchiveReport Check(PdfArchivePolicy policy) =>
            DocumentConverter.ValidatePdfArchiveWithPolicy(pdf,"approval",policy,now);
        var valid = Check(new([signer,tsa],TimeSpan.FromDays(7)));
        Assert.Equal("evidence-verified",valid.Status);
        var signedAt = valid.Proofs[0].SecureThrough;
        Assert.Equal("evidence-verified",Check(new([signer with { From = signedAt },tsa])).Status);
        Assert.Equal("indeterminate",Check(new([signer with { From = signedAt.AddDays(-1),Until = signedAt },tsa])).Status);
        Assert.Equal("indeterminate",Check(new([signer])).Status);
        Assert.Equal("indeterminate",Check(new([tsa])).Status);
        Assert.Equal("indeterminate",Check(new([signer,tsa],TimeSpan.FromSeconds(1))).Status);
        Assert.Throws<ArgumentOutOfRangeException>(()=>Check(new([signer,tsa],TimeSpan.Zero)));
        Assert.Throws<ArgumentException>(()=>Check(new([signer with { Until = from },tsa])));
    }

    [Fact]
    public void Archive_verifies_pss_on_signer_certificates_and_revocation_evidence_and_checks_parameters()
    {
        string directory = Path.Combine(LocalizationTests.FindRoot(),"tools/e2e/docling-corpus");
        byte[] pdf = File.ReadAllBytes(Path.Combine(directory,"signed-pss.pdf"));
        byte[] root = File.ReadAllBytes(Path.Combine(directory,"signed-pss-root.der"));
        using var ca = X509CertificateLoader.LoadCertificate(root);
        var instant = new DateTimeOffset(ca.NotBefore).AddDays(1);
        PdfArchiveReport Inspect(byte[] bytes) => DocumentConverter.ValidatePdfArchive(bytes,"approval",[root],instant);
        var report = Inspect(pdf);
        Assert.Equal("evidence-verified",report.Status);
        Assert.Equal(4,report.Proofs.Count);
        Assert.Equal(2,report.Stamps.Count);
        Assert.Equal("RSASSA-PSS",report.Proofs[0].SignatureAlgorithm);
        Assert.All(report.Proofs.Skip(1),p=>Assert.Equal("RSASSA-PKCS1-v1_5",p.SignatureAlgorithm));
        Assert.Equal("proof-policy-rejected",DocumentConverter.ValidatePdfArchive(pdf,"approval",[root],instant,
            acceptProof:p=>p.SignatureAlgorithm!="RSASSA-PSS").Reason);
        // Change just the CMS salt length, outside the detached signature's byte ranges.
        int offset = pdf.AsSpan().IndexOf("a20302012004820100"u8);
        Assert.True(offset > 0);
        pdf[offset+9] = (byte)'1';
        Assert.NotEqual("evidence-verified",Inspect(pdf).Status);
        Assert.NotEqual("verified",DocumentConverter.Convert(pdf,"changed.pdf").Metadata["signature.approval.integrity"]);
        pdf[offset+9] = (byte)'0';
        pdf[offset+21] = pdf[offset+21] == 'f' ? (byte)'e' : (byte)'f';
        Assert.Equal("invalid",DocumentConverter.Convert(pdf,"changed.pdf").Metadata["signature.approval.integrity"]);
    }

    [Fact]
    public void Archive_rechecks_signed_prefixes_and_timestamp_renewal_using_sealed_evidence()
    {
        string directory = Path.Combine(LocalizationTests.FindRoot(),"tools/e2e/docling-corpus");
        byte[] Fixture(string name) => File.ReadAllBytes(Path.Combine(directory,"signed-"+name));
        byte[] pdf = Fixture("renewal.pdf"), root = Fixture("renewal-root.der");
        using var ca = X509CertificateLoader.LoadCertificate(root);
        var instant = new DateTimeOffset(ca.NotBefore).AddDays(1);
        PdfArchiveReport Inspect(byte[] bytes) => DocumentConverter.ValidatePdfArchive(bytes,"approval",[root],instant);
        var report = Inspect(pdf);
        Assert.Equal("embedded-evidence-chain",report.Reason);
        Assert.Equal(["signature","signature-timestamp","document-timestamp","document-timestamp"],report.Proofs.Select(p=>p.Kind));
        Assert.All(report.Proofs,p=>Assert.Equal(2048,p.RsaBits));
        Assert.All(report.Proofs,p=>Assert.Equal("SHA256",p.Digest));
        Assert.All(report.Proofs.Skip(1),p=>Assert.Equal("1.2.3.4.5",p.TimestampPolicy));
        Assert.Equal(report.Stamps[1].Time,report.Proofs[2].SecureThrough);
        Assert.Equal(instant,report.Proofs[3].SecureThrough);
        var rejected = DocumentConverter.ValidatePdfArchive(pdf,"approval",[root],instant,
            acceptProof:p=>p.RsaBits >= 3072 || p.SecureThrough < instant);
        Assert.Equal("indeterminate",rejected.Status);
        Assert.Equal("proof-policy-rejected",rejected.Reason);
        Assert.Equal("timestamp-order",DocumentConverter.ValidatePdfArchive(pdf,"approval",[root],
            report.Stamps[0].Time.AddSeconds(-1)).Reason);
        Assert.Equal("evidence-verified",report.Status);
        Assert.Equal(["archive","renewal"],report.Stamps.Select(s=>s.Name));
        Assert.Equal(pdf.Length,report.Stamps[^1].CoveredEnd);
        var earlier = pdf[..report.Stamps[0].CoveredEnd];
        Assert.Single(Inspect(earlier).Stamps);
        Assert.Equal("evidence-verified",Inspect(earlier).Status);
        Assert.Equal("unsealed-tail",Inspect([..pdf,10]).Reason);
        Assert.Throws<ArgumentException>(()=>DocumentConverter.ValidatePdfArchive(pdf,"approval",[new byte[]{0x30,0}],instant));
        // Preserve the issuer name and identifiers but replace the RSA modulus.
        var key = ca.GetPublicKey();
        var changedKey = root.ToArray();
        int at = changedKey.AsSpan().IndexOf(key);
        Assert.True(at > 0);
        changedKey[at+30] ^= 1;
        Assert.Equal("indeterminate",DocumentConverter.ValidatePdfArchive(pdf,"approval",[changedKey],instant).Status);
        var amended = Inspect(Fixture("renewal-edited.pdf"));
        Assert.Equal(2,amended.Stamps.Count);
        Assert.Equal("indeterminate",amended.Status);
        Assert.Equal("document-changed-after-signing",amended.Reason);
        Assert.Equal("indeterminate",DocumentConverter.ValidatePdfArchive(pdf,"approval",[Fixture("archive-root.der")],instant).Status);
        Assert.Equal("indeterminate",DocumentConverter.ValidatePdfArchive(pdf,"approval",[root],instant.AddDays(40)).Status);
        Assert.Equal("unsupported-signature-profile",DocumentConverter.ValidatePdfArchive(
            Fixture("archive.pdf"),"approval",[Fixture("archive-root.der")],instant).Reason);
        var broken = pdf.ToArray();
        broken[broken.AsSpan().IndexOf("Receipt"u8)] ^= 1;
        Assert.Equal("failed",Inspect(broken).Status);
        broken = pdf.ToArray();
        broken[broken.AsSpan().LastIndexOf("/Contents <"u8)+15] ^= 1;
        Assert.Equal("unverified-document-timestamp",Inspect(broken).Reason);
        Assert.Equal("failed",Inspect("garbage"u8.ToArray()).Status);
        Assert.Equal("signature-unavailable",DocumentConverter.ValidatePdfArchive(pdf,"missing",[root],instant).Reason);
    }

    [Fact]
    public void Validation_references_locate_evidence_without_trusting_an_unsealed_revision()
    {
        string directory = Path.Combine(LocalizationTests.FindRoot(),"tools/e2e/docling-corpus");
        byte[] pdf = File.ReadAllBytes(Path.Combine(directory,"signed-archive.pdf"));
        byte[] root = File.ReadAllBytes(Path.Combine(directory,"signed-archive-root.der"));
        using var ca = X509CertificateLoader.LoadCertificate(root);
        string body = Encoding.Latin1.GetString(pdf);
        int start = body.IndexOf("/Contents <",StringComparison.Ordinal)+11;
        string index = Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(
            Convert.FromHexString(body[start..body.IndexOf('>',start)])));
        string prev = body.Split("startxref\n")[^1].Split('\n')[0];
        string revision = $"7 0 obj\n<< /VRI << /{index} << /OCSP [8 0 R 9 0 R] /Cert [13 0 R] >> >> >>\nendobj\n";
        string xref = $"xref\n7 1\n{pdf.Length:D10} 00000 n \ntrailer\n<< /Size 14 /Root 1 0 R /Prev {prev} >>\nstartxref\n{pdf.Length+revision.Length}\n%%EOF\n";
        var data = Encoding.Latin1.GetBytes(body+revision+xref);
        var doc = DocumentConverter.ConvertPdfWithEmbeddedEvidence(data,"refs.pdf",[root],verificationTime:new DateTimeOffset(ca.NotBefore).AddDays(1));
        Assert.Equal(index,doc.Metadata["signature.approval.vri"]);
        Assert.Equal("good",doc.Metadata["signature.approval.revocation"]);
        Assert.Equal("partial",doc.Metadata["signature.archive.coverage"]);
        Assert.False(doc.Metadata.ContainsKey("signature.approval.coveredByTimestamp"));
    }

    [Fact]
    public void Offline_pdf_revocation_requires_fresh_signed_evidence_for_the_whole_path()
    {
        string directory = Path.Combine(LocalizationTests.FindRoot(),"tools/e2e/docling-corpus");
        byte[] Fixture(string name) => File.ReadAllBytes(Path.Combine(directory,"signed-"+name));
        byte[] pdf = Fixture("stamped.pdf"), root = Fixture("evidence-root.der");
        byte[] issuer = Fixture("issuer-crl.der"), parent = Fixture("root-crl.der"), revoked = Fixture("revoked-crl.der");
        using var ca = X509CertificateLoader.LoadCertificate(root);
        var time = new DateTimeOffset(ca.NotBefore).AddDays(1);
        const string prefix = "signature.approval.";
        IReadOnlyDictionary<string,string> Read(params byte[][] lists) =>
            DocumentConverter.ConvertPdfWithEvidence(pdf,"receipt.pdf",[root],lists,time).Metadata;
        var good = Read(issuer,parent);
        Assert.Equal("trusted",good[prefix+"chain"]);
        Assert.Equal("good",good[prefix+"revocation"]);
        Assert.Equal("good",good[prefix+"timestampRevocation"]);
        var bad = Read(issuer,revoked,parent);
        Assert.Equal("revoked",bad[prefix+"chain"]);
        Assert.Equal("revoked",bad[prefix+"revocation"]);
        Assert.Equal("trusted",bad[prefix+"timestampChain"]);
        Assert.Equal("verified",bad[prefix+"integrity"]);
        Assert.Equal("revocation-unknown",Read(issuer)[prefix+"chain"]);
        Assert.Equal("unknown",Read()[prefix+"revocation"]);
        Assert.Equal("unknown",Read(parent,issuer[..^1])[prefix+"revocation"]);
        var corrupted = issuer.ToArray();
        corrupted[^1] ^= 1;
        Assert.Equal("unknown",Read(parent,corrupted)[prefix+"revocation"]);
        time = time.AddDays(40);
        Assert.Equal("unknown",Read(issuer,parent)[prefix+"revocation"]);
    }

    [Theory]
    [InlineData("timestamp",true)]
    [InlineData("stamped",false)]
    public void Pdf_timestamps_check_the_imprint_signature_and_tsa_path(string name,bool documentStamp)
    {
        string directory = Path.Combine(LocalizationTests.FindRoot(),"tools/e2e/docling-corpus");
        var pdf = File.ReadAllBytes(Path.Combine(directory,"signed-"+name+".pdf"));
        var root = File.ReadAllBytes(Path.Combine(directory,"signed-evidence-root.der"));
        using var ca = X509CertificateLoader.LoadCertificate(root);
        var time = new DateTimeOffset(ca.NotBefore).AddDays(1);
        const string prefix = "signature.approval.";
        var metadata = DocumentConverter.ConvertPdfWithTrust(pdf,"receipt.pdf",[root],time).Metadata;
        Assert.Equal("verified",metadata[prefix+"integrity"]);
        Assert.Equal("verified",metadata[prefix+"timestamp"]);
        Assert.Equal("trusted",metadata[prefix+(documentStamp ? "chain" : "timestampChain")]);
        var issued = DateTimeOffset.Parse(metadata[prefix+"timestampUtc"]);
        Assert.True(issued < time);
        var future = DocumentConverter.ConvertPdfWithTrust(pdf,"receipt.pdf",[root],issued.AddMinutes(-1)).Metadata;
        Assert.Equal("time-invalid",future[prefix+(documentStamp ? "chain" : "timestampChain")]);
        var changed = pdf.ToArray();
        changed[changed.AsSpan().IndexOf("Receipt 100"u8)+8] = (byte)'9';
        var mismatch = DocumentConverter.Convert(changed,"receipt.pdf").Metadata;
        Assert.Equal("invalid",mismatch[prefix+"integrity"]);
        Assert.False(mismatch.ContainsKey(prefix+"timestampUtc"));
        int start = pdf.AsSpan().IndexOf("/Contents <"u8)+11;
        int end = start+16384;
        while (pdf[end-1] == '0') end--;
        pdf[end-2] = pdf[end-2] == '2' ? (byte)'3' : (byte)'2';
        var damaged = DocumentConverter.Convert(pdf,"broken.pdf").Metadata;
        Assert.Equal("invalid",damaged[prefix+"timestamp"]);
        Assert.Equal(documentStamp ? "invalid" : "verified",damaged[prefix+"integrity"]);
    }

    [Fact]
    public void Duplicate_signature_names_cannot_mix_verification_results()
    {
        const string signature = "<< /FT /Sig /T (approval) /V << /ByteRange [0 111111 222222 333333] /Contents <abcd> >> >>";
        string text = Encoding.Latin1.GetString(Pdf("","BT (body) Tj ET","",catalog:"/AcroForm << /Fields [10 0 R 11 0 R] >>",
            extraObjects:[signature,signature]));
        int start = text.IndexOf("<abcd>",StringComparison.Ordinal), end = start+6;
        text = text.Replace("111111 222222 333333",$"{start:D6} {end:D6} {text.Length-end:D6}");
        var result = DocumentConverter.Convert(Encoding.Latin1.GetBytes(text),"duplicate.pdf");
        Assert.Equal("invalid",result.Metadata["signature.approval.integrity"]);
        Assert.False(result.Metadata.ContainsKey("signature.approval.sha256"));
    }

    [Fact]
    public void Signature_coverage_and_digest_refer_to_original_bytes_and_detect_an_invalid_gap()
    {
        var pdf = Pdf("","BT (body) Tj ET","",catalog:"/AcroForm << /Fields [10 0 R] >>",
            extraObjects:["<< /FT /Sig /T (sign) /V << /ByteRange [0 111111 222222 333333] /Contents <abcd> >> >>"]);
        string source = Encoding.Latin1.GetString(pdf);
        int start = source.IndexOf("<abcd>",StringComparison.Ordinal), end = start+6;
        string text = source.Replace("111111 222222 333333",$"{start:D6} {end:D6} {pdf.Length-end:D6}");
        var result = DocumentConverter.Convert(Encoding.Latin1.GetBytes(text),"signed.pdf");
        Assert.Equal("whole-file",result.Metadata["signature.sign.coverage"]);
        var digest = System.Security.Cryptography.SHA256.HashData(Encoding.Latin1.GetBytes(text.Remove(start,6)));
        Assert.Equal(Convert.ToHexStringLower(digest),result.Metadata["signature.sign.sha256"]);
        Assert.Equal("invalid",DocumentConverter.Convert(pdf,"bad.pdf").Metadata["signature.sign.coverage"]);
        Assert.Empty(result.PdfFields);
    }

    private const string IntermediateGlyph = "00000001240101000000190000000800000004000000000000000004012efd286e002002"+
        "000000022a200101000000190000000800000004000000000000000004014fe9d7d590ffac";
    private const string RefinedGlyph = GlyphDictionary+
        "00000002002001010000001710030000000100000001e1d420e04fe9d7d590ffacfc2100000003072002010000002d"+
        "000000080000000400000000000000000000110000000000010100000000000000000000000000000000000004";
    private const string GlyphDictionary = "000000010001010000001700010000000100000001e1d7f3802efd286e0020020040";

    [Theory]
    // Standard Huffman tables with two aggregated instances, a single refinement and a text refinement.
    [InlineData(GlyphDictionary+
        "00000002002001010000001210030000000100000001e1e14400023f842000000003072002010000002d0000001000"+
        "00000400000000000000000000110000000000010100000000000000000000000000000000000004",16,"3c3c3c3c78781c1c")]
    [InlineData(RefinedGlyph,8,"40242a4e")]
    [InlineData(GlyphDictionary+
        "0000000207200101000000360000000800000004000000000000000000801300000000000101000000000000000000"+
        "000000000000000000081c4fe9d7d590ffac40",8,"40242a4e")]
    public void Jbig2_huffman_aggregation_and_refinement_match_poppler(string data,int width,string expected) =>
        AssertJbig2Pixels(data,width,4,expected);

    [Theory]
    // Page buffer, intermediate bitmap, both prediction templates, non-byte-aligned crop and adaptive offsets.
    [InlineData("00000001270101000000190000000800000004000000000000000004012efd286e002002"+
                "000000022b01010000001d000000080000000400000000000000000400ffffffff4fe9d7d590ffac",8,4,"40242a39")]
    [InlineData(IntermediateGlyph,8,4,"40242a4e")]
    // T.88 6.3.5.6. Only row 1 is typical, with uniform 3x3 neighbourhoods at x=3 and x=7.
    [InlineData("00000001240101000000190000000800000004000000000000000004012efd286e002002"+
                "000000022b200101000000190000000800000004000000000000000004034fe9d7d590ffac",8,4,"841cb844")]
    [InlineData("00000001240101000000190000000800000004000000000000000004012efd286e002002"+
                "000000022b2001010000001d000000080000000400000000000000000402ffffffff4fe9d7d590ffac",8,4,"841cb845")]
    [InlineData("00000001270101000000190000000800000004000000030000000204012efd286e002002"+
                "000000022b01010000001d000000080000000400000003000000020400ffffffff4fe9d7d590ffac",16,8,"00000000080004800540072000000000")]
    [InlineData("00000001270101000000190000000800000004000000000000000004012efd286e002002"+
                "000000022b01010000001d000000080000000400000000000000000400fefe01ff4fe9d7d590ffac",8,4,"40242a39")]
    public void Jbig2_refines_a_page_crop_or_an_intermediate_region(string data,int width,int height,string expected) =>
        AssertJbig2Pixels(data,width,height,expected);

    [Theory]
    // A one-row white page with SLTP set is copied without consuming any pixel decisions.
    [InlineData("000000012b010100000019000000080000000100000000000000000402ffffffffc0ffac",1,"00")]
    [InlineData("000000012b010100000015000000080000000100000000000000000403c0ffac",1,"00")]
    // Mixed rows checked against MuPDF for each refinement template.
    [InlineData("00000001270101000000190000000800000004000000000000000004012efd286e002002"+
                "000000022b0101000000190000000800000004000000000000000004030204aafddaffac",4,"f0fc28c5")]
    [InlineData("00000001270101000000190000000800000004000000000000000004012efd286e002002"+
                "000000022b01010000001d000000080000000400000000000000000402ffffffff4fe9d7d590ffac",4,"841cb845")]
    public void Jbig2_predicts_only_uniform_reference_neighborhoods(string data,int height,string expected) =>
        AssertJbig2Pixels(data,8,height,expected);

    [Theory]
    [InlineData(IntermediateGlyph,42,3)] // Missing auxiliary buffer
    [InlineData(IntermediateGlyph,51,9)] // Width mismatch
    [InlineData(IntermediateGlyph,59,1)] // Position mismatch
    [InlineData(IntermediateGlyph,64,2)] // Mismatched composition operator
    [InlineData(IntermediateGlyph,65,4)] // Reserved refinement flag
    [InlineData(RefinedGlyph,58,0)] // Empty aggregation
    [InlineData(RefinedGlyph,58,48)] // Self-reference to a symbol that is still being decoded
    [InlineData(RefinedGlyph,58,35)] // Invalid arithmetic payload size
    public void Damaged_refinements_preserve_other_page_content(string hex,int index,byte value)
    {
        var data = Convert.FromHexString(hex);
        data[index] = value;
        var doc = DocumentConverter.Convert(Jbig2Pdf(data,16,8),"damaged.pdf");
        Assert.Empty(doc.Images);
        Assert.Contains("Readable",doc.ToMarkdown());
    }

    [Fact]
    public void Clipped_pattern_paths_strokes_and_holes_repeat_inside_the_transformed_cell()
    {
        const string tile = """
            q 2 3 8 8 re W n
            1 0 0 rg 2 3 10 10 re 4 5 4 4 re f*
            0 1 0 rg 2 3 m 6 3 l 2 7 l h f Q
            0 0 1 RG 1 w 2 12 m 12 12 l S
            """;
        var doc = DocumentConverter.Convert(Pdf("","/Pattern cs /P scn 0 0 200 200 re f","",
            resources:"/Pattern << /P 10 0 R >>",extraObjects:[
                $"<< /PatternType 1 /PaintType 1 /TilingType 1 /XStep -14 /YStep 14 /BBox [2 3 12 13] /Matrix [2 0 0 2 10 6] /Length {tile.Length} >>\nstream\n{tile}\nendstream"]),"tile.pdf");
        foreach (var d in new[] {doc,DocumentConverter.Convert(Encoding.UTF8.GetBytes(doc.ToJson(true)),"tile.json")})
        {
            var shape = Assert.Single(d.Pages[0].Shapes);
            int? At(double x,double y) => shape.ColorAt(10+2*x,786-2*y);
            Assert.True(shape.HasGradient);
            Assert.Equal(0x00ff00,At(3,4));
            Assert.Equal(0xff0000,At(9,8));
            Assert.Null(At(6,7)); // Even-odd hole
            Assert.Null(At(11,7)); // Clipped
            Assert.Equal(0x0000ff,At(11,12));
            Assert.Null(At(13,12)); // Gap between cells
            Assert.Equal(0x00ff00,At(17,18));
            Assert.Equal(0xff0000,At(-5,8));
        }
    }

    [Fact]
    public void Curved_pattern_cells_use_nonzero_winding_after_json_round_trip()
    {
        const string tile = "1 0 1 rg 0 0 m 0 12 12 12 12 0 c h f";
        var doc = DocumentConverter.Convert(Pdf("","/Pattern cs /P scn 0 0 100 100 re f","",
            resources:"/Pattern << /P 10 0 R >>",extraObjects:[
                $"<< /PatternType 1 /PaintType 1 /TilingType 1 /XStep 12 /YStep 12 /BBox [0 0 12 12] /Length {tile.Length} >>\nstream\n{tile}\nendstream"]),"curve.pdf");
        var shape = Assert.Single(DocumentConverter.Convert(Encoding.UTF8.GetBytes(doc.ToJson(true)),"curve.json").Pages[0].Shapes);
        Assert.Equal(0xff00ff,shape.ColorAt(18,784));
        Assert.Null(shape.ColorAt(18,782));
        Assert.Null(shape.ColorAt(12.1,784));
    }

    private static DoclingDocument MeshPdf(int type,byte[] bytes,int flags = 8) =>
        DocumentConverter.Convert(Pdf("","/Net sh","BT /F1 12 Tf (Readable) Tj ET",resources:"/Shading << /Net 10 0 R >>",extraObjects:[
            $"<< /ShadingType {type} /ColorSpace /DeviceRGB /BitsPerFlag {flags} /BitsPerCoordinate 8 /BitsPerComponent 8 /Decode [0 255 0 255 0 1 0 1 0 1] /Length {bytes.Length} >>\nstream\n{Encoding.Latin1.GetString(bytes)}\nendstream"]),"mesh.pdf");

    [Theory]
    [InlineData(6,48,60)]
    [InlineData(7,57,51)]
    public void Curved_mesh_boundaries_and_interior_control_points_survive_json(int type,int centreX,int centreY)
    {
        byte[] boundary = [0, 0,0, 0,32, 0,64, 0,96, 32,128, 64,128, 96,96, 96,64, 96,32, 96,0, 64,0, 32,0];
        byte[] interior = type == 6 ? [] : [48,32, 48,64, 80,64, 80,32];
        byte[] colors = [255,0,0, 0,255,0, 0,0,255, 255,255,255];
        var doc = MeshPdf(type,[..boundary,..interior,..colors]);
        foreach (var d in new[] {doc,DocumentConverter.Convert(Encoding.UTF8.GetBytes(doc.ToJson(true)),"mesh.json")})
        {
            var mesh = Assert.Single(d.Pages[0].Shapes);
            Assert.Equal(0x808080,mesh.ColorAt(centreX,792-centreY));
            Assert.Equal(0x008080,mesh.ColorAt(48,672));
            Assert.Null(mesh.ColorAt(48,671));
            Assert.Null(mesh.ColorAt(2,680));
            Assert.Equal(0xff0000,mesh.ColorAt(0,792));
        }
    }

    [Fact]
    public void Adjacent_coons_patches_reuse_control_points_and_colors()
    {
        var doc = MeshPdf(6,[
            0, 0,0, 0,32, 0,64, 0,96, 32,96, 64,96, 96,96, 96,64, 96,32, 96,0, 64,0, 32,0,
            255,0,0, 0,255,0, 0,0,255, 255,255,255,
            1, 96,128, 96,160, 96,192, 64,192, 32,192, 0,192, 0,160, 0,128,
            255,0,0, 255,0,0]);
        var mesh = Assert.Single(doc.Pages[0].Shapes);
        Assert.Equal(0x008080,mesh.ColorAt(48,696));
        Assert.Equal(0x804040,mesh.ColorAt(48,648));
        Assert.Equal(0xff0000,mesh.ColorAt(48,600));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(8)]
    public void Free_form_meshes_read_byte_aligned_vertices_and_both_shared_edge_flags(int flags)
    {
        var bytes = new List<byte>();
        void Vertex(int f,int x,int y,int rgb)
        {
            long bits = ((long)f<<40)|((long)x<<32)|((long)y<<24)|(uint)rgb;
            bits <<= 8-flags;
            for (int i = 5; i >= 0; i--) bytes.Add((byte)(bits>>(8*i)));
        }
        Vertex(0,0,0,0xff0000);
        Vertex(0,96,0,0x00ff00);
        Vertex(0,0,96,0x0000ff);
        Vertex(1,96,96,0xffffff);
        Vertex(2,192,96,0x000000);
        var mesh = Assert.Single(MeshPdf(4,bytes.ToArray(),flags).Pages[0].Shapes);
        Assert.Equal(0x804040,mesh.ColorAt(24,768));
        Assert.Equal(0x80bfbf,mesh.ColorAt(72,720));
        Assert.Equal(0x80bf80,mesh.ColorAt(120,720));
        Assert.Null(mesh.ColorAt(150,780));
    }

    [Theory]
    [InlineData(4,1,6)]
    [InlineData(6,3,37)]
    [InlineData(6,0,36)]
    [InlineData(7,0,44)]
    public void Incomplete_mesh_records_and_missing_predecessors_are_skipped(int type,int flag,int size)
    {
        var data = new byte[size];
        data[0] = (byte)flag;
        Assert.Empty(MeshPdf(type,data).Pages[0].Shapes);
    }

    [Fact]
    public void Type3_layers_preserve_paint_order_local_colors_and_inherited_ink()
    {
        const string font = """
            << /Subtype /Type3 /FirstChar 65 /LastChar 66 /Widths [1000 1000]
            /Encoding << /Differences [65 /A /B] >> /CharProcs << /A 10 0 R /B 11 0 R >> >>
            """;
        const string color = """
            1000 0 d0 0 0 1000 1000 re f
            q 1 0 0 rg 100 100 800 800 re 300 300 400 400 re f* Q
            400 400 200 200 re f
            0 0 1 RG 40 w 0 500 m 1000 500 l S
            """;
        const string mask = "1000 0 0 0 1000 1000 d1 1 0 0 rg 0 0 1000 1000 re f";
        static string Stream(string s) => $"<< /Length {s.Length} >>\nstream\n{s}\nendstream";
        var d = DocumentConverter.Convert(Pdf("","0 1 0 rg BT /F1 20 Tf 3 Tr 10 700 Td (AB) Tj ET","",
            font:font,extraObjects:[Stream(color),Stream(mask)]),"layers.pdf");
        var word = Assert.Single(d.Blocks[0].Words);
        Assert.Equal("AB",word.Text);
        Assert.Equal(50,word.Box.Right,4);
        Assert.Equal(2,word.Glyphs.Count);
        Assert.Equal(0,word.RenderingMode);
        var glyph = word.Glyphs[0];
        Assert.Equal(4,glyph.LayerCount);
        Assert.Equal(0x00ff00,glyph.GetLayer(0).Rgb);
        Assert.Equal(0xff0000,glyph.GetLayer(1).Rgb);
        Assert.True(glyph.GetLayer(1).EvenOdd);
        Assert.Equal(8,glyph.GetLayer(1).PointCount);
        Assert.Equal((12d,90d,true,false),glyph.GetLayer(1).GetPoint(0));
        Assert.Equal(0x00ff00,glyph.GetLayer(2).Rgb);
        Assert.Equal(0x0000ff,glyph.GetLayer(3).Rgb);
        Assert.Throws<ArgumentOutOfRangeException>(() => glyph.GetLayer(4));
        Assert.Equal(0x00ff00,word.Glyphs[1].Rgb);
        Assert.Equal(1,word.Glyphs[1].LayerCount);
    }

    [Theory]
    [InlineData("90ms-RKSJ-H","93fa967b","日本")]
    [InlineData("GBK-EUC-H","d6d0b9fa","中国")]
    [InlineData("ETen-B5-H","a4a4b0ea","中國")]
    [InlineData("KSCms-UHC-H","c7d1b1b9","한국")]
    [InlineData("UniAKR-UTF16-H","d55cad6d","한국")]
    [InlineData("UniJIS-UTF8-H","e697a5f0a08080e69cac","日𠀀本")]
    [InlineData("UniJIS-UTF32-H","000065e5000200000000672c","日𠀀本")]
    public void Named_CJK_maps_decode_without_ToUnicode(string encoding,string hex,string expected)
    {
        string font = $"<< /Subtype /Type0 /Encoding /{encoding} /DescendantFonts [<< /DW 1000 >>] >>";
        var d = DocumentConverter.Convert(Pdf("",$"BT /F1 10 Tf 10 700 Td <{hex}> Tj ET","",font:font),"cjk.pdf");
        Assert.Equal(expected,Assert.Single(d.Blocks[0].Words).Text);
    }

    [Theory]
    [InlineData("/UniJIS-UTF16-H","65e5672c")]
    [InlineData("/Identity-H","0cd40e8a")]
    [InlineData("/90ms-RKSJ-H","93fa967b")]
    public void Japanese_metrics_and_embedded_glyphs_use_CIDs_instead_of_Unicode(string encoding,string hex)
    {
        string font = $"""
            << /Subtype /Type0 /Encoding {encoding} /DescendantFonts [<< /Subtype /CIDFontType2
              /CIDSystemInfo << /Registry (Adobe) /Ordering (Japan1) /Supplement 6 >>
              /W [3284 [600] 3722 [800]] /CIDToGIDMap 10 0 R /FontDescriptor << /FontFile2 11 0 R >> >>] >>
            """;
        var ids = new byte[3723*2];
        ids[3284*2+1] = 1;
        ids[3722*2+1] = 2;
        var d = DocumentConverter.Convert(Pdf("",$"BT /F1 10 Tf 10 700 Td <{hex}> Tj ET","",font:font,fontFile:TestFont(),
            extraObjects:[$"<< /Length {ids.Length} >>\nstream\n{Encoding.Latin1.GetString(ids)}\nendstream"]),"cjk.pdf");
        var word = Assert.Single(d.Blocks[0].Words);
        Assert.Equal("日本",word.Text);
        Assert.Equal(24,word.Box.Right,4);
        Assert.Equal(2,word.Glyphs.Count);
    }

    [Fact]
    public void Mixed_embedded_CMap_keeps_Unicode_and_CID_mappings_separate()
    {
        const string encoding = """
            4 begincodespacerange <00> <7f> <8100> <81ff> <820000> <82ffff> <83000000> <83ffffff> endcodespacerange
            2 begincidchar <41> 1 <8101> 2 endcidchar
            2 begincidrange <820000> <820002> 3 <83000000> <83000001> 6 endcidrange
            """;
        const string cmap = """
            2 beginbfchar <41> <0041> <8101> <65e5> endbfchar
            2 beginbfrange <820000> <820002> <672c> <83000000> <83000001> <d840dc00> endbfrange
            """;
        const string font = """
            << /Subtype /Type0 /Encoding 10 0 R /ToUnicode 9 0 R
                /DescendantFonts [<< /W [1 [400 500 600 700 800 900 1000]] >>] >>
            """;
        var d = DocumentConverter.Convert(Pdf("","BT /F1 10 Tf 10 700 Td <41810182000083000001> Tj ET","",cmap,font,
            extraObjects:[$"<< /Length {encoding.Length} >>\nstream\n{encoding}\nendstream"]),"mixed.pdf");
        var word = Assert.Single(d.Blocks[0].Words);
        Assert.Equal("A日本𠀁",word.Text);
        Assert.Equal(35,word.Box.Right,4);
    }

    [Fact]
    public void Vertical_CJK_uses_the_vertical_override_and_the_horizontal_parent()
    {
        const string font = """
            << /Subtype /Type0 /Encoding /UniJIS-UTF16-V /DescendantFonts [<< /DW 1000
                /W2 [3284 [-1300 500 880] 7887 [-1500 500 880]] >>] >>
            """;
        var d = DocumentConverter.Convert(Pdf("","BT /F1 10 Tf 100 700 Td <300165e5672c> Tj ET","",font:font),"vertical.pdf");
        var word = Assert.Single(d.Blocks[0].Words);
        Assert.Equal("、日本",word.Text);
        Assert.Equal(38,word.Box.Bottom-word.Box.Top,4);
    }

    [Fact]
    public void Embedded_CMap_overrides_a_base_range_but_ToUnicode_wins_for_text()
    {
        const string cid = "/Identity-H usecmap 1 begincidchar <0001> 42 endcidchar";
        const string font = """
            << /Subtype /Type0 /Encoding 10 0 R /ToUnicode 9 0 R
                /DescendantFonts [<< /W [2 [300] 42 [900]] >>] >>
            """;
        var d = DocumentConverter.Convert(Pdf("","BT /F1 10 Tf 10 700 Td <00010002> Tj ET","",
            "2 beginbfchar <0001> <0041> <0002> <0042> endbfchar",font,
            extraObjects:[$"<< /Length {cid.Length} >>\nstream\n{cid}\nendstream"]),"inherited.pdf");
        var word = Assert.Single(d.Blocks[0].Words);
        Assert.Equal("AB",word.Text);
        Assert.Equal(22,word.Box.Right,4);
    }

    [Theory]
    [InlineData("1 begincodespacerange <01> <ff> endcodespacerange 1 begincidrange <40> <42> 65535 endcidrange","")]
    [InlineData("1 begincodespacerange <01> <ff> endcodespacerange 2 begincidchar <41> 1 <41> 2 endcidchar","")]
    [InlineData("1 begincodespacerange <01> <ff> endcodespacerange","/UseCMap 10 0 R")]
    [InlineData("1 begincodespacerange <8100> <81ff> endcodespacerange","")]
    public void Damaged_or_recursive_CMap_streams_are_bounded(string encoding,string parent)
    {
        const string font = "<< /Subtype /Type0 /Encoding 10 0 R /ToUnicode 9 0 R >>";
        var bytes = Pdf("","BT /F1 10 Tf 10 700 Td (A) Tj ET","","1 beginbfchar <41> <0041> endbfchar",font,
            extraObjects:[$"<< /Length {encoding.Length} {parent} >>\nstream\n{encoding}\nendstream"]);
        Assert.Throws<InvalidDataException>(() => DocumentConverter.Convert(bytes,"damaged.pdf"));
    }

    [Theory]
    [InlineData("Helvetica","Wi",11.66)]
    [InlineData("Arial-BoldMT","Wi",12.22)]
    [InlineData("Times-Roman","Wi",12.22)]
    [InlineData("Courier-Oblique","Wi",12)]
    [InlineData("Symbol","A",7.22)]
    [InlineData("ZapfDingbats","!",9.74)]
    public void Base14_advances_without_width_arrays(string face,string value,double expected)
    {
        var doc = DocumentConverter.Convert(Pdf("",$"BT /F1 10 Tf 20 500 Td ({value}) Tj ET","",
            font:$"<< /Subtype /Type1 /BaseFont /{face} >>"),"sample.pdf");
        var word = Assert.Single(doc.Blocks[0].Words);
        Assert.Equal(expected,word.Box.Right-word.Box.Left,6);
        if (face == "Symbol") Assert.Equal("Α",word.Text);
        if (face == "ZapfDingbats") Assert.Equal("✁",word.Text);
    }

    [Fact]
    public void Substitute_outlines_use_unicode_and_keep_pdf_advances()
    {
        var bytes = Pdf("","BT /F1 12 Tf 25 750 Td (Wi) Tj ET","");
        var fonts = new Dictionary<string,byte[]> { ["Arial"] = File.ReadAllBytes(
            Path.Combine(LocalizationTests.FindRoot(),"src/Dnet.Image/Roboto-Regular.ttf")) };
        var original = DocumentConverter.Convert(bytes,"x.pdf");
        var doc = DocumentConverter.ConvertPdfWithFonts(bytes,"x.pdf",fonts);
        Assert.Equal(original.Blocks[0].Words[0].Box,doc.Blocks[0].Words[0].Box);
        Assert.Equal(2,doc.Blocks[0].Words[0].Glyphs.Count);
        Assert.Equal(1,doc.RenderPage(1).OutlinedWords);
        Assert.Throws<ArgumentException>(() => DocumentConverter.ConvertPdfWithFonts(bytes,"x.pdf",
            new Dictionary<string,byte[]> { ["Bad"] = [0] }));
    }

    [Fact]
    public void Repeated_image_placements_keep_independent_sampling_at_different_scales()
    {
        var doc = DocumentConverter.Convert(Pdf("","q 1 0 0 1 0 791 cm /Pic Do Q q 8 0 0 1 2 791 cm /Pic Do Q","",
            resources:"/XObject << /Pic 10 0 R >>",extraObjects:[
                "<< /Subtype /Image /ColorSpace /DeviceGray /Width 4 /Height 1 /BitsPerComponent 8 /Length 4 >>\nstream\n\0\0\u00ff\u00ff\nendstream"]),"repeat.pdf");
        Assert.Single(doc.Images);
        var row = doc.RenderPage(1,region:new PageRegion(0,0,10,1)).Pixels;
        Assert.InRange(row[0],(byte)127,(byte)128);
        Assert.Equal(0,row[8]);
        Assert.Equal(255,row[36]);
        Assert.True(row[8..].SequenceEqual(doc.RenderPage(1,region:new PageRegion(2,0,8,1)).Pixels));
    }

    [Fact]
    public void Page_png_roundtrips_all_pixels_without_a_second_full_page_allocation()
    {
        const string content = "0.2 0.4 0.8 rg 0 0 612 792 re f 1 0 0 rg 20 60 170 320 re f";
        var doc = DocumentConverter.Convert(Pdf(content,content,"",pageTwo:"/Rotate 90"),"export.pdf");
        var page = doc.RenderPage(1,2);
        _ = page.ToPng();
        long before = GC.GetAllocatedBytesForCurrentThread();
        var png = page.ToPng();
        long allocated = GC.GetAllocatedBytesForCurrentThread()-before;
        Assert.True(allocated < page.Pixels.Length/2,$"PNG allocated {allocated:N0} bytes");
        Check(page,png);
        var tile = doc.RenderPage(2,2,new(39,840,127,211));
        Check(tile,tile.ToPng());

        static void Check(RenderedPage page,byte[] png)
        {
            var decoded = Dnet.Image.ImageBase64.Base64ToImage(Convert.ToBase64String(png));
            Assert.Equal((page.Width,page.Height),(decoded.Width,decoded.Height));
            Assert.True(page.Pixels.SequenceEqual(decoded.Pixels));
        }
    }

    [Theory]
    [InlineData(4)]
    [InlineData(8)]
    [InlineData(16)]
    public void Full_page_background_and_clip_preserve_subpixel_edges_and_nested_masks(int samples)
    {
        const string background = "0.2 0.4 0.8 rg 0 0 m 612 0 l 612 792 l 0 792 l h f";
        const string full = "0 0 612 792 re W n ";
        const string partial = "0.5 0 611.5 792 re W n ";
        byte[] Draw(string clips,string drawing)
        {
            var doc = DocumentConverter.Convert(Pdf("",clips+drawing,""),"clip.pdf");
            return doc.RenderPage(1,1,new(0,0,4,3),samples).Pixels.ToArray();
        }
        var opaque = Draw(full,background);
        Assert.Equal(Enumerable.Repeat(new byte[]{51,102,204,255},12).SelectMany(pixel=>pixel),opaque);
        var edge = Draw(partial,background);
        Assert.InRange(edge[0],(byte)152,(byte)154);
        Assert.Equal(51,edge[4]);
        Assert.Equal(edge,Draw(partial+full,background));
        Assert.Equal(edge,Draw(full+partial,background));
        Assert.Equal(edge,Draw(full,background.Replace("0 0 m","0.5 0 m").Replace("0 792 l","0.5 792 l")));
        Assert.Equal(opaque,Draw(full,"1 0 0 rg 0 0 4 3 re f "+background));
    }

    [Fact]
    public void Cache_reuses_working_buffers_without_carrying_pixels_between_pages()
    {
        static string Form(string box, string group, string resources, string content) =>
            $"<< /Subtype /Form /BBox [{box}] /Group << /S /Transparency {group} >> {resources} /Length {content.Length} >>\nstream\n{content}\nendstream";
        static string Page(int shift) => $"""
            q 60 {300+shift} 300 200 re W n 0.2 0.6 0.9 rg 0 0 612 792 re f Q
            q 1 0 0 1 {80+shift} 420 cm /Knock Do Q
            q /Shade gs 0.1 0.5 0.3 rg 60 100 480 240 re f Q
            BT /F1 40 Tf 1 Tr 0.8 0 0 RG 2 w 60 {260-shift} Td (Stroked) Tj ET
            """;
        const string discs = "1 0 0 rg 20 20 110 110 re f 0 0 1 rg 70 70 110 110 re f";
        var doc = DocumentConverter.Convert(Pdf(Page(40),Page(0),"",
            resources: "/ExtGState << /Half << /ca .5 >> /Shade << /SMask << /S /Luminosity /G 12 0 R >> >> >> /XObject << /Knock 11 0 R >>",
            extraObjects: [
                Form("0 0 200 200","/I true","",discs),
                Form("0 0 200 200","/K true","/Resources << /XObject << /Discs 10 0 R >> /ExtGState << /Half << /ca .5 >> >> >>",
                    "0.9 0.8 0.1 rg 10 10 150 150 re f /Half gs /Discs Do q 1 0 0 1 40 40 cm /Discs Do Q"),
                Form("0 0 612 792","/CS /DeviceGray","","0.2 g 0 0 612 792 re f 1 g 100 120 400 200 re f")]),"layers.pdf");
        Assert.All(doc.Pages,page => Assert.True(page.Groups.Count >= 4 && page.Clips.Count != 0));

        // Each combination is a separate cache entry, so every call renders with the arrays of the previous page.
        (int Page,int Samples)[] renders = [(1,8),(2,8),(1,4),(2,4),(1,16),(2,16)];
        long Run(PageRenderCache? cache,List<RenderedPage> pages)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            foreach (var (page,samples) in renders)
            {
                pages.Add(cache?.RenderPage(page,samples:samples) ?? doc.RenderPage(page,samples:samples));
            }
            return GC.GetAllocatedBytesForCurrentThread()-before;
        }
        Run(null,[]);
        List<RenderedPage> direct = [], cached = [];
        long directBytes = Run(null,direct);
        long cachedBytes = Run(new PageRenderCache(doc,3*612*792*4),cached);
        for (int i = 0; i < renders.Length; i++) Assert.True(direct[i].Pixels.SequenceEqual(cached[i].Pixels));
        Assert.False(direct[0].Pixels.SequenceEqual(direct[1].Pixels));
        // The six rasters take 11.6 MiB. Layers, shapes and masks add 30 MiB to the direct renders.
        Assert.InRange(cachedBytes,1,directBytes/2);
    }

    [Fact]
    public void Page_regions_match_full_raster_and_cache_respects_budget()
    {
        var doc = DocumentConverter.Convert(Pdf("", """
            0 0 1 rg 0 650 90 130 re f
            q 10 710 70 40 re W n 1 0 0 rg 0 700 m 100 700 l 40 780 l f Q
            4 w 1 1 0 RG 25 760 m 85 710 l S
            q 40 0 0 12 30 725 cm BI /W 2 /H 1 /BPC 8 /CS /RGB /F /AHx ID ff000000ff00> EI Q
            BT /F1 14 Tf 10 735 Td (Hello) Tj ET
            ""","",pageTwo:"/Rotate 90"),"sample.pdf");
        var full = doc.RenderPage(1,scale:2);
        Assert.Equal(1224,full.Width);
        Assert.Equal(1584,full.Height);
        Assert.True(full.ToPng().AsSpan().StartsWith((ReadOnlySpan<byte>)[137,80,78,71,13,10,26,10]));
        var rect = new PageRegion(57,73,80,90);
        var cache = new PageRenderCache(doc,80*90*4);
        var tile = cache.RenderPage(1,2,rect);
        Assert.Same(tile,cache.RenderPage(1,2,rect));
        for (int y = 0; y < tile.Height; y++)
            Assert.True(tile.Pixels.Slice(4*y*80,320).SequenceEqual(
                full.Pixels.Slice(4*((73+y)*1224+57),320)));
        var snapshot = tile.Pixels.ToArray();
        var rotated = cache.RenderPage(2,2,rect);
        Assert.True(tile.Pixels.SequenceEqual(snapshot));
        Assert.Equal((90,80),(rotated.Width,rotated.Height));
        Assert.NotSame(tile,cache.RenderPage(1,2,rect));
        Assert.Equal(80,doc.RenderPage(1,100,rect,16).Width);
        Assert.Throws<InvalidOperationException>(() => doc.RenderPage(1,100));
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.RenderPage(1,double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.RenderPage(1,1,new(-1,0,1,1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.RenderPage(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.RenderPage(1,samples:3));
    }

    [Theory]
    [InlineData("Times-Bold","W%")]
    [InlineData("Helvetica","ÆÆ")]
    public void Full_em_advances_from_minified_metrics_keep_their_exponents(string name,string text)
    {
        var doc = DocumentConverter.Convert(Pdf("","BT /F1 20 Tf 10 692 Td ("+text+") Tj ET","",
            font:$"<< /Subtype /Type1 /BaseFont /{name} /Encoding /WinAnsiEncoding >>"),"full.pdf");
        var box = Assert.Single(doc.Blocks[0].Words).Box;
        Assert.Equal(40,box.Right-box.Left,5);
    }

    [Theory]
    [InlineData("Courier","FoxitFixed")]
    [InlineData("Courier-Bold","FoxitFixedBold")]
    [InlineData("Courier-Oblique","FoxitFixedItalic")]
    [InlineData("Courier-BoldOblique","FoxitFixedBoldItalic")]
    [InlineData("Times-Roman","FoxitSerif")]
    [InlineData("Times-Italic","FoxitSerifItalic")]
    [InlineData("Times-Bold","FoxitSerifBold")]
    [InlineData("Times-BoldItalic","FoxitSerifBoldItalic")]
    [InlineData("Helvetica","LiberationSansRegular")]
    [InlineData("Helvetica-Oblique","LiberationSansItalic")]
    [InlineData("Helvetica-Bold","LiberationSansBold")]
    [InlineData("Helvetica-BoldOblique","LiberationSansBoldItalic")]
    [InlineData("Symbol","FoxitSymbol")]
    [InlineData("ZapfDingbats","FoxitDingbats")]
    public void Standard_fallback_matches_the_corresponding_embedded_face(string name,string file)
    {
        const string text = "BT /F1 20 Tf 20 702 Td (Wi0123) Tj ET";
        string font = $"<< /Subtype /Type1 /BaseFont /{name} "+(name is "Symbol" or "ZapfDingbats" ? "" : "/Encoding /WinAnsiEncoding ");
        bool ttf = file.StartsWith("Liberation",StringComparison.Ordinal);
        var bytes = File.ReadAllBytes(Path.Combine(LocalizationTests.FindRoot(),"src/Dnet.Docling.Rendering",file+(ttf ? ".ttf" : ".pfb")));
        var actual = DocumentConverter.Convert(Pdf("",text,"",font:font+">>"),"base.pdf");
        var expected = DocumentConverter.Convert(Pdf("",text,"",font:font+$"/FontDescriptor << /FontFile{(ttf ? 2 : 3)} 10 0 R >> >>",
            fontFile:bytes),"embedded.pdf");
        Assert.Equal(6,Assert.Single(expected.Blocks[0].Words).Glyphs.Count);
        Assert.Empty(Assert.Single(actual.Blocks[0].Words).Glyphs);
        var region = new PageRegion(10,60,100,50);
        var reference = expected.RenderPage(1,region:region).Pixels;
        var pixels = actual.RenderPage(1,region:region).Pixels;
        int worst = 0, count = 0;
        for (int i = 0; i < pixels.Length; i++)
            if (reference[i] != pixels[i]) { worst = Math.Max(worst,Math.Abs(reference[i]-pixels[i])); count++; }
        Assert.True(worst <= 1 && count <= 30,$"{name}: {count} channels, max delta {worst}");
    }

    [Fact]
    public void Normal_annotation_appearance_uses_selected_state_matrix_and_screen_flags()
    {
        const string ops = "1 0 0 rg 0 0 20 10 re f BT /F1 6 Tf 1 4 Td (Yes) Tj ET";
        const string widget = "/Subtype /Widget /Rect [20 700 50 760] /AP << /N << /On 10 0 R >> >>";
        var doc = DocumentConverter.Convert(Pdf("","BT /F1 10 Tf 100 650 Td (Body) Tj ET","",
            pageOne:$"/Annots [<< {widget} /AS /On >> << {widget} /AS /On /F 32 >> << {widget} /AS /Off >>]",
            extraObjects:[$"<< /BBox [0 0 20 10] /Matrix [0 1 -1 0 10 0] /Length {ops.Length} >>\nstream\n{ops}\nendstream"]),"a.pdf");
        Assert.Equal("Body",Assert.Single(doc.Blocks).Text);
        Assert.Equal("Yes",Assert.Single(doc.Pages[0].ArtifactWords).Text);
        Assert.Single(doc.Pages[0].Shapes);
        var image = doc.RenderPage(1);
        Assert.Equal(0,image.Pixels[(40*612+25)*4+1]);
        Assert.Equal(255,image.Pixels[(40*612+51)*4+1]);
    }

    [Fact]
    public void Widgets_inherit_values_and_exclude_passwords_from_appearance()
    {
        var doc = DocumentConverter.Convert(Pdf("","","",pageOne:"""
            /Annots [<< /Subtype /Widget /Rect [0 0 100 20] /Parent << /FT /Tx /V (Visible) >> >>
            << /Subtype /Widget /Rect [0 20 100 40] /Parent << /FT /Tx /Ff 8192 /V (Secret) >> >>
            << /Subtype /Highlight /CA .4 /Rect [5 10 20 30] >>]
            """),"fields.pdf");
        Assert.Equal("Visible",Assert.Single(doc.Pages[0].ArtifactWords).Text);
        Assert.DoesNotContain("Secret",doc.ToJson(true));
        Assert.Equal(.4,doc.Pages[0].Shapes[^1].Paint!.Value.Opacity);
    }

    [Fact]
    public void Requested_widget_regeneration_replaces_stale_ink_with_inherited_clipped_text()
    {
        const string stale = "BT /F1 6 Tf 1 4 Td (Stale) Tj ET";
        var doc = DocumentConverter.Convert(Pdf("","BT /F1 10 Tf 100 650 Td (Body) Tj ET","",
            catalog:"/AcroForm << /DA (/F1 10 Tf 1 0 0 rg) /DR << /Font << /F1 8 0 R >> >> /Q 2 /NeedAppearances true >>",
            pageOne:"""
            /Annots [<< /Subtype /Widget /Rect [20 700 120 750] /Parent << /FT /Tx /Ff 4096 /V (A\r\nB) >>
              /MK << /BG [0 1 0] /BC [0] >> /BS << /W 1 >> /AP << /N 10 0 R >> >>]
            """,extraObjects:[$"<< /BBox [0 0 20 10] /Length {stale.Length} >>\nstream\n{stale}\nendstream"]),"a.pdf");
        Assert.Equal("Body",Assert.Single(doc.Blocks).Text);
        var page = doc.Pages[0];
        Assert.Equal(["A","B"],page.ArtifactWords.Select(w => w.Text));
        Assert.All(page.ArtifactWords,w =>
        {
            Assert.Equal(118,w.Box.Right,5);
            Assert.Equal(new DocumentTextStyle("Helvetica",10,0xff0000),w.Style);
            Assert.True(w.Paint!.Value.Clip > 0);
        });
        Assert.Equal(12,page.ArtifactWords[1].Box.Top-page.ArtifactWords[0].Box.Top,5);
        Assert.Equal(5,page.Shapes.Count);
        Assert.Equal(0x00ff00,page.Shapes[0].Rgb);
        Assert.Equal(255,doc.RenderPage(1).Pixels[(60*612+25)*4+1]);
    }

    [Fact]
    public void Widget_fallback_draws_choice_labels_comb_cells_button_captions_and_selected_marks()
    {
        var doc = DocumentConverter.Convert(Pdf("","","",pageOne:"""
            /Annots [<< /Subtype /Widget /Rect [10 700 110 720] /FT /Ch /Ff 131072 /Opt [[(us) (America)]] /V (us) >>
            << /Subtype /Widget /Rect [10 650 114 670] /FT /Tx /Ff 16777216 /MaxLen 4 /DV (ABCDe) >>
            << /Subtype /Widget /Rect [10 600 30 620] /FT /Btn /Ff 32768 /AS /On >>
            << /Subtype /Widget /Rect [40 600 60 620] /FT /Btn /AS /Off >>
            << /Subtype /Widget /Rect [80 600 100 620] /FT /Btn /V /Yes >>
            << /Subtype /Widget /Rect [10 550 110 570] /FT /Btn /Ff 65536 /MK << /CA (Run) >> >>]
            """),"a.pdf");
        var page = doc.Pages[0];
        Assert.Equal(["America","A","B","C","D","Run"],page.ArtifactWords.Select(w => w.Text));
        for (int i = 0; i < 4; i++)
        {
            var box = page.ArtifactWords[1+i].Box;
            Assert.Equal(24.5+25*i,(box.Left+box.Right)/2,5);
        }
        Assert.Equal(3,page.Shapes.Count);
        Assert.NotNull(page.Shapes[0].Path);
        var image = doc.RenderPage(1);
        Assert.Equal(0,image.Pixels[(182*612+20)*4]);
        Assert.Equal(255,image.Pixels[(182*612+50)*4]);
    }

    [Fact]
    public void Widget_lists_scroll_and_highlight_by_index_and_multiline_fields_wrap_at_words()
    {
        var doc = DocumentConverter.Convert(Pdf("","","",catalog:"/AcroForm << /DA (/Helv 10 Tf) >>",
            pageOne:"""
            /Annots [<< /Subtype /Widget /Rect [20 688 120 740] /FT /Ch /Ff 2097152
                /Opt [(Zero) [(x) (One)] () [(x) (Two)] (Three) (Four)] /TI 1 /I [3 4] /V [(x) (Three)] >>
                << /Subtype /Widget /Rect [20 600 46 640] /FT /Tx /Ff 4096 /V (One Two) >>]
            """),"a.pdf");
        var page = doc.Pages[0];
        Assert.Equal(["One","Two","Three","One","Two"],page.ArtifactWords.Select(w => w.Text));
        Assert.Equal([78d,90d],page.Shapes.Select(s => s.Y1));
        Assert.Equal(12,page.ArtifactWords[4].Box.Top-page.ArtifactWords[3].Box.Top,5);
    }

    [Fact]
    public void Uncolored_stencil_uses_parent_ink_and_neighboring_tile()
    {
        const string ops = "8 0 5 5 re f";
        var doc = DocumentConverter.Convert(Pdf("","/Stencil cs 1 0 0 /Tile scn 0 0 40 40 re f","",
            resources:"/ColorSpace << /Stencil [/Pattern /DeviceRGB] >> /Pattern << /Tile 10 0 R >>",
            extraObjects:[$"<< /PatternType 1 /PaintType 2 /TilingType 1 /XStep 10 /YStep 10 /BBox [0 0 15 10] /Length {ops.Length} >>\nstream\n{ops}\nendstream"]),"tile.pdf");
        foreach (var copy in new[] { doc,DocumentConverter.Convert(Encoding.UTF8.GetBytes(doc.ToJson(true)),"copy.json") })
        {
            var shape = Assert.Single(copy.Pages[0].Shapes);
            Assert.Equal(0xff0000,shape.ColorAt(11,790));
            Assert.Null(shape.ColorAt(15,790));
            Assert.Equal(0xff0000,shape.ColorAt(19,790));
        }
    }

    [Fact]
    public void Jpx_high_precision_reversible_gray_rounds_after_inverse_transform()
    {
        // OpenJPEG 2.5.4, one 4x2 tile, sixteen unsigned bits, two resolutions.
        var stream = Convert.FromBase64String("/0//UQApAAAAAAAEAAAAAgAAAAAAAAAAAAAABAAAAAIAAAAAAAAAAAABDwEB/1IADAAAAAEAAQQEAAH/XAAHQICIiJD/ZAAlAAFDcmVhdGVkIGJ5IE9wZW5KUEVHIHZlcnNpb24gMi41LjT/kAAKAAAAAAAzAAH/k8/8MBQFmNoYf8f+GA0f+GAsf+JAoAR1rhb/fwYwzmp4BWnKbkT/2Q==");
        Assert.Equal(new byte[] {0,255,128,64,4,48,178,233},WaveletPixels(stream,4,2,1));
    }

    [Fact]
    public void Jbig2_striped_page_uses_stripe_relative_region_origins()
    {
        const string region = "260001000000190000000800000004000000000000000000012efd286e002002";
        var data = Convert.FromHexString("000000013000010000001300000008ffffffff0000000000000000008004"+
            "00000002"+region+"000000033200010000000400000003"+"00000004"+region);
        var image = DocumentConverter.Convert(Jbig2Pdf(data,8,8),"striped.pdf").Images.Single();
        var png = image.Bytes.ToArray();
        using var z = new ZLibStream(new MemoryStream(png,41,BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(33))),CompressionMode.Decompress);
        byte[] raw = new byte[72];
        z.ReadExactly(raw);
        Assert.Contains((byte)255,raw[..36]);
        Assert.Equal(raw[..36],raw[36..]);
    }

    [Fact]
    public void Rgb_output_profile_calibrates_matching_device_colors()
    {
        var bytes = LinearProfile();
        var doc = DocumentConverter.Convert(Pdf("",".5 .5 .5 rg 1 1 2 2 re f .5 g 2 2 3 3 re f","",
            catalog:"/OutputIntents [<< /S /GTS_PDFA1 /DestOutputProfile 10 0 R >>]",
            extraObjects:[$"<< /N 3 /Length {bytes.Length} >>\nstream\n{Encoding.Latin1.GetString(bytes)}\nendstream"]),"icc.pdf");
        Assert.Equal([0xbcbcbc,0x808080],doc.Pages[0].Shapes.Select(s => s.Rgb));
    }

    [Theory]
    [InlineData("05D105D0","אב","בא")]
    [InlineData("0645062706440633","سلام","مالس")]
    [InlineData("D83DDE0005D0","א😀","😀א")]
    public void Reversed_chars_separates_logical_text_from_visual_order(string hex,string logical,string visual)
    {
        var doc = DocumentConverter.Convert(Pdf("",$"BT /F1 14 Tf 50 600 Td /ReversedChars BMC <FEFF{hex}> Tj EMC ET",""),"rtl.pdf");
        Assert.Equal(logical,doc.Blocks[0].Text);
        Assert.Equal(visual,doc.Blocks[0].Words[0].Text);
    }

    [Fact]
    public void Fallback_coverage_rotates_with_the_baseline_in_a_tile()
    {
        const string ops = """
            BT /F1 20 Tf 1 0 0 1 50 320 Tm (FORM) Tj ET
            BT /F1 20 Tf 0 1 -1 0 200 100 Tm (FORM) Tj ET
            """;
        var doc = DocumentConverter.Convert(Pdf("",ops,"",font:"<< /Subtype /Type1 /BaseFont /Helvetica /FirstChar 70 /Widths [500 500 500 500 500 500 500 500 500 500 500 500 500] >>"),"rotated.pdf");
        var flat = doc.RenderPage(1,3,new(150,1365,120,60));
        var turned = doc.RenderPage(1,3,new(549,1956,60,120));
        Assert.Contains((byte)0,flat.Pixels.ToArray());
        for (int y = 0; y < 60; y++)
            for (int x = 0; x < 120; x++)
                Assert.InRange(Math.Abs(flat.Pixels[4*(120*y+x)]-turned.Pixels[4*(60*(119-x)+y)]),0,1);
    }

    [Fact]
    public void Shading_channels_and_pattern_transparency_do_not_leak_into_next_fill()
    {
        var doc = DocumentConverter.Convert(Pdf("","/Pattern cs /P scn 0 0 100 50 re f 0 g 0 0 1 1 re f","",resources:"""
            /Pattern << /P << /PatternType 2 /ExtGState << /ca .25 /BM /Multiply >>
            /Shading << /ShadingType 2 /ColorSpace /DeviceRGB /Coords [0 0 100 0] /Function [
            << /FunctionType 2 /Domain [0 1] /N 1 >>
            << /FunctionType 2 /Domain [0 1] /N 2 >>
            << /FunctionType 2 /Domain [0 1] /C0 [1] /C1 [0] /N 1 >> ] >> >> >>
            """),"pattern.pdf");
        var shapes = doc.Pages[0].Shapes;
        Assert.Equal(0x80407f,shapes[0].ColorAt(50,775));
        Assert.Equal("Multiply",shapes[0].Paint!.Value.BlendMode);
        Assert.Equal(.25,shapes[0].Paint!.Value.Opacity);
        Assert.Equal(1,shapes[1].Paint!.Value.Opacity);
        Assert.Equal("Normal",shapes[1].Paint!.Value.BlendMode);
    }

    private static byte[] Pdf(string end, string start, string more, string? cmap = null, string? font = null, byte[]? fontFile = null,
        string resources = "", string catalog = "", string pageOne = "", string pageTwo = "", params string[] extraObjects)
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
            $"<< /Type /Catalog /Pages 2 0 R {catalog}>>",
            $"<< /Type /Pages /Kids [4 0 R 3 0 R] /Count 2 /MediaBox [0 0 612 792] /Resources << /Font << /F1 8 0 R >> {resources} >> >>",
            $"<< /Type /Page /Parent 2 0 R /Contents 5 0 R {pageTwo}>>",
            $"<< /Type /Page /Parent 2 0 R /Contents [6 0 R 7 0 R] {pageOne}>>",
            StreamObject(end), StreamObject(start), StreamObject(more),
            font ?? (cmap == null ? "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>"
                         : "<< /Type /Font /Subtype /Type0 /ToUnicode 9 0 R >>"),
            StreamObject(cmap ?? "")
        ];
        if (extraObjects.Length > 0) objects = [.. objects, .. extraObjects];
        if (fontFile != null)
        {
            string stream = StreamObject(Encoding.Latin1.GetString(fontFile));
            if (font?.Contains("/FontFile3") == true)
            {
                string subtype = fontFile.AsSpan().StartsWith("OTTO"u8) ? "OpenType" :
                    font.Contains("/CIDFontType0") ? "CIDFontType0C" : "Type1C";
                stream = stream.Replace("<< /Length", $"<< /Subtype /{subtype} /Length");
            }
            objects = [.. objects, stream];
        }
        var pdf = new StringBuilder("%PDF-1.6\n");
        var xref = new StringBuilder($"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        for (int i = 0; i < objects.Length; i++)
        {
            xref.Append($"{pdf.Length:D10} 00000 n \n");
            pdf.Append($"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }
        int offset = pdf.Length;
        pdf.Append(xref).Append($"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{offset}\n%%EOF\n");
        return Encoding.Latin1.GetBytes(pdf.ToString());
    }
}
