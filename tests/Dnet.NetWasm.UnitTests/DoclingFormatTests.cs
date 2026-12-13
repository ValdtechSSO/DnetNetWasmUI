using Dnet.Docling;
using System.IO.Compression;
using System.Text;

namespace Dnet.NetWasm.UnitTests;

public sealed class DoclingFormatTests
{
    static DoclingDocument Text(string ext, string value) => DocumentConverter.Convert(Encoding.UTF8.GetBytes(value), "sample." + ext);

    static DoclingDocument Package(string ext, params (string Path, string Value)[] parts) =>
        DocumentConverter.Convert(Archive(parts), "sample." + ext);

    static byte[] Archive(params (string Path, string Value)[] parts)
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, true))
            foreach (var part in parts)
            {
                using var stream = zip.CreateEntry(part.Path).Open();
                stream.Write(part.Value.StartsWith("base64:", StringComparison.Ordinal)
                    ? Convert.FromBase64String(part.Value[7..]) : Encoding.UTF8.GetBytes(part.Value));
            }
        return buffer.ToArray();
    }

    [Theory]
    [InlineData("word/document.xml")]
    [InlineData("/word/file")]
    [InlineData("word/./file")]
    [InlineData("word/../file")]
    [InlineData("word//file")]
    [InlineData("word\\file")]
    [InlineData("C:/file")]
    public void Package_rejects_duplicate_or_ambiguous_names(string path)
    {
        Assert.Throws<InvalidDataException>(() => Package("docx", ("word/document.xml","<document><body/></document>"), (path,"")));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Package_checks_consumed_xml_and_media_and_recovers_after_corruption(bool media)
    {
        var bytes = Archive(("word/",""), ("word/_rels/document.xml.rels",
            "<Relationships><Relationship Id='im' Target='media/image.png'/></Relationships>"),
            ("word/document.xml","<document><body><p><r><drawing><blip embed='im'/></drawing></r></p></body></document>"),
            ("word/media/image.png","base64:iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII="));
        int image = bytes.AsSpan().LastIndexOf("PK\u0001\u0002"u8);
        int part = media ? image : bytes.AsSpan(0,image).LastIndexOf("PK\u0001\u0002"u8);
        Assert.True(part > 0);
        bytes[part + 16] ^= 1; // CRC in the central directory. The payload is still well formed.
        using var input = new MemoryStream(bytes);
        await Assert.ThrowsAsync<InvalidDataException>(() => DocumentConverter.ConvertAsync(input,"bad.docx"));
        Assert.True(input.CanRead);
        bytes[part + 16] ^= 1;
        input.Position = 0;
        Assert.Single((await DocumentConverter.ConvertAsync(input,"ok.docx")).Images);
    }

    [Fact]
    public void Package_bounds_attributes_per_element()
    {
        string attributes = string.Concat(Enumerable.Range(0,1024).Select(i => $" a{i}='x'"));
        Package("docx", ("word/document.xml",$"<document{attributes}><body/></document>"));
        Assert.Throws<InvalidDataException>(() => Package("docx", ("word/document.xml",$"<document{attributes} extra='x'><body/></document>")));
    }

    [Fact]
    public void Markdown_checks_the_final_block_including_separators_and_heading_markers()
    {
        const int size = 1024 * 1024;
        var document = Text("md",string.Join("\n\n",Enumerable.Repeat("a",32)));
        string chunk = new('x',size-2);
        for (int i = 0; i < 32; i++) document = document.WithText(i,chunk);
        // 32 blocks and 31 separators leave two characters. A level-two heading needs three.
        var oversized = document.WithText(31,chunk,2);
        Assert.Throws<InvalidOperationException>(() => oversized.ToMarkdown());
        Assert.Throws<InvalidOperationException>(() => oversized.ToDoclingMarkdown());
    }

    [Fact]
    public void Raw_csv_preserves_formula_like_text()
    {
        Assert.Equal("name,value\r\nlocal,=1+1",Text("csv","name,value\nlocal,=1+1").Blocks[0].ToCsv());
    }

    [Fact]
    public void Word_accepts_revisions_once_and_resolves_inherited_layout_and_field_results()
    {
        var doc = Package("docx",("word/styles.xml","""
            <styles><style styleId="Base"><pPr><jc val="right"/></pPr>
            <rPr><sz val="24"/><color val="117733"/></rPr></style>
            <style styleId="Body"><basedOn val="Base"/></style>
            <style styleId="Accent"><rPr><i/></rPr></style></styles>
            """),("word/document.xml","""
            <document><body>
            <del><p><r><t>Old</t><br type="page"/></r></p></del>
            <p><pPr><pStyle val="Body"/></pPr>
            <moveFrom><r><t>Before</t></r></moveFrom><moveTo><r><t>New</t><noBreakHyphen/></r></moveTo>
            <fldSimple instr="DATE"><r><t>date</t></r></fldSimple>
            <r><rPr><vanish/></rPr><t>Hidden</t></r>
            <hyperlink anchor="details"><r><t> Link</t></r></hyperlink></p>
            <AlternateContent><Choice><p><r><rPr><rStyle val="Accent"/></rPr><t>Choice</t></r></p></Choice>
            <Fallback><p><r><t>Duplicate</t></r></p></Fallback></AlternateContent>
            <sectPr><pgSz w="4000" h="4000"/><pgMar left="200" top="200" right="200" bottom="200"/></sectPr>
            </body></document>
            """));
        Assert.Equal(["New‑date[ Link](#details)","*Choice*"],doc.Blocks.Select(b => b.Text));
        Assert.Single(doc.Pages);
        var last = doc.Blocks[0].Words[^1];
        Assert.Equal(190,last.Box.Right,4);
        Assert.Equal(12,last.Style!.Size);
        Assert.Equal(0x117733,last.Style.Rgb);
    }

    [Fact]
    public void Word_column_grid_widths_are_scaled_inside_the_section()
    {
        var doc = Package("docx",("word/document.xml","""
            <document><body><tbl><tblGrid><gridCol w="600"/><gridCol w="1800"/></tblGrid>
            <tr><tc><p><r><t>A</t></r></p></tc><tc><p><r><t>B</t></r></p></tc></tr></tbl>
            <sectPr><pgSz w="4000" h="4000"/><pgMar left="200" top="200" right="200" bottom="200"/></sectPr></body></document>
            """));
        Assert.Equal(57,doc.Blocks[0].Words[1].Box.Left,4);
    }

    [Fact]
    public void PowerPoint_group_coordinates_flip_rotated_pictures_and_paint_vector_shapes()
    {
        var doc = Package("pptx",
            ("ppt/presentation.xml","<presentation><sldSz cx='5080000' cy='2540000'/><sldId/></presentation>"),
            ("ppt/slides/_rels/slide1.xml.rels","<Relationships><Relationship Id='p' Target='../media/test.png'/></Relationships>"),
            ("ppt/media/test.png","base64:iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII="),
            ("ppt/slides/slide1.xml","""
                <sld><spTree><grpSp><grpSpPr><xfrm flipH="1">
                <off x="127000" y="254000"/><ext cx="2540000" cy="1270000"/>
                <chOff x="127000" y="0"/><chExt cx="1270000" cy="635000"/></xfrm></grpSpPr>
                <sp><spPr><xfrm><off x="127000" y="127000"/><ext cx="381000" cy="254000"/></xfrm>
                <prstGeom prst="triangle"/><solidFill><srgbClr val="115533"/></solidFill>
                <ln w="25400"><solidFill><srgbClr val="990000"/></solidFill></ln></spPr>
                <p><t>Plan</t></p></sp>
                <pic><blip embed="p"/><spPr><xfrm rot="5400000"><off x="127000" y="127000"/><ext cx="381000" cy="254000"/></xfrm></spPr></pic>
                </grpSp></spTree></sld>
                """));
        foreach (var copy in new[] { doc,Text("json",doc.ToJson(true)) })
        {
            Assert.Equal(new DocumentBox(150,40,210,80),copy.Blocks[0].Box);
            var shapes = copy.Pages[0].Shapes;
            Assert.Equal(4,shapes.Count);
            Assert.Equal(3,shapes[0].Path!.Segments.Count);
            Assert.Equal(0x990000,shapes[1].Rgb);
            var pic = copy.Blocks[1];
            Assert.Equal(new DocumentBox(160,30,200,90),pic.Box);
            var m = pic.ImageTransform!.Value;
            Assert.Equal(60,m.B,6);
            Assert.Equal(40,m.C,6);
            Assert.Equal(160,m.E,6);
        }
    }

    [Fact]
    public void Sheet_preview_uses_merged_widths_hidden_rows_and_cell_styles_without_losing_values()
    {
        var doc = Package("xlsx",("xl/workbook.xml","<book><sheet name='Data'/></book>"),
            ("xl/styles.xml","""
                <styleSheet><fonts><font><color rgb="ff336699"/><sz val="14"/></font></fonts>
                <fills><fill><patternFill patternType="solid"><fgColor rgb="ffeeaa"/></patternFill></fill></fills>
                <cellXfs><xf fontId="0" fillId="0"><alignment horizontal="center" vertical="center"/></xf></cellXfs></styleSheet>
                """),
            ("xl/worksheets/sheet1.xml","""
                <worksheet><cols><col min="1" max="2" width="12"/></cols>
                <row r="1" ht="30"><c r="A1" s="0"><v>10</v></c></row>
                <row r="2" hidden="1"><c r="A2"><v>20</v></c></row>
                <mergeCell ref="A1:B1"/></worksheet>
                """));
        var page = Assert.Single(doc.Pages);
        Assert.Equal(150,page.Width);
        Assert.Equal(46,page.Height);
        Assert.Contains(page.Shapes,s=>s.Rgb == 0xffeeaa && s.X2-s.X1 == 134);
        var word = Assert.Single(doc.Blocks[1].Words);
        Assert.Equal(0x336699,word.Style!.Rgb);
        Assert.Equal(75,(word.Box.Left+word.Box.Right)/2,3);
        Assert.Contains("20",doc.ToMarkdown());
        Assert.Equal("10",Assert.Single(Text("json",doc.ToJson(true)).Blocks[1].Words).Text);
    }

    [Fact]
    public void Word_justification_and_slide_alignment_move_the_visible_words()
    {
        var word = Package("docx",("word/document.xml","""
            <document><body><p><pPr><jc val="both"/></pPr><r><t>aaaa bbbb cccc dddd eeee</t></r></p>
            <sectPr><pgSz w="2000" h="4000"/><pgMar left="200" top="200" right="200" bottom="200"/></sectPr>
            </body></document>
            """));
        var words = word.Blocks[0].Words;
        Assert.Equal(90,words.Where(w => w.Box.Top == words[0].Box.Top).Last().Box.Right,3);
        var slides = Package("pptx",("ppt/presentation.xml","<presentation><sldSz cx='2540000' cy='1270000'/><sldId/></presentation>"),
            ("ppt/slides/slide1.xml","""
            <sld><sp><spPr><xfrm><off x="0" y="0"/><ext cx="2540000" cy="1270000"/></xfrm></spPr>
            <txBody><bodyPr anchor="b"/><p><pPr algn="r"/><r><t>Text</t></r></p></txBody></sp></sld>
            """));
        var box = Assert.Single(slides.Blocks[0].Words).Box;
        Assert.Equal(200,box.Right,3);
        Assert.Equal(100,box.Bottom,3);
    }

    [Fact]
    public void Docling_markdown_preserves_titles_offsets_word_sections_and_omits_sheet_labels()
    {
        var doc = Package("docx",("word/document.xml","""
            <document><body>
              <p><pPr><pStyle val="Title"/></pPr><r><t>Report</t></r></p>
              <p><pPr><pStyle val="Heading1"/></pPr><r><t>One</t></r></p>
              <p><pPr><pStyle val="Heading2"/></pPr><r><t>Two</t></r></p>
              <p><pPr><pStyle val="Heading6"/></pPr><r><t>Six</t></r></p>
            </body></document>
            """));
        foreach (var copy in new[] { doc,Text("json",doc.ToJson(true)) })
        {
            Assert.Equal("# Report\n\n## One\n\n### Two\n\n###### Six",copy.ToDoclingMarkdown());
            Assert.Equal("# Report\n\n# One\n\n## Two\n\n###### Six",copy.ToMarkdown());
        }
        var workbook = Package("xlsx",("xl/workbook.xml","<book><sheet name='A'/><sheet name='B'/></book>"),
            ("xl/worksheets/sheet1.xml","<sheet><row><c><v>4</v></c></row></sheet>"),
            ("xl/worksheets/sheet2.xml","<sheet><row><c><v>5</v></c></row></sheet>"));
        foreach (var copy in new[] { workbook,Text("json",workbook.ToJson(true)) })
        {
            Assert.Equal(copy.Blocks[1].Text+"\n\n"+copy.Blocks[3].Text,copy.ToDoclingMarkdown());
            Assert.Contains("# B",copy.ToMarkdown());
            Assert.Equal("B",copy.Blocks[2].Text);
        }
    }

    [Fact]
    public void Workbook_names_use_local_scope_and_keep_absolute_ranges_in_shared_formulas()
    {
        var doc = Package("xlsx",("xl/workbook.xml","""
            <book><sheet name="Q 1"/><sheet name="Report"/>
            <definedNames>
              <definedName name="Sales">'Q 1'!$A$1:$A$2</definedName>
              <definedName name="Rate">2</definedName>
              <definedName name="Rate" localSheetId="1">3</definedName>
              <definedName name="Loop">Loop+1</definedName>
            </definedNames></book>
            """),("xl/worksheets/sheet1.xml","""
            <sheet><row><c><v>4</v></c><c><f>Rate*A1</f></c></row><row><c><v>6</v></c></row></sheet>
            """),("xl/worksheets/sheet2.xml","""
            <sheet><row><c><v>1</v></c><c><f t="shared" si="2">SUM(sales)*Rate+A1</f></c>
            <c t="b"><f>AND(B1&gt;20,NOT(FALSE),TRUE())</f></c><c><f>IF(C1,POWER(3,2),0)</f></c>
            <c><f>Loop</f></c><c><f>SUM(ExternalRate)</f></c></row>
            <row><c><v>2</v></c><c><f t="shared" si="2"/></c>
            <c><f>ROUNDUP(-1.04,1)</f></c><c><f>ROUNDDOWN(29,-1)</f></c>
            <c><f>INT(-1.5)+SQRT(9)</f></c><c t="b"><f>OR(FALSE,0)</f></c></row></sheet>
            """));
        Assert.Equal("8",doc.Blocks[1].Rows[0][1]);
        Assert.Equal(["1","31","TRUE","9","=Loop","=SUM(ExternalRate)"],doc.Blocks[3].Rows[0]);
        Assert.Equal(["2","32","-1.1","20","1","FALSE"],doc.Blocks[3].Rows[1]);
    }

    [Fact]
    public void Excel_distinguishes_elapsed_time_custom_dates_and_clock_values()
    {
        var doc = Package("xlsx",("xl/workbook.xml","<book><sheet name='Data'/></book>"),
            ("xl/styles.xml","""
                <styles><numFmts><numFmt numFmtId="165" formatCode="dd/mm/yyyy hh:mm:ss"/></numFmts>
                <cellXfs><xf numFmtId="165"/><xf numFmtId="46"/><xf numFmtId="18"/></cellXfs></styles>
                """),("xl/worksheets/sheet1.xml","""
                <sheet><row><c s="0"><v>61.5</v></c><c s="1"><v>2.25</v></c><c s="2"><v>0.75</v></c></row></sheet>
                """));
        Assert.Equal(["01/03/1900 12:00:00","54:00:00","6:00 PM"],doc.Blocks[1].Rows[0]);
    }

    [Fact]
    public void Excel_places_merged_ranges_and_sparse_rows_and_translates_shared_references()
    {
        var doc = Package("xlsx",("xl/workbook.xml","<book><sheet name='Data'/></book>"),
            ("xl/worksheets/sheet1.xml","""
                <sheet><row r="1"><c r="A1"><v>5</v></c><c r="D1"><v>4</v></c><c r="E1"><v>2</v></c></row>
                <row r="3"><c r="A3"><v>3</v></c><c r="B3"><f t="shared" si="1" ref="B3:C4">$A3*D$1+$A$1</f></c>
                <c r="C3"><f t="shared" si="1"/></c></row>
                <row r="4"><c><v>9</v></c><c r="B4"><f t="shared" si="1"/></c><c r="C4"><f t="shared" si="1"/></c></row>
                <mergeCells><mergeCell ref="A1:C2"/></mergeCells></sheet>
                """));
        foreach (var copy in new[] { doc,Text("json",doc.ToJson(true)) })
        {
            var grid = copy.Blocks[1];
            Assert.Equal((0,0,2,3),grid.CellSpan(1,2));
            Assert.Equal(4,grid.Rows.Count);
            Assert.Equal(["3","17","11"],grid.Rows[2].Take(3));
            Assert.Equal(["9","41","23"],grid.Rows[3].Take(3));
        }
    }

    [Fact]
    public void Excel_conditionals_evaluate_only_the_selected_branch_and_preserve_invalid_expressions()
    {
        var doc = Package("xlsx",("xl/workbook.xml","<book><sheet name='Data'/></book>"),
            ("xl/worksheets/sheet1.xml","""
                <sheet><row><c r="A1"><f>IF(2&gt;1,3,B1)</f></c><c r="B1"><f>A1*2</f></c>
                <c><f>IFERROR(1/0,ROUND(125,-1))</f></c><c><f>IF(B1&lt;&gt;6,1/0,(2^3)*25%)</f></c>
                <c><f>PRODUCT(A1:B1,2)+MOD(-1,4)</f></c><c><f>IF(0,0,1e2)</f></c><c><f>1/0</f></c>
                <c><f>IF(1,0,1</f></c></row></sheet>
                """));
        Assert.Equal(["3","6","130","2","39","100","=1/0","=IF(1,0,1"],doc.Blocks[1].Rows[0]);
    }

    [Fact]
    public void Office_line_breaks_keep_graphemes_and_avoid_leading_japanese_punctuation()
    {
        var doc = Package("docx",("word/document.xml","""
            <document><body><p><r><t>日本、東京</t></r></p>
            <sectPr><pgSz w="840" h="2400"/><pgMar left="200" top="200" right="200" bottom="200"/></sectPr></body></document>
            """));
        var block = Assert.Single(doc.Blocks);
        Assert.Equal(["日","本、","東京"],block.Words.Select(w=>w.Text));
        Assert.Equal("日本、東京",block.Text);
        var slide = Package("pptx",("ppt/presentation.xml","<presentation><sldSz cx='1270000' cy='1270000'/><sldId/></presentation>"),
            ("ppt/slides/slide1.xml","""
                <sld><sp><spPr><xfrm><off x="0" y="0"/><ext cx="152400" cy="1270000"/></xfrm></spPr>
                <txBody><p><r><rPr sz="1100"/><t>👩‍💻A</t></r></p></txBody></sp></sld>
                """));
        Assert.Equal(["👩‍💻","A"],slide.Blocks[0].Words.Select(w=>w.Text));
    }

    [Fact]
    public void Word_rows_wrap_and_obey_minimum_and_exact_heights_before_pagination()
    {
        var doc = Package("docx",("word/document.xml","""
            <document><body><tbl>
            <tr><trPr><tblHeader/><trHeight val="400"/></trPr><tc><p><r><t>Head</t></r></p></tc></tr>
            <tr><tc><p><r><t>WWWWW WWWWW</t></r></p></tc></tr>
            <tr><trPr><trHeight val="280" hRule="exact"/></trPr><tc><p><r><t>Last</t></r></p></tc></tr>
            </tbl><sectPr><pgSz w="1600" h="1400"/>
            <pgMar left="200" top="200" right="200" bottom="200"/></sectPr></body></document>
            """));
        Assert.Equal([1,2],doc.Blocks.Select(b=>b.PageNumber));
        Assert.Equal(["Head","WWWWW","WWWWW"],doc.Blocks[0].Words.Select(w=>w.Text));
        Assert.Equal(12,doc.Blocks[0].Words[2].Box.Top-doc.Blocks[0].Words[1].Box.Top,4);
        Assert.Equal(58,doc.Blocks[0].Box!.Bottom,4);
        Assert.Equal(44,doc.Blocks[1].Box!.Bottom,4);
        Assert.Equal(["Head","Last"],doc.Blocks[1].Words.Select(w=>w.Text));
        Assert.Equal("WWWWW WWWWW",Assert.Single(doc.LogicalTables()).Rows[1][0]);
    }

    [Fact]
    public void Excel_repeats_title_ranges_starting_inside_the_grid_without_repeating_the_preamble()
    {
        var doc = Package("xlsx",("xl/workbook.xml","""
            <book><sheet name="Data"/>
            <definedName localSheetId="0" name="_xlnm.Print_Titles">Data!$B:$B,Data!$2:$2</definedName></book>
            """),("xl/worksheets/sheet1.xml","""
            <sheet><sheetFormatPr defaultColWidth="16" defaultRowHeight="40"/>
            <row><c t="str"><v>Intro</v></c></row>
            <row><c/><c t="str"><v>Key</v></c><c t="str"><v>Q1</v></c><c t="str"><v>Q2</v></c></row>
            <row><c/><c t="str"><v>A</v></c><c><v>11</v></c><c><v>12</v></c></row>
            <row><c/><c t="str"><v>B</v></c><c><v>21</v></c><c><v>22</v></c></row>
            <pageMargins left="1" top="1"/><pageSetup paperSize="1" pageOrder="overThenDown"/>
            <rowBreaks><brk id="3" man="1"/></rowBreaks><colBreaks><brk id="3" man="1"/></colBreaks></sheet>
            """));
        foreach (var copy in new[]{doc,Text("json",doc.ToJson(true))})
        {
            Assert.Equal(4,copy.Pages.Count);
            var last = copy.Pages[3].ArtifactWords;
            Assert.Equal(["Key","Q2","B","22"],last.Select(w=>w.Text));
            Assert.Equal(40,last[2].Box.Top-last[0].Box.Top,4);
            // The repeated column starts at the same print margin as column A.
            Assert.Equal(copy.Blocks[1].Words.Single(w=>w.Text=="Intro").Box.Left,last[0].Box.Left,4);
            Assert.Equal(1,copy.Blocks[1].ToCsv().Split("Key").Length-1);
        }
    }

    [Fact]
    public void Word_selects_supplemental_theme_fonts_by_writing_system_and_language()
    {
        var doc = Package("docx",("word/document.xml","""
            <document><body><p><r><rPr><rFonts eastAsiaTheme="minorEastAsia" cstheme="minorBidi"/>
            <lang eastAsia="ja-JP"/></rPr><t>日本 سلام שלום</t></r>
            <r><rPr><rFonts eastAsiaTheme="minorEastAsia"/><lang eastAsia="zh-TW"/></rPr><t> 中文</t></r></p>
            <sectPr><pgSz w="16000" h="12000"/></sectPr></body></document>
            """),("word/theme/theme1.xml","""
            <theme><fontScheme><minorFont><ea typeface=""/><cs typeface=""/>
            <font script="Jpan" typeface="Japan"/><font script="Hant" typeface="Traditional"/>
            <font script="Arab" typeface="Arabic"/><font script="Hebr" typeface="Hebrew"/></minorFont></fontScheme></theme>
            """));
        Assert.Equal(["Japan","Arabic","Hebrew","Traditional"],doc.Blocks[0].Words.Select(w=>w.Style!.Font));
    }

    [Theory]
    [InlineData("",595.30,841.89)]
    [InlineData("<pageSetup/>",612,792)]
    [InlineData("<pageSetup paperSize='9'/>",595.30,841.89)]
    public void Excel_distinguishes_an_absent_print_setup_from_an_omitted_size(string setup,double width,double height)
    {
        var doc = Package("xlsx",("xl/workbook.xml","<book><sheet name='Data'/></book>"),
            ("xl/worksheets/sheet1.xml",$"""
            <sheet><row><c><v>7</v></c></row><pageMargins left="0.75" top="1"/>{setup}</sheet>
            """));
        var page = Assert.Single(doc.Pages);
        Assert.Equal((width,height),(page.Width,page.Height));
        Assert.DoesNotContain("sheet-paper",doc.CompatibilityWarnings);
    }

    [Fact]
    public void Excel_large_grids_and_wide_columns_keep_a_print_preview_with_default_paper()
    {
        string rows = string.Concat(Enumerable.Repeat("<row>"+string.Concat(Enumerable.Repeat("<c><v>7</v></c>",16))+"</row>",300));
        var doc = Package("xlsx",("xl/workbook.xml","<book><sheet name='Data'/></book>"),
            ("xl/worksheets/sheet1.xml",$"""
            <sheet><cols><col min="2" max="2" width="173"/></cols>{rows}
            <pageMargins left="1" right="1" top="1" bottom="1"/><pageSetup orientation="portrait"/></sheet>
            """));
        Assert.True(doc.Pages.Count > 1);
        Assert.All(doc.Pages,p=>Assert.Equal((612d,792d),(p.Width,p.Height)));
        var table = Assert.Single(doc.LogicalTables());
        var words = table.Words.Concat(doc.Pages.SelectMany(p=>p.ArtifactWords)).ToArray();
        Assert.Equal(4800,words.Length);
        Assert.All(words,w=>Assert.InRange(w.Box.Right,72,540));
        Assert.DoesNotContain("sheet-limit",doc.CompatibilityWarnings);
        Assert.DoesNotContain("sheet-paper",doc.CompatibilityWarnings);
        Assert.DoesNotContain("sheet-pagination",doc.CompatibilityWarnings);
        Assert.Contains("sheet-auto-scale",doc.CompatibilityWarnings);
    }

    [Fact]
    public void Slides_use_open_elbow_connectors_and_even_odd_donut_holes()
    {
        var doc = Package("pptx",("ppt/presentation.xml","<presentation><sldSz cx='2540000' cy='1270000'/><sldId/></presentation>"),
            ("ppt/slides/slide1.xml","""
              <sld><sp><spPr><xfrm><off x="0" y="0"/><ext cx="1270000" cy="1270000"/></xfrm>
              <prstGeom prst="donut"/><solidFill><srgbClr val="123456"/></solidFill></spPr></sp>
              <cxnSp><spPr><xfrm><off x="1270000" y="0"/><ext cx="1270000" cy="1270000"/></xfrm>
              <prstGeom prst="bentConnector3"><avLst><gd name="adj1" fmla="val 25000"/></avLst></prstGeom>
              <ln><solidFill><srgbClr val="abcdef"/></solidFill></ln></spPr></cxnSp></sld>
              """));
        foreach (var copy in new[]{doc,Text("json",doc.ToJson(true))})
        {
            var shapes = Assert.Single(copy.Pages).Shapes;
            Assert.Equal(4,shapes.Count);
            Assert.True(shapes[0].Path!.EvenOdd);
            Assert.Equal(96,shapes[0].Path!.Segments.Count);
            Assert.Equal((125d,0d,125d,100d),(shapes[2].X1,shapes[2].Y1,shapes[2].X2,shapes[2].Y2));
            Assert.Equal((200d,100d),(shapes[^1].X2,shapes[^1].Y2));
            Assert.DoesNotContain("slide-geometry",copy.CompatibilityWarnings);
        }
    }

    [Fact]
    public void Slides_expand_shapes_and_use_saved_autofit_scale_without_losing_lines()
    {
        var doc = Package("pptx",("ppt/presentation.xml","<presentation><sldSz cx='2540000' cy='2540000'/><sldId/></presentation>"),
            ("ppt/slides/slide1.xml","""
              <sld><sp><spPr><xfrm><off x="0" y="0"/><ext cx="635000" cy="254000"/></xfrm></spPr>
              <txBody><bodyPr><spAutoFit/></bodyPr><p><r><rPr sz="1600"/><t>One Two Three Four</t></r></p>
              <p><r><rPr sz="1600"/><t>Last</t></r></p></txBody></sp>
              <sp><spPr><xfrm><off x="1270000" y="0"/><ext cx="635000" cy="381000"/></xfrm></spPr>
              <txBody><bodyPr><normAutofit fontScale="50000"/></bodyPr>
              <p><r><rPr sz="2000"/><t>Size</t></r></p></txBody></sp></sld>
              """));
        Assert.Equal("One Two Three Four",string.Join(" ",doc.Blocks[0].Words.Select(w=>w.Text)));
        Assert.True(doc.Blocks[1].Words[0].Box.Top >= doc.Blocks[0].Words[^1].Box.Bottom);
        Assert.Equal(10,Assert.Single(doc.Blocks[2].Words).Style!.Size);
        Assert.DoesNotContain("text-clipped",doc.CompatibilityWarnings);
    }

    [Theory]
    [InlineData("<bodyPr/>",false,false)]
    [InlineData("<bodyPr vertOverflow='overflow'/>",false,false)]
    [InlineData("<bodyPr vertOverflow='clip'/>",true,false)]
    [InlineData("<bodyPr><normAutofit/></bodyPr>",false,true)]
    public void Slide_text_flows_by_default_but_respects_clipping_and_normal_fit(string properties,bool clip,bool shrink)
    {
        var doc = Package("pptx",("ppt/presentation.xml","<presentation><sldSz cx='2540000' cy='2540000'/><sldId/></presentation>"),
            ("ppt/slides/slide1.xml",$"""
              <sld><sp><spPr><xfrm><off x="0" y="0"/><ext cx="635000" cy="508000"/></xfrm></spPr>
              <txBody>{properties}<p><r><rPr sz="1600"/><t>One Two Three Four</t></r></p>
              <p><r><rPr sz="1600"/><t>Last</t></r></p></txBody></sp></sld>
              """));
        foreach (var copy in new[] { doc,Text("json",doc.ToJson(true)) })
        {
            var words = copy.Blocks[0].Words;
            Assert.Equal("One Two Three Four",copy.Blocks[0].Text);
            if (clip) Assert.Single(words);
            else Assert.Equal("One Two Three Four",string.Join(" ",words.Select(w=>w.Text)));
            Assert.Equal(clip,copy.CompatibilityWarnings.Contains("text-clipped"));
            Assert.True(copy.Blocks[1].Words[0].Box.Top >= words[^1].Box.Bottom);
            if (shrink)
            {
                Assert.True(words[^1].Box.Bottom <= 20);
                Assert.InRange(words[0].Style!.Size,6,15.99);
            }
            else Assert.Equal(16,words[0].Style!.Size);
        }
    }

    [Fact]
    public void Sheet_pages_keep_merges_together_and_repeat_print_titles_only_in_the_preview()
    {
        var doc = Package("xlsx",("xl/workbook.xml","""
            <book><sheet name="Data"/><definedName localSheetId="0" name="_xlnm.Print_Titles">Data!$1:$1</definedName></book>
            """),("xl/worksheets/sheet1.xml","""
            <sheet><row ht="100"><c t="str"><v>Head</v></c></row>
            <row ht="250"><c t="str"><v>First</v></c></row>
            <row ht="250"><c t="str"><v>Merged</v></c></row>
            <row ht="150"><c/></row>
            <row ht="120"><c t="str"><v>Last</v></c></row>
            <mergeCell ref="A3:A4"/><pageMargins top="1" bottom="1"/><pageSetup paperSize="1"/></sheet>
            """));
        foreach (var copy in new[] { doc,Text("json",doc.ToJson(true)) })
        {
            Assert.Equal(2,copy.Pages.Count);
            var table = Assert.Single(copy.LogicalTables());
            Assert.Equal(5,table.Rows.Count);
            Assert.Equal(2,table.CellSpan(2,0).Height);
            Assert.Equal(["Head","First"],table.Words.Select(w=>w.Text));
            var words = copy.Pages[1].ArtifactWords;
            Assert.Equal(["Head","Merged","Last"],words.Select(w=>w.Text));
            Assert.Equal(120,words[2].Box.Bottom-words[1].Box.Bottom,4);
            Assert.Equal(1,table.ToCsv().Split("Head").Length-1);
            Assert.False(copy.Metadata.ContainsKey("compatibility.sheet-pagination"));
        }
    }

    [Theory]
    [InlineData("overThenDown","A","B","C","D")]
    [InlineData("downThenOver","A","C","B","D")]
    public void Sheet_manual_breaks_follow_print_order_and_restart_coordinates(string order,string a,string b,string c,string d)
    {
        var doc = Package("xlsx",("xl/workbook.xml","<book><sheet name='Data'/></book>"),
            ("xl/worksheets/sheet1.xml",$"""
            <sheet><row><c t="str"><v>A</v></c><c t="str"><v>B</v></c></row>
            <row><c t="str"><v>C</v></c><c t="str"><v>D</v></c></row>
            <rowBreaks><brk id="1" man="1"/></rowBreaks><colBreaks><brk id="1" man="1"/></colBreaks>
            <pageMargins left="1" top="1"/><pageSetup paperSize="1" pageOrder="{order}"/></sheet>
            """));
        Assert.Equal(4,doc.Pages.Count);
        var first = Assert.Single(doc.Blocks[1].Words);
        var words = doc.Pages.Skip(1).Select(p=>Assert.Single(p.ArtifactWords)).Prepend(first).ToList();
        Assert.Equal([a,b,c,d],words.Select(w=>w.Text));
        Assert.All(words,w=>
        {
            Assert.Equal(73,w.Box.Left,4);
            Assert.Equal(first.Box.Top,w.Box.Top,4);
        });
    }

    [Fact]
    public void Sheet_pagination_uses_the_compact_grid_for_an_oversized_merge_or_exhausted_page_budget()
    {
        foreach (var rows in new[]
        {
            "<row ht='400'><c t='str'><v>Begin</v></c></row><row ht='400'><c/></row><mergeCell ref='A1:A2'/>",
            string.Concat(Enumerable.Repeat("<row ht='500'><c t='str'><v>Begin</v></c></row>",129))
        })
        {
            var doc = Package("xlsx",("xl/workbook.xml","<book><sheet name='Data'/></book>"),
                ("xl/worksheets/sheet1.xml",$"""
                <sheet>{rows}<pageMargins top="1" bottom="1"/><pageSetup paperSize="1"/></sheet>
                """));
            Assert.Contains("sheet-pagination",doc.CompatibilityWarnings);
            Assert.Equal("Begin",Assert.Single(doc.LogicalTables()).Rows[0][0]);
            Assert.True(doc.Pages.Count <= 1);
            if (doc.Pages.Count == 0) Assert.Contains("sheet-limit",doc.CompatibilityWarnings);
            else Assert.Equal(8,doc.Blocks[1].Box!.Top);
        }
    }

    [Fact]
    public void Word_exact_row_clipping_does_not_remove_logical_text_or_overlap_the_next_row()
    {
        var doc = Package("docx",("word/document.xml","""
            <document><body><tbl>
            <tr><trPr><trHeight val="280" hRule="exact"/></trPr><tc><p><r><t>WWWWW WWWWW</t></r></p></tc></tr>
            <tr><tc><p><r><t>Last</t></r></p></tc></tr>
            </tbl><sectPr><pgSz w="1600" h="1400"/>
            <pgMar left="200" top="200" right="200" bottom="200"/></sectPr></body></document>
            """));
        var block = Assert.Single(doc.Blocks);
        Assert.Equal(["WWWWW","Last"],block.Words.Select(w=>w.Text));
        Assert.Equal("WWWWW WWWWW",block.Rows[0][0]);
        Assert.True(block.Words[1].Box.Top >= block.Words[0].Box.Bottom);
        Assert.Contains("text-clipped",doc.CompatibilityWarnings);
    }

    [Fact]
    public void Word_table_repeats_headers_without_splitting_vertical_merges_or_duplicating_logical_rows()
    {
        var doc = Package("docx",("word/document.xml","""
            <document><body><tbl>
            <tr><trPr><tblHeader/></trPr><tc><p><r><t>Head</t></r></p></tc></tr>
            <tr><tc><p><r><t>A</t></r></p></tc></tr>
            <tr><tc><tcPr><vMerge val="restart"/></tcPr><p><r><t>B</t></r></p></tc></tr>
            <tr><tc><tcPr><vMerge/></tcPr></tc></tr>
            </tbl><sectPr><pgSz w="3000" h="1400"/>
            <pgMar left="200" top="200" right="200" bottom="200"/></sectPr></body></document>
            """));
        foreach (var copy in new[] { doc,Text("json",doc.ToJson(true)) })
        {
            Assert.Equal([1,2],copy.Blocks.Select(b => b.PageNumber));
            Assert.Equal("Head",copy.Blocks[1].Rows[0][0]);
            Assert.Equal(2,copy.Blocks[1].CellSpan(1,0).Height);
            var logical = Assert.Single(copy.LogicalTables());
            Assert.Equal(4,logical.Rows.Count);
            Assert.Equal((2,0,2,1),logical.CellSpan(3,0));
        }
    }

    [Fact]
    public void Gfm_tasks_auto_links_and_ragged_rows_survive_export()
    {
        var doc = Text("md","- [x] ~~done~~\n- [ ] visit https://example.org/a?b=1&c=2.\n\nA | B\n:--|--:\nx | y | z\nq |\n");
        string html = doc.ToHtml();
        Assert.Contains("disabled checked",html);
        Assert.Contains("<del>done</del>",html);
        Assert.Contains("href=\"https://example.org/a?b=1&amp;c=2\"",html);
        Assert.Equal(["x","y"],doc.Blocks[2].Rows[1]);
        Assert.Equal(["q",""],doc.Blocks[2].Rows[2]);
        Assert.Equal(html,Text("json",doc.ToJson(true)).ToHtml());
        Assert.DoesNotContain("href=",Text("md","[bad](javascript:alert) \u0060https://example.org\u0060").ToHtml());
    }

    [Fact]
    public void Python_json_groups_checkbox_labels_and_list_markers_are_read_in_order()
    {
        var doc = Text("json","""
            {"schema_name":"DoclingDocument","body":{"children":[{"cref":"#/groups/0"}]},
            "groups":[{"children":[{"$ref":"#/texts/1"},{"$ref":"#/texts/0"}]}],
            "texts":[{"label":"list_item","marker":"3.","text":"Third"},{"label":"checkbox_selected","text":"Done"}]}
            """);
        Assert.Equal(["- [x] Done","3. Third"],doc.Blocks.Select(b => b.Text));
        Assert.Contains("disabled checked",doc.ToHtml());
    }

    [Fact]
    public void Sheet_formulas_resolve_forward_and_quoted_references_and_cross_sheet_cycles()
    {
        var doc = Package("xlsx",("xl/workbook.xml","<book><sheet name='Report'/><sheet name=\"Q1's data\"/></book>"),
            ("xl/worksheets/sheet1.xml","""
                <sheet><row><c r="A1"><f>ROUND(AVERAGE('Q1''s data'!$A$1:A2),1)</f></c>
                <c r="B1"><f>MAX(A1,ABS(-6),2*2)</f></c><c r="C1"><f>'Q1''s data'!B1</f></c></row></sheet>
                """),
            ("xl/worksheets/sheet2.xml","""
                <sheet><row><c r="A1"><v>2</v></c><c r="B1"><f>report!C1</f></c></row>
                <row><c r="A2"><v>5.5</v></c><c r="B2"><f>COUNT(A1:A3)+report!B1</f></c></row></sheet>
                """));
        Assert.Equal(["3.8","6","='Q1''s data'!B1"],doc.Blocks[1].Rows[0]);
        Assert.Equal(["5.5","8"],doc.Blocks[3].Rows[1]);
    }

    [Fact]
    public void Word_flows_lines_through_columns_and_respects_column_breaks()
    {
        var doc = Package("docx",("word/document.xml","""
            <document><body><p><pPr><jc val="right"/></pPr><r>
            <t>One</t><br/><t>Two</t><br/><t>Three</t><br/><t>Four</t><br type="column"/><t>Five</t>
            </r></p><sectPr><cols num="2" space="200"/><pgSz w="3000" h="1000"/>
            <pgMar left="200" top="200" right="200" bottom="200"/></sectPr></body></document>
            """));
        Assert.Equal([1,1,2],doc.Blocks.Select(b => b.PageNumber));
        Assert.Equal(["One","Two","Three","Four","Five"],doc.Blocks.SelectMany(b => b.Words).Select(w => w.Text));
        Assert.Equal(70,doc.Blocks[0].Words[0].Box.Right,4);
        Assert.Equal(140,doc.Blocks[1].Words[0].Box.Right,4);
        Assert.All(doc.Blocks,b => Assert.True(b.Box!.Bottom <= 40));
    }

    [Fact]
    public void Office_archive_stream_restores_position_and_wraps_word_paragraphs()
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, true))
        using (var writer = new StreamWriter(zip.CreateEntry("word/document.xml").Open()))
            writer.Write("""
                <document><body>
                <p><r><rPr><sz val="20"/></rPr><t>One two three four five</t></r></p>
                <p><r><t>Next</t></r></p>
                <sectPr><pgSz w="1600" h="1200"/><pgMar left="200" top="200" right="200" bottom="200"/></sectPr>
                </body></document>
                """);
        buffer.Position = 5;
        var doc = DocumentConverter.ConvertPackage(buffer,"a/report.docx");
        Assert.Equal("report.docx",doc.Name);
        Assert.Equal(5,buffer.Position);
        Assert.Equal(2,doc.Pages.Count);
        Assert.Equal(2,doc.Blocks[1].PageNumber);
        Assert.Equal(10,doc.Blocks[0].Words[0].Box.Left);
        Assert.Equal(10,doc.Blocks[1].Box!.Top);
        Assert.True(doc.Blocks[0].Words[^1].Box.Top > doc.Blocks[0].Words[0].Box.Top);
        Assert.Throws<InvalidDataException>(() => DocumentConverter.ConvertPackage(buffer,"x.docx",8));
        Assert.Equal(5,buffer.Position);
    }

    [Fact]
    public void Sheets_evaluate_uncached_arithmetic_and_ranges_but_preserve_cycles_and_external_formulas()
    {
        var doc = Package("xlsx",("xl/workbook.xml","<workbook><sheet name='Data'/></workbook>"),
            ("xl/styles.xml","<styleSheet><cellXfs><xf numFmtId='2'/></cellXfs></styleSheet>"),
            ("xl/worksheets/sheet1.xml","""
                <worksheet><row><c r="A1"><v>3</v></c><c r="B1"><f>($A$1+2)*2</f></c>
                <c r="C1" s="0"><f>SUM(A1:B2)/2</f></c><c r="D1"><f>E1</f></c><c r="E1"><f>D1</f></c></row>
                <row><c r="A2"><f>5*2</f><v>7</v></c><c r="B2"><v>1</v></c><c r="C2"><f>1/0</f></c>
                <c r="D2"><f>Other!A1</f></c></row></worksheet>
                """));
        Assert.Equal(["3","10","10.50","=E1","=D1"],doc.Blocks[1].Rows[0]);
        Assert.Equal(["7","1","=1/0","=Other!A1"],doc.Blocks[1].Rows[1]);
    }

    [Fact]
    public void Slide_theme_colors_and_paragraph_baselines_survive_extended_json()
    {
        var doc = Package("pptx",("ppt/presentation.xml","<presentation><sldSz cx='2540000' cy='1270000'/><sldId/></presentation>"),
            ("ppt/slides/slide1.xml","""
                <sld><sp><spPr><xfrm><off x="0" y="0"/><ext cx="2540000" cy="1270000"/></xfrm>
                <solidFill><schemeClr val="accent1"/></solidFill></spPr>
                <p><r><rPr sz="1600"><solidFill><srgbClr val="FF0000"/></solidFill></rPr><t>First</t></r></p>
                <p><t>Second</t></p></sp></sld>
                """),
            ("ppt/slides/_rels/slide1.xml.rels","<Relationships><Relationship Id='a' Target='../slideLayouts/l.xml'/></Relationships>"),
            ("ppt/slideLayouts/l.xml","<layout/>"),
            ("ppt/slideLayouts/_rels/l.xml.rels","<Relationships><Relationship Id='a' Target='../slideMasters/m.xml'/></Relationships>"),
            ("ppt/slideMasters/m.xml","<master/>"),
            ("ppt/slideMasters/_rels/m.xml.rels","<Relationships><Relationship Id='a' Target='../theme/t.xml'/></Relationships>"),
            ("ppt/theme/t.xml","<theme><clrScheme><accent1><srgbClr val='ABCDEF'/></accent1></clrScheme></theme>"));
        foreach (var slide in new[] {doc,Text("json",doc.ToJson(true))})
        {
            Assert.Equal(0xabcdef,Assert.Single(slide.Pages[0].Shapes).Rgb);
            Assert.Equal(0xff0000,slide.Blocks[0].Words[0].Style!.Rgb);
            Assert.Equal(50,slide.Blocks[1].Words[0].Box.Top);
        }
    }

    [Fact]
    public void Word_uses_saved_page_breaks_page_size_and_floating_image_offsets()
    {
        var doc = Package("docx", ("word/document.xml","""
            <document><body>
            <p><r><t>First</t><lastRenderedPageBreak/><t>Second</t></r></p>
            <p><r><drawing><anchor><positionH relativeFrom="page"><posOffset>12700</posOffset></positionH>
            <positionV relativeFrom="page"><posOffset>25400</posOffset></positionV>
            <extent cx="38100" cy="50800"/><docPr descr="seal"/><blip embed="a"/></anchor></drawing></r></p>
            <sectPr><pgSz w="12240" h="15840"/></sectPr></body></document>
            """), ("word/_rels/document.xml.rels","<Relationships><Relationship Id='a' Target='media/a.png'/></Relationships>"),
            ("word/media/a.png","base64:iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII="));
        Assert.Equal([1,2,2],doc.Blocks.Select(b => b.PageNumber!.Value));
        Assert.Equal(new DocumentPage(2,612,792),doc.Pages[1]);
        Assert.Equal(new DocumentBox(1,2,4,6),doc.Blocks[2].Box);
        Assert.Equal("seal",doc.Blocks[2].AlternativeText);
    }

    [Fact]
    public void Word_uses_unequal_columns_and_margin_relative_images_after_breaks()
    {
        var doc = Package("docx", ("word/document.xml","""
            <document><body>
            <p><r><t>Left</t><br type="column"/><t>Right</t><drawing>
            <anchor><positionH relativeFrom="column"><align>right</align></positionH>
            <positionV relativeFrom="margin"><posOffset>25400</posOffset></positionV>
            <extent cx="127000" cy="50800"/><blip embed="a"/></anchor></drawing></r></p>
            <p><r><br type="column"/><t>Next</t></r></p>
            <sectPr><pgSz w="8000" h="10000"/><pgMar left="1000" right="1000" top="400" bottom="400"/>
            <cols num="2" equalWidth="0"><col w="2000" space="400"/><col w="3600"/></cols></sectPr></body></document>
            """), ("word/_rels/document.xml.rels","<Relationships><Relationship Id='a' Target='media/a.png'/></Relationships>"),
            ("word/media/a.png","base64:iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII="));
        Assert.Equal(150,doc.Blocks[0].Box!.Right);
        Assert.Equal(170,doc.Blocks[1].Box!.Left);
        Assert.Equal(350,doc.Blocks[1].Box!.Right);
        Assert.Equal(new DocumentBox(340,22,350,26),doc.Blocks[2].Box);
        Assert.Equal(2,doc.Blocks[3].PageNumber);
        Assert.Equal(50,doc.Blocks[3].Box!.Left);
    }

    [Fact]
    public void Sheet_scaled_print_titles_repeat_on_both_axes_and_clip_the_same_chart_across_four_pages()
    {
        var doc = Package("xlsx",("xl/workbook.xml","""
            <book><sheet name="Data"/>
            <definedName localSheetId="0" name="_xlnm.Print_Titles">Data!$A:$A,Data!$1:$1</definedName></book>
            """),("xl/worksheets/sheet1.xml","""
            <sheet><sheetFormatPr defaultColWidth="16" defaultRowHeight="88"/>
            <row><c t="str"><v>Key</v></c><c t="str"><v>Q1</v></c><c t="str"><v>Q2</v></c></row>
            <row><c t="str"><v>A</v></c><c><v>11</v></c><c><v>12</v></c></row>
            <row><c t="str"><v>B</v></c><c><v>21</v></c><c><v>22</v></c></row>
            <pageMargins left="1" top="1"/><pageSetup paperSize="1" pageOrder="overThenDown" scale="50"/>
            <rowBreaks><brk id="2" man="1"/></rowBreaks><colBreaks><brk id="2" man="1"/></colBreaks>
            <drawing id="d"/></sheet>
            """),
            ("xl/worksheets/_rels/sheet1.xml.rels","<Relationships><Relationship Id='d' Target='../drawings/d.xml'/></Relationships>"),
            ("xl/drawings/d.xml","""
            <wsDr><twoCellAnchor><from><col>1</col><row>1</row></from><to><col>3</col><row>3</row></to>
            <graphicFrame><chart id="a"/></graphicFrame></twoCellAnchor></wsDr>
            """),
            ("xl/drawings/_rels/d.xml.rels","<Relationships><Relationship Id='a' Target='../charts/c.xml'/></Relationships>"),
            ("xl/charts/c.xml","<chart><pieChart><ser><val><pt idx='0'><v>1</v></pt></val></ser></pieChart></chart>"));
        foreach (var copy in new[] { doc,Text("json",doc.ToJson(true)) })
        {
            Assert.Equal(4,copy.Pages.Count);
            Assert.DoesNotContain("sheet-chart-fit",copy.CompatibilityWarnings);
            Assert.Equal(3,copy.Blocks.Count);
            Assert.Equal(1,copy.Blocks[1].ToCsv().Split("Key").Length-1);
            Assert.Equal(new DocumentBox(116,116,160,160),copy.Blocks[2].Box);
            for (int i = 0; i < 4; i++)
            {
                var page = copy.Pages[i];
                var words = i == 0 ? copy.Blocks[1].Words : page.ArtifactWords;
                Assert.Equal(["Key",i%2 == 0 ? "Q1" : "Q2",i < 2 ? "A" : "B",new[] {"11","12","21","22"}[i]],
                    words.Select(w=>w.Text));
                Assert.Equal(5.5,words[0].Style!.Size,4);
                Assert.Single(page.Clips);
                var pixels = copy.RenderPage(i+1,region:new PageRegion(100,100,80,80)).Pixels;
                int x = i%2 == 0 ? 54 : 21, y = i < 2 ? 54 : 21;
                Assert.Equal(0x44,pixels[(y*80+x)*4]);
                Assert.Equal(0xff,pixels[((75-y)*80+75-x)*4]);
                Assert.Equal(0xff,pixels[((i < 2 ? 65 : 4)*80+x)*4]);
                Assert.Equal(0xff,pixels[(y*80+(i%2 == 0 ? 65 : 4))*4]);
            }
        }
    }

    [Theory]
    [InlineData(1,1,1,81)]
    [InlineData(1,0,2,100)]
    [InlineData(1,2,2,100)]
    public void Sheet_fit_targets_select_the_largest_print_scale_and_ignore_manual_breaks(int wide,int tall,int pages,int percent)
    {
        var doc = Package("xlsx",("xl/workbook.xml","<book><sheet name='Data'/></book>"),
            ("xl/worksheets/sheet1.xml",$"""
            <sheet><sheetPr><pageSetUpPr fitToPage="1"/></sheetPr>
            <row ht="200"><c><v>1</v></c></row><row ht="200"><c><v>2</v></c></row>
            <row ht="200"><c><v>3</v></c></row><row ht="200"><c><v>4</v></c></row>
            <rowBreaks><brk id="1" man="1"/><brk id="2" man="1"/></rowBreaks>
            <pageMargins top="1" bottom="1"/>
            <pageSetup paperSize="1" scale="50" fitToWidth="{wide}" fitToHeight="{tall}"/></sheet>
            """));
        Assert.Equal(pages,doc.Pages.Count);
        var table = Assert.Single(doc.LogicalTables());
        Assert.Equal(11*percent/100d,table.Words[0].Style!.Size,4);
        Assert.Equal(["1","2","3","4"],table.Words.Concat(doc.Pages.SelectMany(p=>p.ArtifactWords)).Select(w=>w.Text));
    }

    [Fact]
    public void Sheet_print_areas_preserve_source_order_quotes_titles_and_unprinted_csv_values()
    {
        var doc = Package("xlsx",("xl/workbook.xml","""
            <book><sheet name="Q1, O'Brien"/>
            <definedName localSheetId="0" name="_xlnm.Print_Area">'Q1, O''Brien'!$D$3:$E$4,'Q1, O''Brien'!$B$2</definedName>
            <definedName localSheetId="0" name="_xlnm.Print_Titles">'Q1, O''Brien'!$1:$1,'Q1, O''Brien'!$A:$A</definedName></book>
            """),("xl/worksheets/sheet1.xml","""
            <sheet><sheetFormatPr defaultColWidth="16" defaultRowHeight="30"/>
            <row><c t="str"><v>Key</v></c><c t="str"><v>B</v></c><c t="str"><v>Skip</v></c><c t="str"><v>D</v></c><c t="str"><v>E</v></c></row>
            <row><c><v>2</v></c><c><v>22</v></c><c t="str"><v>Outside</v></c></row>
            <row><c><v>3</v></c><c r="D3"><v>34</v></c><c><v>35</v></c></row>
            <row><c><v>4</v></c><c r="D4"><v>44</v></c><c><v>45</v></c></row>
            <pageMargins left="1" top="1"/><pageSetup paperSize="1"/>
            <rowBreaks><brk id="3" man="1"/></rowBreaks></sheet>
            """));
        foreach (var copy in new[] { doc,Text("json",doc.ToJson(true)) })
        {
            Assert.Equal(3,copy.Pages.Count);
            var table = Assert.Single(copy.LogicalTables());
            Assert.Equal(["Key","D","E","3","34","35"],table.Words.Select(w=>w.Text));
            Assert.Equal(["Key","D","E","4","44","45"],copy.Pages[1].ArtifactWords.Select(w=>w.Text));
            Assert.Equal(["Key","B","2","22"],copy.Pages[2].ArtifactWords.Select(w=>w.Text));
            Assert.Equal(new DocumentBox(72,72,336,132),table.Box);
            Assert.Contains("Outside",table.ToCsv());
            Assert.DoesNotContain("sheet-print-area",copy.CompatibilityWarnings);
        }
    }

    [Theory]
    [InlineData("Data!$B:$B","2,4")]
    [InlineData("Data!$2:$2","3,4")]
    [InlineData("Data!$B$2:$Z$99","4")]
    [InlineData("$B$1","2")]
    public void Sheet_print_area_is_bounded_by_used_cells_even_without_explicit_margins(string area,string expected)
    {
        var doc = Package("xlsx",("xl/workbook.xml",$"""
            <book><sheet name="Data"/><definedName localSheetId="0" name="_xlnm.Print_Area">{area}</definedName></book>
            """),("xl/worksheets/sheet1.xml","""
            <sheet><row><c><v>1</v></c><c><v>2</v></c></row><row><c><v>3</v></c><c><v>4</v></c></row>
            <pageSetup paperSize="1"/></sheet>
            """));
        Assert.Single(doc.Pages);
        var table = Assert.Single(doc.LogicalTables());
        Assert.Equal(expected,string.Join(",",table.Words.Select(w=>w.Text)));
        Assert.Equal(54,table.Box!.Left);
        Assert.Equal(54,table.Box.Top);
    }

    [Theory]
    [InlineData("OFFSET(Data!$A$1,1,0,COUNTA(Data!$A:$A)-1,1)","3")]
    [InlineData("Data!$A$1:INDEX(Data!$A$1:$B$2,COUNT(Data!A1:A2),1)","1,3")]
    [InlineData("INDEX(Data!$A:$B,2,1)","3")]
    [InlineData("OFFSET(Source,0,0,1,1),Data!$A$2","1,3")]
    [InlineData("AreaName","1,3")]
    public void Sheet_resolves_bounded_dynamic_print_areas_and_named_references(string expression,string expected)
    {
        var doc = Package("xlsx",("xl/workbook.xml",$"""
            <book><sheet name="Data"/><definedName name="Source">Data!$A$1:$B$2</definedName>
            <definedName name="AreaName" localSheetId="0">OFFSET(Source,0,0,2,1)</definedName>
            <definedName localSheetId="0" name="_xlnm.Print_Area">{expression}</definedName></book>
            """),("xl/worksheets/sheet1.xml","""
            <sheet><row><c><v>1</v></c><c><v>2</v></c></row><row><c><v>3</v></c><c><v>4</v></c></row></sheet>
            """));
        Assert.DoesNotContain("sheet-print-area",doc.CompatibilityWarnings);
        var table = Assert.Single(doc.LogicalTables());
        Assert.Equal(expected,string.Join(",",table.Words.Concat(doc.Pages.SelectMany(p=>p.ArtifactWords)).Select(w=>w.Text)));
        Assert.Equal("1,2\r\n3,4",table.ToCsv());
    }

    [Theory]
    [InlineData("<br/>","\n")]
    [InlineData("<t>   </t>","   ")]
    public void Word_automatic_page_breaks_do_not_change_paragraph_text(string between,string separator)
    {
        const string line = "    alpha  beta gamma delta epsilon";
        string body = string.Join(between,Enumerable.Repeat($"<t xml:space='preserve'>{line}</t>",12));
        string text = "Link\n"+string.Join(separator,Enumerable.Repeat(line,12));
        var doc = Package("docx",("word/document.xml",$"""
            <document><body><p><hyperlink anchor="target"><r><t>Link</t></r></hyperlink><r><br/>{body}</r></p><p><r><t>Tail</t></r></p>
            <sectPr><pgSz w="5000" h="2000"/><pgMar top="400" bottom="400" left="400" right="400"/></sectPr>
            </body></document>
            """));
        Assert.True(doc.Pages.Count > 1);
        foreach (var copy in new[] { doc,Text("json",doc.ToJson(true)) })
        {
            Assert.Equal(text+"\n\nTail",copy.ToMarkdown().Replace("[Link](#target)","Link"));
            Assert.Equal(text+"\n\nTail",copy.ToPlainText());
            var moved = copy.MoveBlock(copy.Blocks.Count-1,1);
            Assert.StartsWith(copy.Blocks[0].Text+"\n\nTail\n\n"+copy.Blocks[1].Text,moved.ToMarkdown());
        }
    }

    private static DoclingDocument NoteDocument(string body,string notes,string endnotes = "",string options = "") =>
        Package("docx",("word/document.xml",$"""
            <document><body>{body}<sectPr>{options}<footerReference type="default" id="f"/>
            <pgSz w="5000" h="2000"/><pgMar top="400" bottom="400" left="400" right="400" footer="100"/>
            </sectPr></body></document>
            """),("word/_rels/document.xml.rels","<Relationships><Relationship Id='f' Target='footer1.xml'/></Relationships>"),
            ("word/footer1.xml","<ftr><p><fldSimple instr='PAGE'/><r><t>/</t></r><fldSimple instr='NUMPAGES'/></p></ftr>"),
            ("word/footnotes.xml","<footnotes>"+notes+"</footnotes>"),
            ("word/endnotes.xml","<endnotes>"+endnotes+"</endnotes>"));

    [Fact]
    public void Word_moves_the_reference_line_and_its_note_and_recomputes_page_fields()
    {
        var doc = NoteDocument("""
            <p><r><t>One</t><br/><t>Two</t><br/><t>Three</t><br/><t>Four</t><footnoteReference id="7"/></r></p>
            ""","<footnote id='7'><p><r><t>Source</t></r></p></footnote>");
        foreach (var copy in new[] { doc,Text("json",doc.ToJson(true)) })
        {
            Assert.Equal(2,copy.Pages.Count);
            Assert.Contains(copy.Blocks,b=>b.PageNumber == 2 && b.Text.Contains("Four[^7]"));
            Assert.Contains(copy.Blocks,b=>b.PageNumber == 1 && b.Text.StartsWith("One\nTwo",StringComparison.Ordinal));
            Assert.DoesNotContain(copy.Pages[0].ArtifactWords,w=>w.Text.Contains("Source"));
            Assert.Contains(copy.Pages[0].ArtifactWords,w=>w.Text == "1/2");
            Assert.Contains(copy.Pages[1].ArtifactWords,w=>w.Text == "2/2");
            var note = Assert.Single(copy.Pages[1].ArtifactWords,w=>w.Text.Contains("Source"));
            Assert.Equal(80,note.Box.Bottom);
            Assert.All(copy.Blocks.Where(b=>b.PageNumber == 2 && b.Box != null),b=>Assert.True(b.Box!.Bottom <= note.Box.Top));
            Assert.Single(copy.Blocks,b=>b.Kind == BlockKind.Footnote);
            Assert.DoesNotContain("word-note-overflow",copy.CompatibilityWarnings);
        }
    }

    [Fact]
    public void Word_reserves_space_for_a_table_note_and_keeps_logical_rows()
    {
        var doc = NoteDocument("""
            <tbl><tr><tc><p><r><t>Row1</t><footnoteReference id="8"/></r></p></tc></tr>
            <tr><tc><p><r><t>Row2</t></r></p></tc></tr><tr><tc><p><r><t>Row3</t></r></p></tc></tr></tbl>
            ""","<footnote id='8'><p><r><footnoteRef/><t>Table note</t><br/><t>Continuation</t></r></p></footnote>");
        Assert.Equal(2,doc.Pages.Count);
        Assert.Contains(doc.Pages[0].ArtifactWords,w=>w.Text == "1 Table note" && w.Box.Top == 60);
        Assert.Contains(doc.Blocks[0].Words,w=>w.Text == "Row1[1]");
        Assert.Equal("Row1[^8]",doc.Blocks[0].Rows[0][0]);
        Assert.Contains(doc.Blocks,b=>b.PageNumber == 2 && b.Kind == BlockKind.Table && b.Text.Contains("Row3"));
        Assert.Equal(3,Assert.Single(doc.LogicalTables()).Rows.Count);
    }

    [Fact]
    public void Word_splits_long_notes_then_places_endnotes_once_and_numbers_continuation_pages()
    {
        var doc = NoteDocument("""
            <p><r><t>First</t><footnoteReference id="1"/><footnoteReference id="1"/><endnoteReference id="2"/></r></p>
            ""","<footnote id='1'><p><r><t>A</t><br/><t>B</t><br/><t>C</t><br/><t>D</t><br/><t>E</t><br/><t>F</t><br/><t>G</t></r></p></footnote>",
            "<endnote id='2'><p><r><t>Final</t></r></p></endnote>");
        Assert.Equal(2,doc.Pages.Count);
        Assert.Equal(["1/2","1 A","B","C","D"],doc.Pages[0].ArtifactWords.Select(w=>w.Text));
        Assert.Equal(["2/2","E","F","G","2 Final"],doc.Pages[1].ArtifactWords.Select(w=>w.Text));
        Assert.DoesNotContain("word-note-overflow",doc.CompatibilityWarnings);
        Assert.DoesNotContain("text-clipped",doc.CompatibilityWarnings);
    }

    [Fact]
    public void Word_resolves_fields_in_continuations_and_preserves_unprintable_notes_in_extraction()
    {
        var doc = NoteDocument("<p><r><t>Body</t><footnoteReference id='1'/></r></p>","""
            <footnote id="1"><p><r><t>A</t><br/><t>B</t><br/><t>C</t><br/><t>D</t><br/></r>
            <fldSimple instr="PAGE"/><r><t> of </t></r><fldSimple instr="NUMPAGES"/></p></footnote>
            """);
        Assert.Equal(2,doc.Pages.Count);
        Assert.Contains(doc.Pages[1].ArtifactWords,w=>w.Text == "2 of 2");

        var oversized = NoteDocument("<p><r><t>Body</t><footnoteReference id='2'/></r></p>","""
            <footnote id="2"><p><r><rPr><sz val="150"/></rPr><t>Large</t></r></p></footnote>
            """);
        Assert.Contains("word-note-overflow",oversized.CompatibilityWarnings);
        Assert.Contains(oversized.Blocks,b=>b.Kind == BlockKind.Footnote && b.Text == "Large");
        Assert.Equal("1/1",Assert.Single(Assert.Single(oversized.Pages).ArtifactWords).Text);
    }

    [Fact]
    public void Word_renders_automatic_superscripts_without_changing_note_ids_in_extraction()
    {
        var doc = NoteDocument("<p><r><t>Body</t><footnoteReference id='37'/></r></p>",
            "<footnote id='37'><p><r><footnoteRef/></r><r><t>Source</t></r></p></footnote>");
        var body = Assert.Single(doc.Blocks,b=>b.Kind == BlockKind.Paragraph);
        Assert.Equal("Body[^37]",body.Text);
        Assert.Equal(["Body","1"],body.Words.Select(w=>w.Text));
        Assert.True(body.Words[1].Style!.Size < body.Words[0].Style!.Size);
        Assert.Contains(doc.Pages[0].ArtifactWords,w=>w.Text == "1 Source");
    }

    [Theory]
    [InlineData("eachSect","III","c")]
    [InlineData("continuous","IV","d")]
    public void Word_uses_section_and_document_note_rules_without_counting_custom_marks(string restart,string second,string end)
    {
        var doc = Package("docx",("word/document.xml",$"""
            <document><body>
            <p><pPr><sectPr><footnotePr><numFmt val="upperRoman"/></footnotePr><pgSz w="8000" h="8000"/></sectPr></pPr>
            <r><t>Start</t><footnoteReference id="4"/><endnoteReference id="7"/></r></p>
            <p><r><t>Custom</t><footnoteReference id="5" customMarkFollows="1"/><t>†</t></r></p>
            <p><r><t>Next</t><footnoteReference id="6"/><endnoteReference id="8"/></r></p>
            <sectPr><footnotePr><numFmt val="upperRoman"/><numRestart val="{restart}"/></footnotePr>
            <pgSz w="8000" h="8000"/></sectPr></body></document>
            """),("word/settings.xml",$"""
            <settings><footnotePr><numStart val="3"/></footnotePr>
            <endnotePr><numFmt val="lowerLetter"/><numStart val="3"/><numRestart val="{restart}"/></endnotePr></settings>
            """),("word/footnotes.xml","""
            <footnotes><footnote id="4"><p><r><footnoteRef/><t>First</t></r></p></footnote>
            <footnote id="5"><p><r><t>† Manual</t></r></p></footnote>
            <footnote id="6"><p><r><footnoteRef/><t>Second</t></r></p></footnote></footnotes>
            """),("word/endnotes.xml","""
            <endnotes><endnote id="7"><p><r><endnoteRef/><t>One</t></r></p></endnote>
            <endnote id="8"><p><r><endnoteRef/><t>Two</t></r></p></endnote></endnotes>
            """));
        Assert.Equal(2,doc.Pages.Count);
        Assert.Equal(["Start","III","c"],doc.Blocks[0].Words.Select(w=>w.Text));
        Assert.Equal("Custom†",string.Concat(doc.Blocks[1].Words.Select(w=>w.Text)));
        Assert.Equal(["Next",second,end],doc.Blocks[2].Words.Select(w=>w.Text));
        Assert.Equal(["III First"],doc.Pages[0].ArtifactWords.Select(w=>w.Text));
        Assert.Equal(["† Manual",second+" Second","c One",end+" Two"],doc.Pages[1].ArtifactWords.Select(w=>w.Text));
    }

    [Theory]
    [InlineData("<footnoteColumns val='2'/>",2)]
    [InlineData("<cols num='2' space='200'/><footnoteColumns val='0'/>",2)]
    [InlineData("<cols num='2' space='200'/>",2)]
    [InlineData("<cols num='2' space='200'/><footnoteColumns val='1'/>",1)]
    public void Word_balances_note_columns_independently_of_the_body(string options,int columns)
    {
        var doc = NoteDocument("<p><r><t>Body</t><footnoteReference id='1'/></r></p>",
            "<footnote id='1'><p><r><t>A</t><br/><t>B</t><br/><t>C</t><br/><t>D</t></r></p></footnote>",options:options);
        foreach (var copy in new[] { doc,Text("json",doc.ToJson(true)) })
        {
            var lines = Assert.Single(copy.Pages).ArtifactWords.Skip(1).ToArray();
            Assert.Equal(["1 A","B","C","D"],lines.Select(w=>w.Text));
            Assert.Equal(columns,lines.Select(w=>w.Box.Left).Distinct().Count());
            Assert.Equal(columns == 1 ? 40 : 60,lines[0].Box.Top);
            Assert.Equal(80,lines[^1].Box.Bottom);
            if (columns == 2) Assert.True(lines[2].Box.Left > lines[0].Box.Right && lines[2].Box.Top == lines[0].Box.Top);
        }
    }

    [Fact]
    public void Word_carries_only_the_excess_note_lines_and_keeps_endnotes_full_width()
    {
        var doc = NoteDocument("<p><r><t>Body</t><footnoteReference id='1'/><endnoteReference id='2'/></r></p>",
            "<footnote id='1'><p><r><t>A</t><br/><t>B</t><br/><t>C</t><br/><t>D</t><br/><t>E</t><br/><t>F</t><br/><t>G</t><br/><t>H</t><br/><t>I</t></r></p></footnote>",
            "<endnote id='2'><p><r><t>Final</t></r></p></endnote>","<footnoteColumns val='2'/>");
        Assert.Equal(2,doc.Pages.Count);
        Assert.Equal(["1/2","1 A","B","C","D","E","F","G","H"],doc.Pages[0].ArtifactWords.Select(w=>w.Text));
        Assert.Equal(["2/2","I","2 Final"],doc.Pages[1].ArtifactWords.Select(w=>w.Text));
        Assert.Equal(20,doc.Pages[1].ArtifactWords[^1].Box.Left);
        Assert.Equal(80,doc.Pages[1].ArtifactWords[^1].Box.Bottom);
    }

    [Fact]
    public void Word_reserves_the_note_separator_tab_and_exact_line_spacing()
    {
        var doc = NoteDocument("<p><r><t>Body</t><footnoteReference id='1'/></r></p>","""
            <footnote type="separator" id="-1"><p><r><separator/></r></p></footnote>
            <footnote id="1"><p><pPr><spacing lineRule="exact" line="300"/></pPr>
            <r><footnoteRef/><tab/><t>Source</t><br/><t>Year</t></r></p></footnote>
            """);
        foreach (var copy in new[] { doc,Text("json",doc.ToJson(true)) })
        {
            var page = Assert.Single(copy.Pages);
            Assert.Equal(42,Assert.Single(page.Shapes).Y1);
            Assert.Contains(page.ArtifactWords,w=>w.Text == "1" && w.Box.Left == 20 && w.Box.Top == 50);
            Assert.Contains(page.ArtifactWords,w=>w.Text == "Source" && w.Box.Left == 56 && w.Box.Top == 50);
            Assert.Contains(page.ArtifactWords,w=>w.Text == "Year" && w.Box.Top == 65);
        }
    }

    [Fact]
    public void Word_each_page_counters_use_the_accepted_page_including_tables_and_custom_marks()
    {
        var doc = NoteDocument("""
            <p><r><t>Start</t><footnoteReference id="1"/><br/><t>B</t><br/><t>C</t></r></p>
            <p><r><t>New</t><footnoteReference id="2"/><footnoteReference id="3" customMarkFollows="1"/><t>†</t></r></p>
            <tbl><tr><trPr><trHeight val="600"/></trPr><tc><p><r><t>Table</t><footnoteReference id="77"/><footnoteReference id="91"/></r></p></tc></tr></tbl>
            ""","""
            <footnote id="1"><p><r><footnoteRef/><t>First</t></r></p></footnote>
            <footnote id="2"><p><r><footnoteRef/><t>Second</t></r></p></footnote>
            <footnote id="3"><p><r><t>† Third</t></r></p></footnote>
            <footnote id="77"><p><r><footnoteRef/><t>Fourth</t></r></p></footnote>
            <footnote id="91"><p><r><footnoteRef/><t>Fifth</t></r></p></footnote>
            """,options:"<footnotePr><numRestart val='eachPage'/><numStart val='3'/></footnotePr>");
        Assert.Equal(3,doc.Pages.Count);
        Assert.Equal(["New","3","†"],doc.Blocks[1].Words.Select(w=>w.Text));
        Assert.Equal(["2/3","3 Second","† Third"],doc.Pages[1].ArtifactWords.Select(w=>w.Text));
        Assert.Equal(["3/3","3 Fourth","4 Fifth"],doc.Pages[2].ArtifactWords.Select(w=>w.Text));
        Assert.Equal("Table[3][4]",Assert.Single(doc.Blocks[2].Words).Text);
        Assert.Contains("New[^2][^3]†",doc.ToMarkdown());
    }

    [Fact]
    public void Word_uses_the_note_tab_stop_and_draws_the_leader_without_changing_text()
    {
        var doc = NoteDocument("<p><r><t>Text</t><footnoteReference id='1'/></r></p>","""
            <footnote id="1"><p><pPr><tabs><tab val="left" pos="1000" leader="dot"/></tabs></pPr>
            <r><footnoteRef/><tab/><t>Source</t></r></p></footnote>
            """);
        foreach (var copy in new[]{doc,Text("json",doc.ToJson(true))})
        {
            var page = Assert.Single(copy.Pages);
            Assert.Equal(70,page.ArtifactWords.Single(w=>w.Text=="Source").Box.Left);
            Assert.True(page.Shapes.Count > 3);
            Assert.All(page.Shapes,s=>Assert.True(s.X1 > 20 && s.X2 < 70));
            Assert.DoesNotContain("...",copy.ToMarkdown());
        }
    }

    [Theory]
    [InlineData("wrapTight")]
    [InlineData("wrapThrough")]
    public void Word_follows_polygon_edges_as_the_line_band_moves_down(string wrap)
    {
        var doc = Package("docx",("word/document.xml",$"""
            <document><body><p><r><drawing><anchor distR="63500">
            <positionH relativeFrom="margin"><align>left</align></positionH>
            <positionV relativeFrom="paragraph"><posOffset>0</posOffset></positionV>
            <extent cx="508000" cy="508000"/><{wrap} wrapText="right"><wrapPolygon>
            <start x="0" y="0"/><lineTo x="21600" y="0"/><lineTo x="0" y="21600"/><lineTo x="0" y="0"/>
            </wrapPolygon></{wrap}></anchor></drawing>
            <t>One</t><br/><t>Two</t><br/><t>Three</t><br/><t>Four</t><br/><t>After</t></r></p>
            <sectPr><pgSz w="3000" h="4000"/><pgMar left="200" right="200" top="200" bottom="200"/></sectPr>
            </body></document>
            """));
        var words = doc.Blocks[0].Words;
        Assert.Equal(55,words[0].Box.Left,3);
        Assert.Equal(55-(words[1].Box.Top-10),words[1].Box.Left,3);
        Assert.True(words[2].Box.Left < words[1].Box.Left);
        Assert.Equal(10,words[^1].Box.Left);
        Assert.DoesNotContain("word-wrap-contour",doc.CompatibilityWarnings);
    }

    [Fact]
    public void Excel_grows_vertical_merges_only_on_visible_automatic_rows()
    {
        var doc = Package("xlsx",("xl/workbook.xml","<book><sheet name='Data'/></book>"),
            ("xl/styles.xml","<styleSheet><cellXfs><xf><alignment wrapText='1' vertical='top'/></xf></cellXfs></styleSheet>"),
            ("xl/worksheets/sheet1.xml","""
                <sheet><row r="1" ht="12"><c r="A1" t="str"><v>First&#10;Second&#10;Third&#10;Fourth</v></c></row>
                <row r="2" hidden="1"/><row r="3"><c r="B3" t="str"><v>Next</v></c></row>
                <row r="4"><c r="A4" t="str"><v>After</v></c></row><mergeCell ref="A1:A3"/></sheet>
                """));
        var words = doc.Blocks[1].Words;
        Assert.Equal(["First","Second","Third","Fourth","Next","After"],words.Select(w=>w.Text));
        Assert.Equal(12,words[4].Box.Top-words[0].Box.Top,4);
        Assert.True(words[5].Box.Top >= words[3].Box.Bottom);
        Assert.DoesNotContain("text-clipped",doc.CompatibilityWarnings);
    }

    [Fact]
    public void Word_keeps_notes_clear_of_previous_columns_and_saved_page_breaks()
    {
        var doc = NoteDocument("""
            <p><r><t>One</t><br/><t>Two</t><br/><t>Three</t><br/><t>Four</t><br type="column"/>
            <t>Right</t><footnoteReference id="5"/><lastRenderedPageBreak/><t>Last</t></r></p>
            ""","<footnote id='5'><p><r><t>Note</t></r></p></footnote>",options:"<cols num='2' space='200'/>");
        Assert.Equal(3,doc.Pages.Count);
        Assert.DoesNotContain(doc.Pages[0].ArtifactWords,w=>w.Text.Contains("Note"));
        Assert.Contains(doc.Pages[1].ArtifactWords,w=>w.Text == "5 Note");
        Assert.Contains(doc.Blocks,b=>b.PageNumber == 2 && b.Text == "Right[^5]");
        Assert.Contains(doc.Blocks,b=>b.PageNumber == 3 && b.Text == "Last");
    }

    [Fact]
    public void Word_moves_body_and_note_inside_multiline_header_and_footer()
    {
        var doc = Package("docx",("word/document.xml","""
            <document><body><p><r><t>Body</t><footnoteReference id="1"/></r></p>
            <sectPr><headerReference id="h"/><footerReference id="f"/><pgSz w="5000" h="2000"/>
            <pgMar top="200" bottom="200" header="100" footer="100"/></sectPr></body></document>
            """),("word/_rels/document.xml.rels","""
            <Relationships><Relationship Id="h" Target="header1.xml"/><Relationship Id="f" Target="footer1.xml"/></Relationships>
            """),("word/header1.xml","<hdr><p><r><t>Header</t><br/><t>Second</t></r></p></hdr>"),
            ("word/footer1.xml","<ftr><p><r><t>Footer</t><br/><t>Final</t></r></p></ftr>"),
            ("word/footnotes.xml","<footnotes><footnote id='1'><p><r><t>Source</t></r></p></footnote></footnotes>"));
        var page = Assert.Single(doc.Pages);
        var body = Assert.Single(doc.Blocks,b=>b.Kind == BlockKind.Paragraph);
        Assert.Equal(25,body.Box!.Top);
        Assert.Contains(page.ArtifactWords,w=>w.Text == "1 Source" && w.Box.Bottom == 75);
        Assert.Contains(page.ArtifactWords,w=>w.Text == "Footer" && w.Box.Top == 75);
    }

    [Fact]
    public void Word_decorates_section_pages_and_resolves_fields_without_duplicating_extracted_text()
    {
        var doc = Package("docx",("word/document.xml","""
            <document><body><p><r><t>One</t><footnoteReference id="4"/><br type="page"/><t>Two</t>
            <endnoteReference id="6"/><br type="page"/><t>Three</t></r></p>
            <sectPr><titlePg/><headerReference type="first" id="a"/><headerReference type="even" id="b"/>
            <headerReference type="default" id="c"/><footerReference type="default" id="d"/>
            <footerReference type="first" id="d"/><footerReference type="even" id="d"/>
            <pgNumType start="5" fmt="upperRoman"/><pgSz w="8000" h="10000"/>
            <pgMar top="1440" bottom="1440" left="720" right="720" header="360" footer="360"/></sectPr></body></document>
            """),("word/_rels/document.xml.rels","""
            <Relationships><Relationship Id="a" Target="header1.xml"/><Relationship Id="b" Target="header2.xml"/>
            <Relationship Id="c" Target="header3.xml"/><Relationship Id="d" Target="footer1.xml"/></Relationships>
            """),("word/settings.xml","<settings><evenAndOddHeaders/></settings>"),
            ("word/header1.xml","<hdr><p><r><t>Cover</t></r></p></hdr>"),
            ("word/header2.xml","<hdr><p><r><t>Even</t></r></p></hdr>"),
            ("word/header3.xml","<hdr><p><r><t>Odd</t></r></p></hdr>"),
            ("word/footnotes.xml","<footnotes><footnote id='4'><p><r><t>Note</t></r></p></footnote></footnotes>"),
            ("word/endnotes.xml","<endnotes><endnote id='6'><p><r><t>Ending</t></r></p></endnote></endnotes>"),
            ("word/footer1.xml","""
            <ftr><p><pPr><jc val="right"/></pPr><fldSimple instr="PAGE"><r><t>stale</t></r></fldSimple>
            <r><t>/</t><fldChar fldCharType="begin"/><instrText> NUMPAGES </instrText>
            <fldChar fldCharType="separate"/><t>old</t><fldChar fldCharType="end"/></r></p></ftr>
            """));
        foreach (var copy in new[] { doc,Text("json",doc.ToJson(true)) })
        {
            Assert.Equal(3,copy.Pages.Count);
            Assert.Single(copy.Blocks,b=>b.Kind == BlockKind.Footer);
            for (int i = 0; i < 3; i++)
            {
                var words = copy.Pages[i].ArtifactWords;
                Assert.Contains(words,w=>w.Text == new[]{"Cover","Even","Odd"}[i] && w.Box.Top == 18);
                Assert.Contains(words,w=>w.Text == new[]{"V/3","VI/3","VII/3"}[i] && Math.Abs(w.Box.Right-364)<.01 && w.Box.Bottom == 482);
            }
            Assert.Contains(copy.Pages[0].ArtifactWords,w=>w.Text.Contains("Note") && w.Box.Top > 350);
            Assert.DoesNotContain(copy.Pages[1].ArtifactWords,w=>w.Text.Contains("Note"));
            Assert.DoesNotContain(copy.Pages[1].ArtifactWords,w=>w.Text.Contains("Ending"));
            Assert.Contains(copy.Pages[2].ArtifactWords,w=>w.Text.Contains("Ending"));
            Assert.Equal(2,copy.Blocks.Count(b=>b.Kind == BlockKind.Footnote));
        }
    }

    private static DoclingDocument SheetWithPrintArea(string area) => Package("xlsx",("xl/workbook.xml",$"""
        <book><sheet name="Data"/><definedName localSheetId="0" name="_xlnm.Print_Area">{area}</definedName></book>
        """),("xl/worksheets/sheet1.xml","""
        <sheet><row><c><v>1</v></c><c><v>2</v></c></row><row><c><v>3</v></c><c><v>4</v></c></row>
        <mergeCell ref="B1:B2"/><pageMargins left="1" top="1"/></sheet>
        """));

    [Fact]
    public void Sheet_print_area_clips_a_merge_at_the_area_edge()
    {
        var doc = SheetWithPrintArea("Data!$A$1:$B$1");
        Assert.Single(doc.Pages);
        Assert.Equal(["1","2"],doc.Blocks[1].Words.Select(w=>w.Text));
        Assert.Equal(87,doc.Blocks[1].Box!.Bottom,4);
        Assert.True(doc.Blocks[1].Words[1].Box.Bottom <= 87);
        Assert.Equal(2,doc.Blocks[1].CellSpan(0,1).Height);
    }

    [Theory]
    [InlineData("Other!$A$1")]
    [InlineData("OFFSET(Data!$A$1,0,0,-1,1)")]
    [InlineData("INDEX(Data!$A$1:$A$2,3,1)")]
    [InlineData("_xlnm.Print_Area")]
    [InlineData("OFFSET(Other!A1,0,0)")]
    [InlineData("Data!$A$1,#REF!")]
    [InlineData("Data!$Z$99")]
    [InlineData("Data!$A$1:'bad")]
    [InlineData("")]
    public void Sheet_unusable_area_keeps_data_without_previewing_the_whole_sheet(string area)
    {
        var doc = SheetWithPrintArea(area);
        Assert.Empty(doc.Pages);
        Assert.Contains("sheet-print-area",doc.CompatibilityWarnings);
        Assert.Equal("3",doc.Blocks[1].Rows[1][0]);
    }

    [Fact]
    public void Sheet_width_fit_reserves_the_title_column_on_later_pages()
    {
        var doc = Package("xlsx",("xl/workbook.xml","""
            <book><sheet name="Data"/><definedName localSheetId="0" name="_xlnm.Print_Titles">Data!$A:$A</definedName></book>
            """),("xl/worksheets/sheet1.xml","""
            <sheet><sheetPr><pageSetUpPr fitToPage="true"/></sheetPr><sheetFormatPr defaultColWidth="50"/>
            <row><c><v>1</v></c><c><v>2</v></c><c><v>3</v></c><c><v>4</v></c><c><v>5</v></c></row>
            <pageMargins left="0.75" right="0.75"/><pageSetup paperSize="1" fitToWidth="2" fitToHeight="0"/></sheet>
            """));
        Assert.Equal(2,doc.Pages.Count);
        Assert.Equal(["1","2","3"],doc.Blocks[1].Words.Select(w=>w.Text));
        Assert.Equal(["1","4","5"],doc.Pages[1].ArtifactWords.Select(w=>w.Text));
        Assert.Equal(11*.63,doc.Pages[1].ArtifactWords[0].Style!.Size,4);
        Assert.DoesNotContain("sheet-scale",doc.CompatibilityWarnings);
    }

    [Fact]
    public void Sheet_reports_a_fit_target_below_the_minimum_scale()
    {
        var doc = Package("xlsx",("xl/workbook.xml","<book><sheet name='Data'/></book>"),
            ("xl/worksheets/sheet1.xml","""
            <sheet><sheetPr><pageSetUpPr fitToPage="1"/></sheetPr>
            <row ht="4000"><c><v>1</v></c></row><row ht="4000"><c><v>2</v></c></row>
            <pageMargins top="1" bottom="1"/><pageSetup paperSize="1" fitToHeight="1"/></sheet>
            """));
        Assert.Equal(2,doc.Pages.Count);
        Assert.Contains("sheet-scale",doc.CompatibilityWarnings);
        Assert.Equal(1.1,Assert.Single(doc.Pages[1].ArtifactWords).Style!.Size,4);
    }

    [Fact]
    public void Sheet_print_scale_changes_automatic_breaks_without_changing_the_extracted_table()
    {
        var doc = Package("xlsx",("xl/workbook.xml","<book><sheet name='Data'/></book>"),
            ("xl/worksheets/sheet1.xml","""
            <sheet><row ht="400"><c><v>1</v></c></row><row ht="400"><c><v>2</v></c></row>
            <pageMargins top="1" bottom="1"/><pageSetup paperSize="1" scale="75"/></sheet>
            """));
        Assert.Single(doc.Pages);
        var table = Assert.Single(doc.LogicalTables());
        Assert.Equal(672,table.Box!.Bottom,4);
        Assert.Equal(["1","2"],table.Words.Select(w=>w.Text));
        Assert.Equal(8.25,table.Words[1].Style!.Size,4);
    }

    [Fact]
    public void Word_scripts_and_explicit_position_use_the_surrounding_baseline_and_keep_logical_text()
    {
        var doc = Package("docx",("word/styles.xml","""
            <styles><docDefaults><rPrDefault><rPr><sz val="24"/></rPr></rPrDefault></docDefaults>
            <style styleId="Raised"><rPr><vertAlign val="superscript"/></rPr></style></styles>
            """),("word/document.xml","""
            <document><body><p><r><t>H</t></r><r><rPr><vertAlign val="subscript"/></rPr><t>2</t></r>
            <r><t>O</t></r><r><rPr><rStyle val="Raised"/></rPr><t>+</t></r>
            <r><rPr><position val="6"/></rPr><t>a</t></r><r><rPr><position val="-4"/></rPr><t>b</t></r></p>
            <p><r><t>Next</t></r></p><sectPr><pgSz w="8000" h="4000"/></sectPr></body></document>
            """));
        foreach (var copy in new[] {doc,Text("json",doc.ToJson(true))})
        {
            Assert.Equal("H2O+ab",copy.Blocks[0].Text);
            var words = copy.Blocks[0].Words;
            Assert.Equal(["H","2","O","+","a","b"],words.Select(w=>w.Text));
            Assert.Equal(12,words[0].Style!.Size,4);
            Assert.Equal(8,words[1].Style!.Size,4);
            Assert.Equal(8,words[3].Style!.Size,4);
            Assert.True(words[1].Box.Bottom > words[0].Box.Bottom);
            Assert.True(words[3].Box.Top < words[0].Box.Top);
            Assert.Equal(words[0].Box.Top-3,words[4].Box.Top,4);
            Assert.Equal(words[0].Box.Top+2,words[5].Box.Top,4);
            Assert.True(words.Max(w=>w.Box.Bottom) <= copy.Blocks[1].Words[0].Box.Top);
        }
    }

    [Fact]
    public void Excel_paginated_charts_follow_their_anchor_after_title_rows_and_column_breaks()
    {
        var doc = Package("xlsx",("xl/workbook.xml","""
            <book><sheet name="Data"/><definedName localSheetId="0" name="_xlnm.Print_Titles">Data!$1:$1</definedName></book>
            """),("xl/worksheets/sheet1.xml","""
            <worksheet><row ht="20"><c t="str"><v>Left</v></c><c t="str"><v>Right</v></c></row>
            <row ht="30"><c><v>1</v></c><c><v>2</v></c></row>
            <row ht="50"><c><v>3</v></c><c><v>4</v></c></row>
            <pageMargins left="1" top="1"/><pageSetup paperSize="1" pageOrder="overThenDown"/>
            <rowBreaks><brk id="2" man="1"/></rowBreaks><colBreaks><brk id="1" man="1"/></colBreaks>
            <drawing id="d"/></worksheet>
            """),
            ("xl/worksheets/_rels/sheet1.xml.rels","<Relationships><Relationship Id='d' Target='../drawings/d.xml'/></Relationships>"),
            ("xl/drawings/d.xml","""
            <wsDr><oneCellAnchor><from><col>1</col><row>2</row><colOff>127000</colOff></from>
            <ext cx="1270000" cy="635000"/><graphicFrame><chart id="a"/></graphicFrame></oneCellAnchor>
            <twoCellAnchor><from><col>0</col><row>1</row></from><to><col>1</col><row>2</row></to>
            <graphicFrame><chart id="b"/></graphicFrame></twoCellAnchor></wsDr>
            """),
            ("xl/drawings/_rels/d.xml.rels","<Relationships><Relationship Id='a' Target='../charts/c.xml'/><Relationship Id='b' Target='../charts/c.xml'/></Relationships>"),
            ("xl/charts/c.xml","<chart><title><t>Pie</t></title><pieChart><ser><val><pt idx='0'><v>1</v></pt></val></ser></pieChart></chart>"));
        Assert.Equal(4,doc.Pages.Count);
        Assert.DoesNotContain("sheet-pagination",doc.CompatibilityWarnings);
        Assert.Equal([4,4,1,1],doc.Blocks.Skip(2).Select(b=>b.PageNumber));
        Assert.Equal(new DocumentBox(82,92,182,142),doc.Blocks[3].Box);
        Assert.Equal(92,doc.Blocks[5].Box!.Top,4);
        Assert.Equal(122,doc.Blocks[5].Box!.Bottom,4);
        Assert.Equal([1,0,0,1],doc.Pages.Select(page=>page.Shapes.Count(s=>s.Path != null)));
        foreach (var copy in new[] { doc,Text("json",doc.ToJson(true)) })
        {
            // Neither the series table nor the cell beneath the pie should
            // paint black text over the blue and white chart.
            var pixels = copy.RenderPage(4,region:new PageRegion(82,92,100,50)).Pixels;
            Assert.Equal(0x44,pixels[(25*100+50)*4]);
            for (int i = 0; i < pixels.Length; i += 4)
                Assert.True(pixels[i] >= 0x44 && pixels[i+1] >= 0x72 && pixels[i+2] >= 0xc4);
        }
        Assert.All(doc.Pages,page=>Assert.Equal(612,page.Width));
    }

    [Fact]
    public void Word_bidirectional_formatting_keeps_rtl_run_origins_and_does_not_add_spaces()
    {
        var doc = Package("docx",("word/document.xml","""
            <document><body><p><pPr><bidi/></pPr><r><rPr><szCs val="30"/></rPr><t>של</t></r>
            <r><rPr><color val="004422"/></rPr><t>ום</t></r><r><t> 42</t></r></p>
            <sectPr><pgSz w="8000" h="4000"/></sectPr></body></document>
            """));
        var block = Assert.Single(doc.Blocks);
        Assert.Equal("שלום 42",block.Text);
        Assert.Equal(["של","ום","42"],block.Words.Select(w=>w.Text));
        Assert.Equal(328,block.Words[0].Box.Right,4);
        Assert.Equal(block.Words[0].Box.Left,block.Words[1].Box.Right,4);
        Assert.True(block.Words[2].Box.Right < block.Words[1].Box.Left);
    }

    [Fact]
    public void Word_layout_keeps_run_boundaries_inside_a_word_and_resolves_script_faces()
    {
        var doc = Package("docx",("word/styles.xml","""
            <styles><style styleId="Accent"><rPr><rFonts ascii="Courier"/><sz val="40"/><color val="aa2200"/></rPr></style></styles>
            """),("word/document.xml","""
            <document><body><p><r><rPr><sz val="20"/></rPr><t>pre</t></r>
            <r><rPr><rStyle val="Accent"/></rPr><t>fix</t></r>
            <r><rPr><rFonts ascii="Arial" eastAsia="Mincho" cs="Naskh"/><sz val="22"/><szCs val="28"/></rPr>
            <t> 東京 سلام</t></r></p>
            <sectPr><pgSz w="8000" h="4000"/></sectPr></body></document>
            """));
        var block = Assert.Single(doc.Blocks);
        Assert.Equal("prefix 東京 سلام",block.Text);
        Assert.Equal(["pre","fix","東京","سلام"],block.Words.Select(w=>w.Text));
        Assert.Equal(new DocumentTextStyle("Courier",20,0xaa2200),block.Words[1].Style);
        Assert.Equal(36,block.Words[1].Box.Right-block.Words[1].Box.Left,4);
        Assert.Equal(block.Words[0].Box.Right,block.Words[1].Box.Left,4);
        Assert.Equal("Mincho",block.Words[2].Style!.Font);
        Assert.Equal(new DocumentTextStyle("Naskh",14,0),block.Words[3].Style);
        Assert.Equal(block.Words[0].Box.Top+8.5,block.Words[1].Box.Top+17,4);
    }

    [Fact]
    public void Excel_statistics_feed_conditional_styles_and_anchored_charts()
    {
        var doc = Package("xlsx",("xl/workbook.xml","<book><sheet name='Data'/></book>"),
            ("xl/styles.xml","""
                <styleSheet><dxfs><dxf><font><color rgb="FFFF0000"/></font>
                <fill><patternFill><bgColor rgb="FFFFFF22"/></patternFill></fill></dxf></dxfs></styleSheet>
                """),
            ("xl/worksheets/sheet1.xml","""
                <worksheet><row><c><v>1</v></c><c><v>3</v></c><c><v>2</v></c></row>
                <row><c><f>MEDIAN(A1:C1)</f></c><c><f>_xlfn.STDEV.S(A1:C1)</f></c><c><f>SUMSQ(A1:C1)</f></c></row>
                <conditionalFormatting sqref="A2:C2"><cfRule type="cellIs" dxfId="0" priority="1" operator="greaterThan">
                <formula>1</formula></cfRule></conditionalFormatting><drawing id="d"/></worksheet>
                """),
            ("xl/worksheets/_rels/sheet1.xml.rels","<Relationships><Relationship Id='d' Target='../drawings/d.xml'/></Relationships>"),
            ("xl/drawings/d.xml","""
                <wsDr><oneCellAnchor><from><col>0</col><row>2</row></from>
                <ext cx="1270000" cy="635000"/><graphicFrame><chart id="a"/></graphicFrame></oneCellAnchor></wsDr>
                """),
            ("xl/drawings/_rels/d.xml.rels","<Relationships><Relationship Id='a' Target='../charts/c.xml'/></Relationships>"),
            ("xl/charts/c.xml","<chart><pieChart><ser><val><pt idx='0'><v>1</v></pt><pt idx='1'><v>2</v></pt></val></ser></pieChart></chart>"));
        Assert.Equal(["2","1","14"],doc.Blocks[1].Rows[1]);
        Assert.Equal(["2","14"],doc.Blocks[1].Words.Where(w=>w.Style?.Rgb == 0xff0000).Select(w=>w.Text));
        Assert.Equal(2,doc.Pages[0].Shapes.Count(s=>s.Rgb == 0xffff22));
        Assert.Equal(2,doc.Pages[0].Shapes.Count(s=>s.Path != null));
        Assert.Equal(new DocumentBox(8,38,108,88),doc.Blocks[2].Box);
        Assert.Equal(96,doc.Pages[0].Height);
    }

    [Fact]
    public void Presentation_inherits_background_and_decorations_and_can_hide_master_shapes()
    {
        const string layoutLink = "<Relationships><Relationship Id='l' Target='../slideLayouts/l.xml'/></Relationships>";
        var doc = Package("pptx",("ppt/presentation.xml","<presentation><sldSz cx='1270000' cy='1270000'/><sldId/><sldId/></presentation>"),
            ("ppt/slides/slide1.xml","<sld><sp><p><t>Hello</t></p></sp></sld>"),
            ("ppt/slides/slide2.xml","<sld showMasterSp='0'/>"),
            ("ppt/slides/_rels/slide1.xml.rels",layoutLink),("ppt/slides/_rels/slide2.xml.rels",layoutLink),
            ("ppt/slideLayouts/l.xml","<sldLayout/>"),
            ("ppt/slideLayouts/_rels/l.xml.rels","<Relationships><Relationship Id='m' Target='../slideMasters/m.xml'/></Relationships>"),
            ("ppt/slideMasters/m.xml","""
                <sldMaster><bgPr><solidFill><srgbClr val="001122"/></solidFill></bgPr>
                <sp><spPr><xfrm><off x="0" y="0"/><ext cx="254000" cy="127000"/></xfrm>
                <prstGeom prst="hexagon"/><solidFill><srgbClr val="112233"/></solidFill></spPr></sp></sldMaster>
                """));
        Assert.Equal(0x001122,Assert.Single(doc.Pages[1].Shapes).Rgb);
        Assert.Equal(0x112233,doc.Pages[0].Shapes[1].Rgb);
        Assert.NotNull(doc.Pages[0].Shapes[1].Path);
        Assert.Equal("Hello",Assert.Single(doc.Blocks).Text);
    }

    [Theory]
    [InlineData("wrapSquare",55,10)]
    [InlineData("wrapTopAndBottom",10,40)]
    public void Word_reflows_the_anchor_paragraph_and_releases_the_exclusion(string mode,double left,double top)
    {
        var doc = Package("docx", ("word/document.xml",$"""
            <document><body><p><r><drawing><anchor distR="63500" distB="25400">
            <positionH relativeFrom="margin"><align>left</align></positionH>
            <positionV relativeFrom="paragraph"><posOffset>0</posOffset></positionV>
            <extent cx="508000" cy="355600"/><{mode} wrapText="right"/><blip embed="a"/></anchor></drawing>
            <t>One two three four five six seven eight nine ten</t></r></p>
            <p><r><t>After</t></r></p>
            <sectPr><pgSz w="2400" h="4000"/><pgMar left="200" right="200" top="200" bottom="200"/></sectPr></body></document>
            """), ("word/_rels/document.xml.rels","<Relationships><Relationship Id='a' Target='media/a.png'/></Relationships>"),
            ("word/media/a.png","base64:iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII="));
        Assert.Equal(new DocumentBox(10,10,50,38),doc.Blocks[1].Box);
        var words = doc.Blocks[0].Words;
        Assert.Equal(10,words.Count);
        Assert.Equal(left,words[0].Box.Left);
        Assert.Equal(top,words[0].Box.Top);
        Assert.All(words.Where(w=>w.Box.Top < 40),w=>Assert.True(w.Box.Left >= 55));
        Assert.Contains(words,w=>w.Box.Top >= 40 && w.Box.Left == 10);
        Assert.Equal(10,Assert.Single(doc.Blocks[2].Words).Box.Left);
    }

    [Fact]
    public void Word_remeasures_lines_in_a_narrower_second_column()
    {
        var doc = Package("docx", ("word/document.xml","""
            <document><body><p><r><t>aaaa aaaa aaaa aaaa aaaa aaaa aaaa aaaa aaaa aaaa aaaa aaaa</t></r></p>
            <sectPr><pgSz w="3600" h="1000"/><pgMar left="200" right="200" top="200" bottom="200"/>
            <cols num="2" equalWidth="0"><col w="2100" space="200"/><col w="900"/></cols></sectPr></body></document>
            """));
        // Helvetica "a" advances 556 units per em. Four words plus three spaces exceed 105 pt.
        Assert.Equal([6,2,4],doc.Blocks.Select(b=>b.Words.Count));
        Assert.All(doc.Blocks.SelectMany(b=>b.Words),w=>Assert.Equal(4*11*.556,w.Box.Right-w.Box.Left,3));
    }

    [Fact]
    public void Excel_overlays_relative_rules_and_color_scales_and_wraps_only_the_preview()
    {
        var doc = Package("xlsx",("xl/workbook.xml","<book><sheet name='Data'/></book>"),
            ("xl/styles.xml","""
                <styleSheet><cellXfs><xf/><xf><alignment wrapText="1" vertical="top"/></xf></cellXfs>
                <dxfs><dxf><font><color rgb="FFFF0000"/></font></dxf>
                <dxf><fill><patternFill><bgColor rgb="FFFFFF22"/></patternFill></fill></dxf></dxfs></styleSheet>
                """),
            ("xl/worksheets/sheet1.xml","""
                <worksheet><row><c><v>0</v></c><c t="str"><v>Zero</v></c></row>
                <row ht="36"><c><v>1</v></c><c t="str" s="1"><v>One line two</v></c></row>
                <row><c><v>2</v></c><c t="str"><v>Two</v></c></row>
                <conditionalFormatting sqref="B1:B2 B3">
                <cfRule type="expression" dxfId="1" priority="3"><formula>TRUE</formula></cfRule>
                <cfRule type="expression" dxfId="0" priority="2"><formula>$A1&gt;$A$1</formula></cfRule>
                <cfRule type="expression" priority="1" stopIfTrue="1"><formula>$A1=2</formula></cfRule>
                </conditionalFormatting>
                <conditionalFormatting sqref="A1:A3"><cfRule type="colorScale" priority="4">
                <colorScale><cfvo type="min"/><cfvo type="max"/><color rgb="000000"/><color rgb="FFFFFF"/></colorScale>
                </cfRule></conditionalFormatting></worksheet>
                """));
        Assert.Equal("One line two",doc.Blocks[1].Rows[1][1]);
        var colored = doc.Blocks[1].Words.Where(w=>w.Style?.Rgb == 0xff0000).ToArray();
        Assert.Equal(["One line","two"],colored.Select(w=>w.Text));
        Assert.Equal(11,colored[1].Box.Top-colored[0].Box.Top);
        Assert.Equal(2,doc.Pages[0].Shapes.Count(s=>s.Rgb == 0xffff22));
        Assert.Contains(doc.Pages[0].Shapes,s=>s.Rgb == 0x808080);
    }

    [Fact]
    public void Presentation_inherits_text_by_property_and_fills_open_beziers_without_a_closing_stroke()
    {
        var doc = Package("pptx",("ppt/presentation.xml","<presentation><sldSz cx='1270000' cy='1270000'/><sldId/></presentation>"),
            ("ppt/slides/slide1.xml","""
                <sld><sp><ph idx="1"/><txBody><p><pPr lvl="1"/><r><rPr sz="1200"/><t>Text</t></r></p></txBody></sp>
                <sp><spPr><xfrm><off x="127000" y="127000"/><ext cx="508000" cy="254000"/></xfrm>
                <custGeom><pathLst><path w="100" h="100"><moveTo><pt x="0" y="100"/></moveTo>
                <quadBezTo><pt x="50" y="-100"/><pt x="100" y="100"/></quadBezTo></path></pathLst></custGeom>
                <solidFill><srgbClr val="112233"/></solidFill><ln><solidFill><srgbClr val="abcdef"/></solidFill></ln>
                </spPr></sp></sld>
                """),
            ("ppt/slides/_rels/slide1.xml.rels","<Relationships><Relationship Id='l' Target='../slideLayouts/l.xml'/></Relationships>"),
            ("ppt/slideLayouts/l.xml","""
                <sldLayout><sp><ph type="title" idx="1"/><txBody><bodyPr anchor="b"/>
                <lstStyle><lvl2pPr algn="r"/></lstStyle></txBody></sp></sldLayout>
                """),
            ("ppt/slideLayouts/_rels/l.xml.rels","<Relationships><Relationship Id='m' Target='../slideMasters/m.xml'/></Relationships>"),
            ("ppt/slideMasters/m.xml","""
                <sldMaster><clrMap tx1="accent1"/><sp><ph type="title"/><spPr>
                <xfrm><off x="0" y="0"/><ext cx="1270000" cy="1270000"/></xfrm></spPr></sp>
                <txStyles><titleStyle><lvl2pPr algn="ctr"><defRPr sz="3000"><latin typeface="Cambria"/>
                <solidFill><schemeClr val="tx1"><shade val="50000"/></schemeClr></solidFill>
                </defRPr></lvl2pPr></titleStyle></txStyles></sldMaster>
                """),
            ("ppt/slideMasters/_rels/m.xml.rels","<Relationships><Relationship Id='t' Target='../theme/t.xml'/></Relationships>"),
            ("ppt/theme/t.xml","<theme><clrScheme><accent1><srgbClr val='224466'/></accent1></clrScheme></theme>"));
        var word = Assert.Single(Assert.Single(doc.Blocks).Words);
        Assert.Equal(new DocumentTextStyle("Cambria",12,0x112233),word.Style);
        Assert.Equal(100,word.Box.Right,4);
        Assert.Equal(100,word.Box.Bottom,4);
        var shapes = Assert.Single(doc.Pages).Shapes;
        Assert.Equal(24,shapes.Count(s=>!s.Filled));
        var path = Assert.Single(shapes,s=>s.Filled);
        Assert.Equal(25,path.Path!.Segments.Count);
        Assert.Equal(10,path.Y1,4);
        Assert.Equal(50,path.X2,4);
        Assert.Equal((50d,30d,10d,30d),path.Path.Segments[^1]);
    }

    [Fact]
    public void Slide_arc_uses_the_ellipse_radii_and_unsupported_guides_do_not_draw_rectangles()
    {
        var doc = Package("pptx",("ppt/presentation.xml","<presentation><sldSz cx='1270000' cy='1270000'/><sldId/></presentation>"),
            ("ppt/slides/slide1.xml","""
                <sld><sp><spPr><xfrm><off x="0" y="0"/><ext cx="1270000" cy="1270000"/></xfrm>
                <custGeom><pathLst><path w="100" h="100"><moveTo><pt x="90" y="50"/></moveTo>
                <arcTo wR="40" hR="20" stAng="0" swAng="-10800000"/><close/></path>
                <path w="100" h="100"><moveTo><pt x="guide" y="0"/></moveTo></path></pathLst></custGeom>
                <solidFill><srgbClr val="112233"/></solidFill></spPr></sp></sld>
                """));
        var shape = Assert.Single(Assert.Single(doc.Pages).Shapes);
        Assert.Contains("slide-geometry",doc.CompatibilityWarnings);
        Assert.Equal(10,shape.X1,4);
        Assert.Equal(30,shape.Y1,4);
        Assert.Equal(90,shape.X2,4);
        Assert.Equal(50,shape.Y2,4);
    }

    [Fact]
    public void Word_theme_fonts_resolve_major_minor_and_script_faces_in_paragraphs_and_tables()
    {
        var doc = Package("docx",("word/document.xml","""
            <document><body><p><r><rPr><rFonts asciiTheme="majorHAnsi" ascii="Legacy"/></rPr><t>Heading</t></r>
            <r><t> Body 日本 سلام</t></r><r><rPr><rFonts ascii="Direct"/></rPr><t> Local</t></r></p>
            <tbl><tr><tc><p><r><t>Table</t></r></p></tc></tr></tbl>
            <sectPr><pgSz w="16000" h="12000"/></sectPr></body></document>
            """),("word/styles.xml","""
            <styles><docDefaults><rPrDefault><rPr>
            <rFonts asciiTheme="minorHAnsi" eastAsiaTheme="minorEastAsia" cstheme="minorBidi"/>
            </rPr></rPrDefault></docDefaults></styles>
            """),("word/_rels/document.xml.rels","<Relationships><Relationship Id='t' Target='theme/custom.xml'/></Relationships>"),
            ("word/theme/custom.xml","""
            <theme><fontScheme><majorFont><latin typeface="Display"/></majorFont>
            <minorFont><latin typeface="BodyFace"/><ea typeface="East"/><cs typeface="Arabic"/></minorFont></fontScheme></theme>
            """));
        Assert.Equal(["Display","BodyFace","East","Arabic","Direct"],doc.Blocks[0].Words.Select(w=>w.Style!.Font));
        Assert.Equal("BodyFace",Assert.Single(doc.Blocks[1].Words).Style!.Font);
    }

    [Fact]
    public void Word_uses_embedded_obfuscated_truetype_for_ligatures_and_keeps_logical_text()
    {
        var font = File.ReadAllBytes(Path.Combine(LocalizationTests.FindRoot(),"src/Dnet.Photon/Roboto-Regular.ttf"));
        for (int i = 0; i < 32; i++) font[i] ^= (byte)(15-i%16);
        DoclingDocument Read(byte[] data) => Package("docx",
            ("word/document.xml","""
                <document><body><p><r><rPr><rFonts ascii="Roboto"/></rPr><t>fi WWW</t></r></p>
                <sectPr><pgSz w="8000" h="12000"/></sectPr></body></document>
                """),
            ("word/fontTable.xml","""
                <fonts xmlns:r="r"><font name="Roboto"><embedRegular r:id="face"
                fontKey="{00010203-0405-0607-0809-0A0B0C0D0E0F}"/></font></fonts>
                """),
            ("word/_rels/fontTable.xml.rels","<Relationships><Relationship Id='face' Target='fonts/a.odttf'/></Relationships>"),
            ("word/fonts/a.odttf","base64:"+Convert.ToBase64String(data)));
        var doc = Read(font);
        var words = Assert.Single(doc.Blocks).Words;
        Assert.Single(words[0].Glyphs);
        Assert.Equal(3,words[1].Glyphs.Count);
        Assert.Equal("fi WWW",doc.ToPlainText());
        Assert.DoesNotContain("embedded-font",doc.CompatibilityWarnings);
        Assert.Contains("embedded-font",Read(new byte[64]).CompatibilityWarnings);
    }

    [Fact]
    public void Office_supplied_truetype_advances_match_the_font_tables_and_leave_the_stream_open()
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer,ZipArchiveMode.Create,true))
        using (var writer = new StreamWriter(zip.CreateEntry("word/document.xml").Open()))
            writer.Write("""
                <document><body><p><r><rPr><rFonts ascii="Roboto"/><sz val="32"/></rPr><t>W i</t></r></p>
                <sectPr><pgSz w="8000" h="12000"/></sectPr></body></document>
                """);
        var font = File.ReadAllBytes(Path.Combine(LocalizationTests.FindRoot(),"src/Dnet.Photon/Roboto-Regular.ttf"));
        long start = buffer.Position;
        var doc = DocumentConverter.ConvertPackageWithFonts(buffer,"fonts.docx",new Dictionary<string,byte[]> { ["Roboto"]=font });
        Assert.Equal(start,buffer.Position);
        // Units per em from head. Advances of glyphs 59 and 77 from hmtx.
        var words = Assert.Single(doc.Blocks).Words;
        Assert.Equal(16*1817/2048d,words[0].Box.Right-words[0].Box.Left,5);
        Assert.Equal(16*497/2048d,words[1].Box.Right-words[1].Box.Left,5);
        Assert.False(doc.Metadata.ContainsKey("compatibility.font-substitution"));
        var substitute = DocumentConverter.ConvertPackageWithFonts(buffer,"fonts.docx",new Dictionary<string,byte[]> { ["Other"]=font });
        Assert.Contains("font-substitution",substitute.CompatibilityWarnings);
        var fallback = DocumentConverter.ConvertPackage(buffer,"fonts.docx");
        Assert.Equal("true",fallback.Metadata["compatibility.font-substitution"]);
        Assert.Equal(doc.ToMarkdown(),fallback.ToMarkdown());
    }

    [Fact]
    public void Word_preserves_logical_text_with_visual_bidi_and_inherited_spacing_and_cell_padding()
    {
        var doc = Package("docx",("word/styles.xml","""
            <styles><docDefaults><pPrDefault><pPr><spacing after="100" lineRule="exact" line="360"/></pPr></pPrDefault></docDefaults>
            <style type="table" default="1" styleId="TableNormal"><tblPr><tblCellMar><left w="120"/></tblCellMar></tblPr></style></styles>
            """),("word/document.xml","""
            <document><body><p><pPr><bidi/></pPr><r><t>שלום 12 עולם</t></r></p>
            <p><r><t>Next</t></r></p><tbl><tr><tc><p><r><t>Cell</t></r></p></tc></tr></tbl>
            <sectPr><pgSz w="6000" h="8000"/></sectPr></body></document>
            """));
        var words = doc.Blocks[0].Words;
        Assert.Equal(["שלום","12","עולם"],words.Select(w=>w.Text));
        Assert.True(words[0].Box.Left > words[1].Box.Right && words[1].Box.Left > words[2].Box.Right);
        Assert.Equal(228,words[0].Box.Right,4);
        Assert.Equal(72+18-11*1.2,words[0].Box.Top,4);
        Assert.Equal(23,doc.Blocks[1].Words[0].Box.Top-words[0].Box.Top,4);
        Assert.Equal(78,doc.Blocks[2].Words[0].Box.Left,4);
        Assert.Empty(doc.Pages[0].Shapes);
    }

    [Fact]
    public void Office_print_frame_and_text_body_use_physical_insets()
    {
        var sheet = Package("xlsx",("xl/workbook.xml","<book><sheet name='Data'/></book>"),
            ("xl/worksheets/sheet1.xml","""
            <sheet><row><c t="str"><v>Data</v></c></row><pageMargins left="1" top="0.5"/>
            <pageSetup paperSize="1" orientation="landscape"/></sheet>
            """));
        var page = Assert.Single(sheet.Pages);
        Assert.Equal(792,page.Width);
        Assert.Equal(612,page.Height);
        Assert.InRange(sheet.Blocks[1].Words[0].Box.Left,72,76);
        var slide = Package("pptx",("ppt/presentation.xml","<presentation><sldSz cx='1270000' cy='1270000'/><sldId/></presentation>"),
            ("ppt/slides/slide1.xml","""
                <sld><sp><spPr><xfrm><off x="0" y="0"/><ext cx="1270000" cy="1270000"/></xfrm></spPr>
                <txBody><bodyPr lIns="127000" tIns="63500"/><p><r><t>Text</t></r></p></txBody></sp></sld>
                """));
        var word = Assert.Single(slide.Blocks[0].Words);
        Assert.Equal(10,word.Box.Left,4);
        Assert.Equal(5,word.Box.Top,4);
    }

    private sealed class BatchStream : MemoryStream
    {
        internal int Writes;
        public override bool CanSeek => false;
        public override void Write(byte[] buffer,int offset,int count)
        {
            Writes++;
            base.Write(buffer,offset,count);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Json_batches_match_the_string_export_on_a_nonseekable_stream(bool extensions)
    {
        var doc = Text("md",string.Join("\n\n",Enumerable.Repeat("## Guía de envío 漢字",1500)));
        using var output = new BatchStream();
        doc.WriteJson(output,extensions);
        Assert.True(output.Writes > 1);
        Assert.Equal(Encoding.UTF8.GetBytes(doc.ToJson(extensions)),output.ToArray());
        Assert.True(output.CanWrite);
    }

    [Fact]
    public void Office_previews_share_proportional_advances_across_formats()
    {
        var doc = Package("docx",("word/document.xml","""
            <document><body><p><r><t>WWW iii</t></r></p><sectPr><pgSz w="6000" h="8000"/></sectPr></body></document>
            """));
        var sheet = Package("xlsx",("xl/workbook.xml","<book><sheet name='Data'/></book>"),
            ("xl/worksheets/sheet1.xml","<sheet><row><c t='str'><v>WWW</v></c><c t='str'><v>iii</v></c></row></sheet>"));
        var slide = Package("pptx",("ppt/presentation.xml","<presentation><sldSz cx='1270000' cy='1270000'/><sldId/></presentation>"),
            ("ppt/slides/slide1.xml","""
                <sld><sp><spPr><xfrm><off x="0" y="0"/><ext cx="444500" cy="1270000"/></xfrm></spPr>
                <txBody><p><r><rPr sz="1100"/><t>WWW iii</t></r></p></txBody></sp></sld>
                """));
        foreach (var words in new[] { doc.Blocks[0].Words,sheet.Blocks[1].Words,slide.Blocks[0].Words })
        {
            Assert.Equal(["WWW","iii"],words.Select(w=>w.Text));
            Assert.Equal(.944*33,words[0].Box.Right-words[0].Box.Left,5);
            Assert.Equal(.222*33,words[1].Box.Right-words[1].Box.Left,5);
        }
        Assert.Equal(11,slide.Blocks[0].Words[1].Box.Top,4);
        Assert.Equal("WWW iii",slide.Blocks[0].Text);
    }

    [Fact]
    public void Excel_auto_height_moves_following_rows_and_reports_unsupported_rules_and_formulas()
    {
        var doc = Package("xlsx",("xl/workbook.xml","<book><sheet name='Data'/></book>"),
            ("xl/styles.xml","<styleSheet><cellXfs><xf><alignment wrapText='1'/></xf><xf/></cellXfs></styleSheet>"),
            ("xl/worksheets/sheet1.xml","""
                <sheet><row><c t="str"><v>WWW WWW WWW</v></c></row>
                <row><c s="1"><f>CUSTOM(123)</f></c></row>
                <conditionalFormatting sqref="A1"><cfRule type="iconSet"/></conditionalFormatting></sheet>
                """));
        Assert.Equal(["WWW","WWW","WWW","=CUSTOM(123)"],doc.Blocks[1].Words.Select(w=>w.Text));
        Assert.True(doc.Blocks[1].Words[3].Box.Top >= doc.Blocks[1].Words[2].Box.Bottom);
        Assert.Contains("sheet-rule",doc.CompatibilityWarnings);
        Assert.Contains("sheet-formula",doc.CompatibilityWarnings);
        Assert.Equal(doc.CompatibilityWarnings,Text("json",doc.ToJson(true)).CompatibilityWarnings);
    }

    [Fact]
    public void Word_table_edges_use_individual_styles_and_honor_nil_overrides()
    {
        var doc = Package("docx",("word/document.xml","""
            <document><body><tbl><tblPr><tblBorders><top val="single" color="123456" sz="8"/>
            <insideV val="single" color="654321" sz="4"/></tblBorders></tblPr>
            <tr><tc><tcPr><tcBorders><top val="nil"/><bottom val="single" color="abcdef" sz="16"/></tcBorders></tcPr>
            <p><r><t>A</t></r></p></tc><tc><p><r><t>B</t></r></p></tc></tr></tbl>
            <sectPr><pgSz w="4000" h="4000"/><pgMar left="200" right="200" top="200" bottom="200"/></sectPr></body></document>
            """));
        var lines = Assert.Single(doc.Pages).Shapes;
        Assert.Equal(3,lines.Count);
        Assert.Contains(lines,s=>s.Rgb==0x123456 && s.X1==100 && s.StrokeWidth==1);
        Assert.Contains(lines,s=>s.Rgb==0xabcdef && s.X2==100 && s.StrokeWidth==2);
        Assert.Contains(lines,s=>s.Rgb==0x654321 && s.X1==100 && s.X2==100);
    }

    [Fact]
    public void Excel_icon_thresholds_handle_reverse_order_strict_boundaries_and_hidden_values()
    {
        var doc = Package("xlsx",("xl/workbook.xml","<book><sheet name='Data'/></book>"),
            ("xl/worksheets/sheet1.xml","""
            <sheet><row><c><v>0</v></c><c><v>50</v></c><c><v>75</v></c><c><v>100</v></c></row>
            <conditionalFormatting sqref="A1:D1"><cfRule type="iconSet">
            <iconSet iconSet="3TrafficLights1" reverse="1" showValue="0"><cfvo type="percent" val="0"/>
            <cfvo type="num" val="50" gte="0"/><cfvo type="percentile" val="90"/></iconSet>
            </cfRule></conditionalFormatting></sheet>
            """));
        Assert.DoesNotContain("sheet-rule",doc.CompatibilityWarnings);
        Assert.Contains("100",doc.ToMarkdown());
        Assert.Empty(doc.Blocks[1].Words);
        var icons = doc.Pages[0].Shapes.Where(s=>s.Path != null).ToArray();
        Assert.Equal(4,icons.Length);
        Assert.Equal(icons[0].Rgb,icons[1].Rgb);
        Assert.Equal(3,icons.Select(s=>s.Rgb).Distinct().Count());
    }

    [Theory]
    [InlineData("roundRect")]
    [InlineData("upArrow")]
    [InlineData("star5")]
    [InlineData("octagon")]
    public void Slides_draw_common_presets_as_closed_paths(string preset)
    {
        var doc = Package("pptx",("ppt/presentation.xml","<presentation><sldSz cx='1270000' cy='1270000'/><sldId/></presentation>"),
            ("ppt/slides/slide1.xml",$"""
                <sld><sp><spPr><xfrm><off x="0" y="0"/><ext cx="1270000" cy="635000"/></xfrm>
                <prstGeom prst="{preset}"/><solidFill><srgbClr val="012345"/></solidFill></spPr></sp></sld>
                """));
        Assert.Empty(doc.CompatibilityWarnings);
        var path = Assert.Single(Assert.Single(doc.Pages).Shapes).Path!;
        Assert.True(path.Segments.Count >= 7);
        Assert.Equal(path.Segments[0].X1,path.Segments[^1].X2);
        Assert.Equal(path.Segments[0].Y1,path.Segments[^1].Y2);
    }

    [Fact]
    public void Powerpoint_guides_resolve_adjustments_before_the_group_transform()
    {
        var doc = Package("pptx",("ppt/presentation.xml","<presentation><sldSz cx='1270000' cy='1270000'/><sldId/></presentation>"),
            ("ppt/slides/slide1.xml","""
                <sld><sp><spPr><xfrm flipH="1"><off x="0" y="0"/><ext cx="1270000" cy="1270000"/></xfrm>
                <custGeom><avLst><gd name="adj" fmla="val 25000"/></avLst>
                <gdLst><gd name="inset" fmla="*/ w adj 100000"/></gdLst>
                <pathLst><path><moveTo><pt x="inset" y="t"/></moveTo><lnTo><pt x="hc" y="vc"/></lnTo>
                <lnTo><pt x="inset" y="b"/></lnTo><close/></path></pathLst></custGeom>
                <solidFill><srgbClr val="012345"/></solidFill></spPr></sp></sld>
                """));
        Assert.Empty(doc.CompatibilityWarnings);
        var shape = Assert.Single(Assert.Single(doc.Pages).Shapes);
        Assert.Equal(50,shape.X1,4);
        Assert.Equal(75,shape.X2,4);
        Assert.Equal(3,shape.Path!.Segments.Count);
    }

    [Fact]
    public async Task Memory_packages_skip_unused_entries_and_honor_size_and_cancellation()
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer,ZipArchiveMode.Create,true))
        {
            using (var writer = new StreamWriter(zip.CreateEntry("word/document.xml").Open()))
                writer.Write("<document><body><p><r><t>Short</t></r></p></body></document>");
            using var unused = zip.CreateEntry("word/media/padding",CompressionLevel.NoCompression).Open();
            unused.Write(new byte[4*1024*1024]);
        }
        buffer.Position = 0;
        await Assert.ThrowsAsync<InvalidDataException>(()=>DocumentConverter.ConvertAsync(buffer,"big.docx",1024));
        await Assert.ThrowsAsync<OperationCanceledException>(()=>DocumentConverter.ConvertAsync(buffer,"big.docx",
            cancellationToken:new CancellationToken(true)));
        Assert.Equal(0,buffer.Position);
        long before = GC.GetAllocatedBytesForCurrentThread();
        var doc = await DocumentConverter.ConvertAsync(buffer,"big.DOCX");
        long used = GC.GetAllocatedBytesForCurrentThread()-before;
        Assert.True(used < buffer.Length/2,$"Unexpected archive copy, allocated {used} bytes.");
        Assert.Equal("Short",doc.ToPlainText());
        Assert.Equal(buffer.Length,buffer.Position);
    }

    [Fact]
    public void Truncated_packages_and_invalid_font_tables_fail_with_bounded_errors()
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer,ZipArchiveMode.Create,true))
        using (var writer = new StreamWriter(zip.CreateEntry("word/document.xml").Open()))
            writer.Write("<document><body/></document>");
        var archive = buffer.ToArray();
        for (int n = 0; n < archive.Length; n += 7)
            Assert.Throws<InvalidDataException>(()=>DocumentConverter.Convert(archive[..n],"broken.docx"));
        Assert.Throws<InvalidDataException>(()=>Package("docx",("word/document.xml","<document><body/></document>"),
            ("word/fontTable.xml","<!DOCTYPE fonts [<!ENTITY x 'test'>]><fonts>&x;</fonts>")));
    }

    [Fact]
    public void Streaming_office_xml_keeps_whitespace_and_prohibits_dtd()
    {
        string padding = string.Concat(Enumerable.Repeat("<!--"+new string('a',1024)+"-->",1024));
        var doc = Package("docx",("word/document.xml","<document><body>"+padding+
            "<p><r><t>Hola</t><t> </t><t>世界</t></r></p></body></document>"));
        Assert.Equal("Hola 世界",doc.ToMarkdown());
        Assert.Throws<InvalidDataException>(()=>Package("docx",("word/document.xml",
            "<!DOCTYPE document [<!ENTITY text 'secret'>]><document><body><p><t>&text;</t></p></body></document>")));
    }

    [Fact]
    public void Office_reads_custom_number_formats_and_cached_chart_series()
    {
        var sheet = Package("xlsx",("xl/workbook.xml","<workbook><sheet name='Data'/></workbook>"),
            ("xl/styles.xml","<styles><numFmts><numFmt numFmtId='164' formatCode='0.000%'/></numFmts><cellXfs><xf numFmtId='164'/></cellXfs></styles>"),
            ("xl/worksheets/sheet1.xml","<worksheet><row><c s='0'><v>0.2511</v></c></row></worksheet>"));
        Assert.Equal("25.110%",sheet.Blocks[1].Rows[0][0]);
        var slides = Package("pptx",("ppt/presentation.xml","<presentation><sldId/></presentation>"),
            ("ppt/slides/slide1.xml","<sld xmlns:r='r'><graphicFrame><xfrm><off x='127000' y='254000'/><ext cx='1270000' cy='635000'/></xfrm><chart r:id='a'/></graphicFrame></sld>"),
            ("ppt/slides/_rels/slide1.xml.rels","<Relationships><Relationship Id='a' Target='../charts/chart1.xml'/></Relationships>"),
            ("ppt/charts/chart1.xml","""
                <chartSpace><chart><title><t>Totals</t></title><plotArea><barChart><ser>
                <tx><v>Visits</v></tx><cat><strLit><pt idx="0"><v>April</v></pt><pt idx="2"><v>June</v></pt></strLit></cat>
                <val><numLit><pt idx="2"><v>45</v></pt><pt idx="0"><v>32</v></pt></numLit></val>
                </ser></barChart></plotArea></chart></chartSpace>
                """));
        Assert.Equal(BlockKind.Caption,slides.Blocks[0].Kind);
        Assert.True(slides.Blocks[1].IsBarChart);
        Assert.Equal(new DocumentBox(10,20,110,70),slides.Blocks[1].Box);
        Assert.Equal(2,slides.Pages[0].Shapes.Count(s => s.Filled));
        Assert.Equal(slides.Pages[0].Shapes,Text("json",slides.ToJson(true)).Pages[0].Shapes);
        Assert.True(Text("json",slides.ToJson(true)).Blocks[1].IsBarChart);
        Assert.Equal("Totals",slides.Blocks[0].Text);
        Assert.Equal(["June","45"],slides.Blocks[1].Rows[2]);
        Assert.Equal(1,slides.Blocks[1].PageNumber);
    }

    [Fact]
    public void Text_interchange_retains_multiline_equations_code_indentation_and_original_strings()
    {
        var md = Text("md","$$\nx = 2\n+ 3\n$$\n\nAfter");
        Assert.Equal(BlockKind.Formula,md.Blocks[0].Kind);
        Assert.Equal("$$\nx = 2\n+ 3\n$$",md.Blocks[0].Text);
        var html = Text("html","<pre><code>    a &lt; b</code></pre><p><a title=' href=bad' href = '#ok'>Next</a> <del>Old</del></p>");
        Assert.Equal("```\n    a < b\n```",html.Blocks[0].Text);
        Assert.Equal("[Next](#ok) ~~Old~~",html.Blocks[1].Text);
        var doc = Text("json","""
            {"schema_name":"DoclingDocument","texts":[{"label":"text","orig":"Original"}],
            "body":{"children":[{"$ref":"#/texts/0"}]}}
            """);
        Assert.Equal("Original",doc.Blocks[0].Text);
    }

    [Fact]
    public void Html_spans_and_markdown_heading_and_emphasis_markers()
    {
        var table = Text("html","<table><tr><th rowspan='2'>A</th><th colspan='2'>B</th></tr><tr><td>C</td><td>D</td></tr></table>");
        Assert.Equal(["A","B",""],table.Blocks[0].Rows[0]);
        Assert.Equal(["","C","D"],table.Blocks[0].Rows[1]);
        var imported = Text("json",table.ToJson());
        Assert.Equal((0,0,2,1),imported.Blocks[0].CellSpan(1,0));
        Assert.Equal((0,1,1,2),imported.Blocks[0].CellSpan(0,2));
        Assert.Contains("<th rowspan=\"2\">A</th><th colspan=\"2\">B</th>",imported.ToHtml());
        var doc = Text("md","## Heading ##\n\n__bold__ and _italics_ plus snake_case_name\n\nA|B\n:-|-:\nx|y");
        Assert.Equal("Heading",doc.Blocks[0].Text);
        Assert.Contains("<strong>bold</strong> and <em>italics</em> plus snake_case_name",doc.ToHtml());
        Assert.Equal(["x","y"],doc.Blocks[2].Rows[1]);
    }

    [Fact]
    public void Latin_csv_fallback_is_visible_and_does_not_apply_to_binary_or_markdown()
    {
        byte[] bytes = Encoding.Latin1.GetBytes("name,cost\r\nmañana,10\r\n");
        var doc = DocumentConverter.Convert(bytes,"example.csv");
        Assert.Equal("mañana",doc.Blocks[0].Rows[1][0]);
        Assert.Contains("latin1-input",doc.CompatibilityWarnings);
        Assert.Throws<InvalidDataException>(()=>DocumentConverter.Convert(bytes,"invalid.md"));
        Assert.Throws<InvalidDataException>(()=>DocumentConverter.Convert([0,44,255],"invalid.csv"));
        Assert.Throws<InvalidDataException>(()=>DocumentConverter.Convert([255,44,0x81],"invalid.csv"));
    }

    [Fact]
    public void Extended_json_preserves_short_rows_and_merged_continuations()
    {
        var doc = Package("docx",("word/document.xml","""
            <document><body><tbl>
            <tr><tc><tcPr><vMerge val="restart"/></tcPr><p><r><t>Total</t></r></p></tc><tc><p><r><t>5</t></r></p></tc></tr>
            <tr><tc><tcPr><vMerge/></tcPr><p/></tc></tr>
            </tbl></body></document>
            """));
        var copy = Text("json",doc.ToJson(true));
        Assert.Equal("Total",Assert.Single(copy.Blocks[0].Rows[1]));
        Assert.Equal(doc.ToPlainText(),copy.ToPlainText());
        Assert.Equal((0,0,2,1),copy.Blocks[0].CellSpan(1,0));
        Assert.Equal(doc.ToJson(true),copy.ToJson(true));
        var csv = Text("csv","a,b,c\nx\n1,2");
        Assert.Equal(csv.ToPlainText(),Text("json",csv.ToJson(true)).ToPlainText());
        Assert.Throws<InvalidDataException>(()=>Text("json",csv.ToJson(true).Replace("[3,1,2]","[1,1,2]")));
    }

    [Fact]
    public void Slides_in_section_metadata_are_not_new_pages()
    {
        var slides = Package("pptx",("ppt/presentation.xml",
            "<presentation><sldIdLst><sldId/></sldIdLst><extLst><section><sldIdLst><sldId/></sldIdLst></section></extLst></presentation>"),
            ("ppt/slides/slide1.xml","<sld/>"));
        Assert.Single(slides.Pages);
    }

    [Fact]
    public void Text_BOM_and_quoted_delimited_fields()
    {
        byte[] file = [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes("España\r\n\r\n台北")];
        Assert.Equal("España\n\n台北", DocumentConverter.Convert(file, "note.txt").ToPlainText());
        Assert.Equal("2*3*4", Text("txt", "2*3*4").ToPlainText());
        var table = Text("csv", "a,b,c\r\n\"x,y\",\"two\nlines\",\"\"\"ok\"\"\"\r\n");
        Assert.Equal(["x,y", "two\nlines", "\"ok\""], table.Blocks[0].Rows[1]);
        Assert.Equal(["A", "B", ""], Text("tsv", "A\tB\t").Blocks[0].Rows[0]);
        Assert.Throws<InvalidDataException>(() => Text("csv", "a,\"bad"));
    }

    [Fact]
    public void HTML_handles_missing_close_tags_tables_entities_and_unsafe_content()
    {
        var doc = Text("html", "<title>Informe</title><h1>A &amp; B</h1><p>Hello <b>world</b><br>again<script>alert(1)</script><table><tr><th>X<th>Y<tr><td>1<td>2</table>");
        Assert.Equal("Informe", doc.Metadata["title"]);
        Assert.Equal("A & B", doc.Blocks[0].Text);
        Assert.Contains("Hello world\nagain", doc.ToPlainText());
        Assert.DoesNotContain("alert", doc.ToHtml());
        Assert.Equal(["1", "2"], doc.Blocks[^1].Rows[1]);
        var link = Text("html", "<a href='https://example.org'>OK</a> <a href='javascript:alert(1)'>No</a>");
        Assert.Contains("href=\"https://example.org\"", link.ToHtml());
        Assert.DoesNotContain("javascript:", link.ToMarkdown());
    }

    [Fact]
    public void Word_legal_list_numbers_keep_explicitly_continuous_sublevels()
    {
        static string P(int level) => $"<p><pPr><numPr><ilvl val='{level}'/><numId val='1'/></numPr></pPr><r><t>Item</t></r></p>";
        var doc = Package("docx", ("word/document.xml", $"<document><body>{P(0)}{P(1)}{P(0)}{P(1)}</body></document>"),
            ("word/numbering.xml", """
                <numbering><abstractNum abstractNumId="2">
                <lvl ilvl="0"><numFmt val="upperRoman"/></lvl>
                <lvl ilvl="1"><numFmt val="lowerLetter"/><lvlRestart val="0"/><isLgl/><lvlText val="%1.%2)"/></lvl>
                </abstractNum><num numId="1"><abstractNumId val="2"/></num></numbering>
                """));
        Assert.Equal(["I. Item", "  1.1) Item", "II. Item", "  2.2) Item"],doc.Blocks.Select(b => b.Text));
    }

    [Fact]
    public void Word_places_inside_margin_pictures_on_opposite_sides_of_facing_pages()
    {
        const string image = """
            <drawing><anchor behindDoc="1"><positionH relativeFrom="insideMargin"><align>inside</align></positionH>
            <positionV relativeFrom="topMargin"><pctPosVOffset>50000</pctPosVOffset></positionV>
            <extent cx="127000" cy="50800"/><blip embed="a"/></anchor></drawing>
            """;
        var doc = Package("docx", ("word/document.xml",$"""
            <document><body><p><r><t>Left</t>{image}</r></p><p><r><br type="page"/><t>Right</t>{image}</r></p>
            <sectPr><pgSz w="8000" h="10000"/><pgMar left="1000" right="1000" top="400" bottom="400"/></sectPr></body></document>
            """), ("word/_rels/document.xml.rels","<Relationships><Relationship Id='a' Target='media/a.png'/></Relationships>"),
            ("word/media/a.png","base64:iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII="));
        var pictures = doc.Blocks.Where(b=>b.Kind == BlockKind.Picture).ToArray();
        Assert.Equal([new DocumentBox(0,10,10,14),new DocumentBox(390,10,400,14)],pictures.Select(b=>b.Box));
        Assert.All(pictures,b=>Assert.Equal(0,b.Paint?.Order));
    }

    [Fact]
    public void Office_multilevel_numbering_and_spreadsheet_styles()
    {
        static string P(int level) => $"<p><pPr><numPr><ilvl val='{level}'/><numId val='1'/></numPr></pPr><r><t>Item</t></r></p>";
        var doc = Package("docx", ("word/document.xml", $"<document><body>{P(0)}{P(1)}{P(1)}{P(0)}{P(1)}</body></document>"),
            ("word/numbering.xml", """
                <numbering><abstractNum abstractNumId="2">
                <lvl ilvl="0"><numFmt val="upperRoman"/></lvl>
                <lvl ilvl="1"><numFmt val="lowerLetter"/><lvlText val="%1.%2)"/></lvl>
                </abstractNum><num numId="1"><abstractNumId val="2"/><lvlOverride ilvl="0"><startOverride val="4"/></lvlOverride></num></numbering>
                """));
        Assert.Equal(["IV. Item", "  IV.a) Item", "  IV.b) Item", "V. Item", "  V.a) Item"], doc.Blocks.Select(b => b.Text));
        var sheet = Package("xlsx", ("xl/workbook.xml", "<workbook><workbookPr date1904='true'/><sheet name='Dates'/></workbook>"),
            ("xl/styles.xml", "<styleSheet><cellXfs><xf numFmtId='14'/><xf numFmtId='10'/></cellXfs></styleSheet>"),
            ("xl/worksheets/sheet1.xml", "<worksheet><row><c s='0'><v>1</v></c><c s='1'><v>0.25</v></c></row></worksheet>"));
        Assert.Equal(["1904-01-02", "25.00%"], sheet.Blocks[1].Rows[0]);
    }

    [Fact]
    public void XLSX_resolves_relationships_shared_strings_sparse_cells_and_cached_formulas()
    {
        var doc = Package("xlsx",
            ("xl/workbook.xml", "<workbook xmlns:r='r'><sheets><sheet name='Año' r:id='a'/></sheets></workbook>"),
            ("xl/_rels/workbook.xml.rels", "<Relationships><Relationship Id='a' Target='worksheets/sheet2.xml'/></Relationships>"),
            ("xl/sharedStrings.xml", "<sst><si><t>Mes</t></si></sst>"),
            ("xl/worksheets/sheet2.xml", "<worksheet><sheetData><row><c r='A1' t='s'><v>0</v></c><c r='C1'><f>2+2</f><v>4</v></c></row></sheetData></worksheet>"));
        Assert.Equal("Año", doc.Blocks[0].Text);
        Assert.Equal(["Mes", "", "4"], doc.Blocks[1].Rows[0]);
    }

    [Fact]
    public void PPTX_follows_presentation_order_and_labels_slide_titles()
    {
        var doc = Package("pptx",
            ("ppt/presentation.xml", "<presentation xmlns:r='r'><sldIdLst><sldId id='2' r:id='b'/><sldId id='1' r:id='a'/></sldIdLst></presentation>"),
            ("ppt/_rels/presentation.xml.rels", "<Relationships><Relationship Id='a' Target='slides/slide1.xml'/><Relationship Id='b' Target='slides/slide2.xml'/></Relationships>"),
            ("ppt/slides/slide1.xml", "<sld><sp><p><r><t>Final</t></r></p></sp></sld>"),
            ("ppt/slides/slide2.xml", "<sld><sp><ph type='title'/><p><r><t>Inicio</t></r></p></sp></sld>"));
        Assert.Equal("# Inicio\n\nFinal", doc.ToMarkdown());
        Assert.Equal(2, doc.Blocks[1].PageNumber);
    }

    [Fact]
    public void PowerPoint_placeholders_inherit_layout_roles_and_master_geometry_without_prompt_text()
    {
        var doc = Package("pptx",
            ("ppt/presentation.xml","<presentation><sldId/></presentation>"),
            ("ppt/slides/slide1.xml","""
                <sld><sp><ph idx="2"/><p><t>Plan</t></p></sp>
                <sp><ph idx="3"/><xfrm><off x="0" y="12700"/></xfrm><p><t>Next</t></p></sp></sld>
                """),
            ("ppt/slides/_rels/slide1.xml.rels","<Relationships><Relationship Id='a' Target='../slideLayouts/slideLayout2.xml'/></Relationships>"),
            ("ppt/slideLayouts/slideLayout2.xml","""
                <sldLayout><sp><ph idx="2" type="ctrTitle"/><p><t>Placeholder</t></p></sp>
                <sp><ph idx="3" type="body"/><xfrm><off x="12700" y="0"/><ext cx="50800" cy="63500"/></xfrm></sp></sldLayout>
                """),
            ("ppt/slideLayouts/_rels/slideLayout2.xml.rels","<Relationships><Relationship Id='b' Target='../slideMasters/slideMaster1.xml'/></Relationships>"),
            ("ppt/slideMasters/slideMaster1.xml","<sldMaster><sp><ph type='title'/><xfrm><off x='12700' y='25400'/><ext cx='38100' cy='50800'/></xfrm></sp></sldMaster>"));
        Assert.Equal("# Plan\n\nNext",doc.ToMarkdown());
        Assert.Equal(new DocumentBox(1,2,4,6),doc.Blocks[0].Box);
        Assert.Equal(new DocumentBox(0,1,4,6),doc.Blocks[1].Box);
    }

    [Fact]
    public void PowerPoint_pictures_retain_slide_position_and_description()
    {
        var doc = Package("pptx",
            ("ppt/presentation.xml", "<presentation><sldId/></presentation>"),
            ("ppt/slides/slide1.xml", "<sld><pic><cNvPr descr='Photo'/><blip embed='a'/><xfrm><off x='12700' y='25400'/><ext cx='38100' cy='50800'/></xfrm></pic></sld>"),
            ("ppt/slides/_rels/slide1.xml.rels", "<Relationships><Relationship Id='a' Target='../media/img.png'/></Relationships>"),
            ("ppt/media/img.png", "base64:iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII="));
        var picture = Assert.Single(doc.Blocks);
        Assert.Equal(new DocumentBox(1,2,4,6), picture.Box);
        Assert.Equal("Photo", picture.AlternativeText);
    }

    [Fact]
    public void Rich_markdown_keeps_inline_text_lists_quotations_and_footnotes()
    {
        var doc = Text("md", "Heading\n=======\n\n> Quote\n\n- item\n  - child\n\n**bold** and [link](https://example.org)\n\n[^1]: note");
        Assert.Equal(BlockKind.Heading, doc.Blocks[0].Kind);
        Assert.Equal(BlockKind.Quote, doc.Blocks[1].Kind);
        Assert.Equal(BlockKind.Footnote, doc.Blocks[^1].Kind);
        Assert.Contains("<strong>bold</strong>", doc.ToHtml());
        Assert.Contains("href=\"https://example.org\"", doc.ToHtml());
        Assert.Contains("  - child", doc.ToMarkdown());
        Assert.Equal("X,Y\r\n1,2", Text("md", "X | Y\n--- | ---\n1 | 2").Blocks[0].ToCsv());
    }

    [Fact]
    public void Word_uses_style_relationships_numbering_rich_text_and_embedded_images()
    {
        var doc = Package("docx",
            ("word/styles.xml", "<styles><style styleId='Tit'><name val='heading 3'/></style></styles>"),
            ("word/numbering.xml", "<numbering><abstractNum abstractNumId='3'><lvl ilvl='0'><numFmt val='decimal'/></lvl></abstractNum><num numId='7'><abstractNumId val='3'/></num></numbering>"),
            ("word/_rels/document.xml.rels", "<Relationships><Relationship Id='im' Target='media/image.png'/></Relationships>"),
            ("word/media/image.png", "base64:iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII="),
            ("word/document.xml", """
            <w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body>
            <w:p><w:pPr><w:pStyle w:val="Tit"/></w:pPr><w:r><w:t>Informe</w:t></w:r></w:p>
            <w:p><w:pPr><w:numPr><w:numId w:val="7"/></w:numPr></w:pPr><w:r><w:rPr><w:b/></w:rPr><w:t>Uno</w:t></w:r></w:p>
            <w:p><w:r><w:drawing><blip embed="im"/></w:drawing></w:r></w:p></w:body></w:document>
            """));
        Assert.StartsWith("### Informe\n\n1. **Uno**", doc.ToMarkdown());
        Assert.Equal("image/png", Assert.Single(doc.Images).MediaType);
        Assert.Contains("data:image/png;base64,", doc.ToHtml(true));
    }

    [Fact]
    public void Word_inherits_headings_and_preserves_explicit_breaks_merged_and_nested_cells()
    {
        var doc = Package("docx", ("word/styles.xml", "<styles><style styleId='Custom'><basedOn val='Heading2'/></style></styles>"),
            ("word/document.xml", """
                <document><body>
                <p><pPr><pStyle val="Custom"/></pPr><r><t>Title</t></r></p>
                <p><r><t>One</t><br type="page"/><t>Two</t></r></p>
                <tbl><tr><tc><tcPr><gridSpan val="2"/><vMerge val="restart"/></tcPr><p><r><t>A</t></r></p></tc></tr>
                <tr><tc><tcPr><vMerge/></tcPr></tc><tc><p><r><t>B</t></r></p>
                <tbl><tr><tc><p><r><t>C</t></r></p></tc></tr></tbl></tc></tr></tbl>
                </body></document>
                """));
        Assert.Equal(2, doc.Blocks[0].HeadingLevel);
        Assert.Equal(1, doc.Blocks[1].PageNumber);
        Assert.Equal(2, doc.Blocks[2].PageNumber);
        Assert.Equal(["A", ""], doc.Blocks[3].Rows[0]);
        Assert.Equal(["A", "B"], doc.Blocks[3].Rows[1]);
        Assert.Equal("C", doc.Blocks[4].Rows[0][0]);
        Assert.Equal((0,1,1),doc.Blocks[4].ContainingCell);
        Assert.Equal((0,1,1),DocumentConverter.Convert(System.Text.Encoding.UTF8.GetBytes(doc.ToJson(true)),"copy.json").Blocks[4].ContainingCell);
    }

    [Fact]
    public void EPUB_respects_spine_and_OpenDocument_reads_text_sheets_and_slides()
    {
        var book = Package("epub", ("META-INF/container.xml", "<container><rootfile full-path='OPS/main.opf'/></container>"),
            ("OPS/main.opf", "<package><manifest><item id='a' href='a.xhtml'/><item id='b' href='b.xhtml'/></manifest><spine><itemref idref='b'/><itemref idref='a'/></spine></package>"),
            ("OPS/a.xhtml", "<p>Last</p>"), ("OPS/b.xhtml", "<h1>First</h1>"));
        Assert.Equal("# First\n\nLast", book.ToMarkdown());
        Assert.Equal("# First\n\nLast", Package("odt", ("content.xml", "<document><body><h>First</h><p>Last</p></body></document>")).ToMarkdown());
        Assert.Equal(["7", "7"], Package("ods", ("content.xml", "<body><table><table-row><table-cell number-columns-repeated='2'><p>7</p></table-cell></table-row></table></body>")).Blocks[^1].Rows[0]);
        Assert.Equal(1, Package("odp", ("content.xml", "<body><page><p>Slide</p></page></body>")).Blocks[0].PageNumber);
    }

    [Fact]
    public void Rich_text_scientific_and_mail_inputs()
    {
        Assert.Equal("Café\n\nniño", Text("rtf", @"{\rtf1\ansi Caf\'e9\par ni\u241?o}").ToPlainText());
        Assert.Contains("## Datos", Text("tex", @"\begin{document}\section{Datos}hola\end{document}").ToMarkdown());
        Assert.Equal("# One\n\n## Two", Text("adoc", "= One\n\n== Two").ToMarkdown());
        var mail = Text("eml", "Subject: Test\r\nContent-Type: multipart/alternative; boundary=part\r\n\r\n--part\r\nContent-Type: text/plain\r\nContent-Transfer-Encoding: base64\r\n\r\nSG9sYQ==\r\n--part--\r\n");
        Assert.Equal("Test", mail.Metadata["subject"]);
        Assert.Equal("# Test\n\nHola", mail.ToMarkdown());
    }

    [Fact]
    public void Outlook_reads_root_unicode_properties_and_rejects_mini_sector_cycles()
    {
        byte[] file = new byte[512 * 5];
        void Set(int offset, int value) => BitConverter.GetBytes(value).CopyTo(file, offset);
        new byte[] { 208, 207, 17, 224, 161, 177, 26, 225 }.CopyTo(file, 0);
        Set(28, 0x0009fffe); Set(32, 6); Set(44, 1); Set(48, 1); Set(56, 4096); Set(60, 2); Set(64, 1); Set(76, 0);
        Set(512, -3); Set(516, -2); Set(520, -2); Set(524, -2);
        file[1024 + 66] = 5; Set(1024 + 76, 1); Set(1024 + 116, 3); Set(1024 + 120, 128);
        for (int i = 0; i < 2; i++)
        {
            int offset = 1152 + i * 128;
            Encoding.Unicode.GetBytes("__substg1.0_" + (i == 0 ? "0037" : "1000") + "001F").CopyTo(file, offset);
            file[offset + 64] = 42; file[offset + 66] = 2;
            Set(offset + 68, -1); Set(offset + 72, i == 0 ? 2 : -1);
            var value = Encoding.Unicode.GetBytes(i == 0 ? "Reunión" : "Martes");
            Set(offset + 116, i); Set(offset + 120, value.Length);
            Set(1536 + 4 * i, -2);
            value.CopyTo(file, 2048 + i * 64);
        }
        var message = DocumentConverter.Convert(file, "mail.msg");
        Assert.Equal("Reunión", message.Metadata["subject"]);
        Assert.Equal("# Reunión\n\nMartes", message.ToMarkdown());
        Set(1540, 1);
        Assert.Throws<InvalidDataException>(() => DocumentConverter.Convert(file, "cycle.msg"));
    }
}
