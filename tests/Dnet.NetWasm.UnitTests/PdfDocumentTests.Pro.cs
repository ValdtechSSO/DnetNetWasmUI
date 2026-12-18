using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using Dnet.Docling;
using Dnet.Pdf;
using Dnet.Pdf.Rendering;

namespace Dnet.NetWasm.UnitTests;

public sealed partial class PdfDocumentTests
{
    [Fact]
    public void Visual_edits_identify_duplicate_lines_and_reject_stale_selections()
    {
        var doc=Sample();
        doc.AddText(0,"Informe 123",20,130);
        var lines=doc.VisualItems(0);
        Assert.Equal(2,lines.Count);
        doc.ChangeVisual(0,lines[1],new(30,60,90,15),"Nuevo");
        Assert.Throws<ArgumentException>(()=>doc.RemoveVisual(0,lines[1]));
        var saved=PdfDocument.Open(doc.Save()).VisualItems(0);
        Assert.Equal(lines[0],saved[0]);
        Assert.Equal("Nuevo",saved[1].Text);
        Assert.Equal(new PdfBox(30,60,45,15),saved[1].Bounds);
        Assert.Contains("Nuevo",Text(doc.Save()));
    }

    [Fact]
    public void Visual_image_and_rectangle_edits_are_local_to_the_selected_page()
    {
        var doc=Sample();
        doc.AddImage(0,new(12,30,40,40),1,1,[60,90,120]);
        doc.AddRectangle(0,new(25,70,20,20),0x298574);
        doc.DuplicatePage(0);
        doc=PdfDocument.Open(doc.Save());
        var original=doc.VisualItems(0);
        Assert.Equal(3,original.Count);
        Assert.Equal(0x298574,original[2].FillRgb);
        doc.RotatePage(1,90);
        doc.ChangeVisual(1,original[1],new(25,70,20,20));
        doc.RemoveVisual(1,original[2]);
        var copy=PdfDocument.Open(doc.Save());
        Assert.Equal(original,copy.VisualItems(0));
        Assert.Equal(2,copy.VisualItems(1).Count);
        Assert.Equal(original[2].Bounds,copy.VisualItems(1)[1].Bounds);
        Assert.Equal(90,copy.Page(1).Rotation);
    }

    [Fact]
    public void Declarative_sections_repeat_with_page_numbers_and_preserve_breaks()
    {
        int calls=0;
        var doc=PdfDocument.Compose([Face("Regular"),Face("Bold")],body=>body
            .Component(section=>section.Heading("Informe",font:1).Text("Enero"))
            .ForEach(new[]{"Uno","Dos"},(p,name)=>{ calls++;p.Row([name,"Total"],[2,1]); })
            .PageBreak().PageBreak().Image(new(1,1,[1,2,3],12))
            .Table(new([["Item","Total"],["Manzanas","42"]])),
            new(350,300,30){Footer=new("{page}/{pages}")});
        Assert.Equal(2,calls);
        Assert.Equal(2,doc.PageCount);
        Assert.Contains("Uno",Text(doc.Extract(0).Save()));
        Assert.Contains("Dos",Text(doc.Extract(0).Save()));
        Assert.Contains(Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes("2/2")),Encoding.Latin1.GetString(doc.Save()));
        Assert.Contains("Manzanas",Text(doc.Extract(1).Save()));
        Assert.Contains(new PdfPreview(doc.Save()).LayoutBlocks,b=>b.Kind==BlockKind.Picture);
    }

    [Fact]
    public void Html_maps_local_faces_and_applies_cascade_and_flex_widths()
    {
        var doc=PdfDocument.FromHtml("""
            <!DOCTYPE html><html><head><style>
            @font-face { font-family: Local; src: url('local.ttf') format('truetype'); }
            #title {font-size: 15pt} .head {font-size: 8pt}
            p {font-size: 10px} .head {font-family: Local; color: #ff0000}
            .apart {display:flex}
            </style></head>
            <body><p class=head id=title style="font-size:24px">Título</p>
            <div class=apart><div style="flex:3">Izquierda</div><div>Derecha</div></div>
            <script>if (a < 0) alert('hidden')</script><div style="display:none">hidden</div>
            <p style="page-break-before:always">Fin &amp; final<br>Otra</p></body></html>
            """,[Face("Regular"),Face("Bold")],new(400,300,20),new Dictionary<string,int>{{"local.ttf",1}});
        Assert.Equal(2,doc.PageCount);
        var pdf=doc.Save();
        var words=new PdfPreview(pdf).LayoutBlocks.SelectMany(b=>b.Words).ToArray();
        var title=Assert.Single(words,w=>w.Text=="Título");
        Assert.Equal(18,title.Style!.Size,1);
        Assert.Contains("Bold",title.Style.Font);
        Assert.True(title.Style.Rgb>0x800000);
        Assert.InRange(Assert.Single(words,w=>w.Text=="Derecha").Box.Left,291,295);
        Assert.DoesNotContain("hidden",Text(pdf));
        Assert.Contains("Fin & final",Text(doc.Extract(1).Save()));
    }

    [Fact]
    public void Html_spans_and_repeated_headers_flow_onto_multiple_pages()
    {
        string rows=string.Concat(Enumerable.Range(1,14).Select(i=>$"<tr><td>R{i:D2}</td><td>{i}</td></tr>"));
        var doc=PdfDocument.FromHtml("<table><thead><tr><th colspan='2'>Header</th></tr></thead>"+
            "<tbody><tr><td rowspan=2>Grupo</td><td>A</td></tr><tr><td>B</td></tr>"+rows+"</tbody></table>",
            [Face("Regular")],new(200,150,12));
        Assert.True(doc.PageCount>1);
        for (int i=0;i<doc.PageCount;i++) Assert.Contains("Header",Text(doc.Extract(i).Save()));
        Assert.Contains("R14",Text(doc.Extract(doc.PageCount-1).Save()));
    }

    [Fact]
    public void Html_resources_are_local_and_invalid_nesting_is_refused()
    {
        var font=Face("Regular");
        Assert.Throws<NotSupportedException>(()=>PdfDocument.FromHtml("<img src='https://invalid.example/1'>",[font]));
        Assert.Throws<InvalidDataException>(()=>PdfDocument.FromHtml("<div><p>Unbalanced</div>",[font]));
        Assert.Throws<InvalidDataException>(()=>PdfDocument.FromHtml(new string(' ',1)+string.Concat(Enumerable.Repeat("<div>",80)),[font]));
        var doc=PdfDocument.FromHtml("<img src=logo>",[font],images:new Dictionary<string,PdfFlowImage>{{"logo",new(1,1,[1,2,3],25)}});
        Assert.Single(new PdfPreview(doc.Save()).LayoutBlocks,b=>b.Kind==BlockKind.Picture);
    }

    [Theory]
    [InlineData("docx","word/document.xml","tbl")]
    [InlineData("xlsx","xl/worksheets/sheet1.xml","sheetData")]
    [InlineData("pptx","ppt/slides/slide1.xml","tbl")]
    public void Office_packages_preserve_editable_grids_and_literal_text(string format,string part,string element)
    {
        var doc=Sample();
        for (int i=0;i<3;i++)
        {
            doc.AddText(0,"Row"+i,20,100-20*i);
            doc.AddText(0,i==0 ? "Total" : "42",180,100-20*i);
        }
        doc.AddText(1,"=1+2",20,50);
        var preview=new PdfPreview(doc.Save());
        var bytes=format switch { "docx"=>preview.ExportDocx(),"xlsx"=>preview.ExportXlsx(),_=>preview.ExportPptx() };
        using var archive=new ZipArchive(new MemoryStream(bytes));
        using var stream=archive.GetEntry(part)!.Open();
        var xml=XElement.Load(stream);
        Assert.Contains(xml.Descendants(),x=>x.Name.LocalName==element);
        Assert.Contains("42",xml.Value);
        Assert.DoesNotContain(xml.Descendants(),x=>x.Name.LocalName=="f");
        var recovered=DocumentConverter.Convert(bytes,"report."+format).ToPlainText();
        Assert.Contains("42",recovered);
        Assert.Contains("=1+2",recovered);
    }
}
