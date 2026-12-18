using System.IO.Compression;
using System.Xml.Linq;
using Dnet.Docling;
using Dnet.Image;

namespace Dnet.Pdf.Rendering;

public sealed partial class PdfPreview
{
    /// <summary>Exports recovered paragraphs, tables and pictures as editable Word content with page breaks.
    /// Review reading order, clipped content and pagination before sharing.</summary>
    public byte[] ExportDocx() => new OfficeExport(model).Build("word");

    /// <summary>Exports one worksheet per page. Recovered cells and text use literal strings, never formulas.</summary>
    public byte[] ExportXlsx() => new OfficeExport(model).Build("xl");

    /// <summary>Exports a slide per page with editable text boxes, native tables and raster pictures.
    /// Uses unrotated page coordinates. The largest page dimensions define the common slide canvas.</summary>
    public byte[] ExportPptx() => new OfficeExport(model).Build("ppt");

    private sealed partial class OfficeExport(DoclingDocument document)
    {
        private const string Base="http://schemas.openxmlformats.org/";
        private const string Types="application/vnd.openxmlformats-officedocument.";
        private static readonly XNamespace C=Base+"package/2006/content-types", Rel=Base+"package/2006/relationships",
            R=Base+"officeDocument/2006/relationships", W=Base+"wordprocessingml/2006/main",
            S=Base+"spreadsheetml/2006/main", A=Base+"drawingml/2006/main", P=Base+"presentationml/2006/main",
            Pic=Base+"drawingml/2006/picture", Wp=Base+"drawingml/2006/wordprocessingDrawing";
        private readonly XElement types=new(C+"Types",
            new XElement(C+"Default",Attr("Extension","rels"),Attr("ContentType","application/vnd.openxmlformats-package.relationships+xml")),
            new XElement(C+"Default",Attr("Extension","png"),Attr("ContentType","image/png")));
        private readonly ILookup<int,DocumentBlock> pages=document.Blocks.ToLookup(b=>b.PageNumber ?? 1);
        private readonly HashSet<int> media=[];
        private ZipArchive zip=null!;
        private int pixels=16000000,items=100000;
        private static XAttribute Attr(XName key,object value)=>new(key,value);
        private static int Emu(double points)=>checked((int)Math.Round(points*12700));
        private static XElement Link(string id,string type,string target)=>new(Rel+"Relationship",
            Attr("Id",id),Attr("Type",R.NamespaceName+"/"+type),Attr("Target",target));
        private static bool Grid(DocumentBlock b)=>b.Kind==BlockKind.Table && b.Rows.Count!=0;
        private static int Size(DocumentBlock b,double scale)=>(int)Math.Round(Math.Clamp(
            b.Words.FirstOrDefault()?.Style?.Size ?? (b.Kind==BlockKind.Heading ? 18 : 12),2,200)*scale);

        private static string Color(DocumentBlock block) =>
            ((block.Words.FirstOrDefault()?.Style?.Rgb ?? 0)&0xffffff).ToString("X6",System.Globalization.CultureInfo.InvariantCulture);

        private static string Typeface(DocumentBlock block)
        {
            string face=block.Words.FirstOrDefault()?.Style?.Font ?? "Arial";
            if (face.Length>7 && face[6]=='+') face=face[7..];
            return face.Length is >0 and <=63 && !face.Any(char.IsControl) ? face : "Arial";
        }

        // PDF extraction can lose cell edges. Keep proportional preferred widths in both editable grids.
        private static int[] Widths(DocumentBlock block,int columns,int available)
        {
            var weights=new int[columns];
            foreach (var row in block.Rows)
                for (int c=0;c<row.Count;c++)
                    weights[c]=Math.Max(weights[c],Math.Clamp(row[c].Length+2,4,50));
            int total=weights.Sum();
            for (int c=0;c<columns;c++)
            {
                int weight=weights[c];
                weights[c]=(int)((long)available*weight/total);
                available-=weights[c];
                total-=weight;
            }
            return weights;
        }

        internal byte[] Build(string folder)
        {
            if (document.Pages.Count is 0 or >1000 || document.Blocks.Count>50000)
                throw new NotSupportedException("Office export exceeds the page or block limit.");
            using var output=new MemoryStream();
            using (zip=new ZipArchive(output,ZipArchiveMode.Create,true))
            {
                string main=folder switch { "xl"=>"workbook","ppt"=>"presentation",_=>"document" };
                Xml("_rels/.rels",new(Rel+"Relationships",Link("rId1","officeDocument",folder+"/"+main+".xml")));
                if (folder=="xl") Workbook();
                else if (folder=="ppt") Presentation();
                else Word();
                Xml("[Content_Types].xml",types);
            }
            return output.ToArray();
        }

        private Stream Entry(string path)
        {
            var entry=zip.CreateEntry(path,CompressionLevel.Fastest);
            entry.LastWriteTime=new DateTimeOffset(2000,1,1,0,0,0,TimeSpan.Zero);
            return entry.Open();
        }

        private void Xml(string path,XElement xml,string? type=null)
        {
            if (type!=null) types.Add(new XElement(C+"Override",Attr("PartName","/"+path),Attr("ContentType",Types+type+"+xml")));
            using var stream=Entry(path);
            xml.Save(stream,SaveOptions.DisableFormatting);
        }

        private void Count(int n=1)
        {
            if (n<0 || n>items) throw new NotSupportedException("Office export exceeds the cell limit.");
            items-=n;
        }

        private (string Id,int Width,int Height) Picture(DocumentBlock block,XElement links,bool slide,int id)
        {
            if (block.ImageIndex is not int index || block.Box is not { } box)
                throw new NotSupportedException("Missing image geometry.");
            string name="media/image"+index+".png";
            if (media.Add(index))
            {
                var (w,h,rgb)=FlowPixels(document.Images[index],ref pixels);
                var rgba=new byte[w*h*4];
                for (int i=0;i<w*h;i++)
                {
                    rgb.AsSpan(i*3,3).CopyTo(rgba.AsSpan(i*4));
                    rgba[i*4+3]=255;
                }
                var png=new ImageDocument(new RgbaImage(rgba,w,h)).Encode(ImageFileFormat.Png);
                using var stream=Entry((slide ? "ppt/" : "word/")+name);
                stream.Write(png);
            }
            string rel="img"+id;
            links.Add(Link(rel,"image",(slide ? "../" : "")+name));
            return (rel,Math.Max(1,Emu(box.Right-box.Left)),Math.Max(1,Emu(box.Bottom-box.Top)));
        }

        private static XElement Fill(XNamespace ns,string rel)=>new(ns+"blipFill",
            new XElement(A+"blip",Attr(R+"embed",rel)),new XElement(A+"stretch",new XElement(A+"fillRect")));
        private static XElement Rect()=>new(A+"prstGeom",Attr("prst","rect"),new XElement(A+"avLst"));
        private static XElement Transform(int x,int y,int w,int h,XNamespace ns)=>new(ns+"xfrm",
            new XElement(A+"off",Attr("x",x),Attr("y",y)),new XElement(A+"ext",Attr("cx",w),Attr("cy",h)));

        // The extractor can emit all pictures before the reading order. Insert them
        // at their vertical position without reordering text columns or table rows.
        private IEnumerable<DocumentBlock> WordBlocks(int page)
        {
            var pictures=pages[page].Where(b=>b.Kind==BlockKind.Picture).OrderBy(b=>b.Box?.Top).ToArray();
            int i=0;
            foreach (var block in pages[page])
            {
                if (block.Kind==BlockKind.Picture) continue;
                while (i<pictures.Length && pictures[i].Box?.Top<=block.Box?.Top) yield return pictures[i++];
                yield return block;
            }
            while (i<pictures.Length) yield return pictures[i++];
        }

        private void Word()
        {
            var body=new XElement(W+"body");
            var links=new XElement(Rel+"Relationships");
            int id=0;
            foreach (var page in document.Pages)
            {
                foreach (var block in WordBlocks(page.Number))
                {
                    XElement Paragraph(string text)=>new(W+"p",new XElement(W+"r",
                        new XElement(W+"rPr",new XElement(W+"rFonts",Attr(W+"ascii",Typeface(block)),Attr(W+"hAnsi",Typeface(block))),
                            block.Kind==BlockKind.Heading ? new XElement(W+"b") : null,
                            new XElement(W+"color",Attr(W+"val",Color(block))),
                            new XElement(W+"sz",Attr(W+"val",Size(block,2)))),
                        text.ReplaceLineEndings("\n").Split('\n').Select((line,i)=>new object?[]{
                            i==0 ? null : new XElement(W+"br"),new XElement(W+"t",Attr(XNamespace.Xml+"space","preserve"),line)})));
                    if (Grid(block))
                    {
                        int columns=block.Rows.Max(r=>r.Count);
                        Count(checked(columns*block.Rows.Count));
                        int available=(int)Math.Clamp((page.Width-36)*20,720,30960);
                        int twips=block.Box is { } box ? (int)Math.Clamp((box.Right-box.Left)*20,720,available) : available;
                        var widths=Widths(block,columns,twips);
                        var table=new XElement(W+"tbl",new XElement(W+"tblPr",
                            new XElement(W+"tblW",Attr(W+"w",twips),Attr(W+"type","dxa")),
                            new XElement(W+"tblLayout",Attr(W+"type","fixed"))),
                            new XElement(W+"tblGrid",widths.Select(w=>new XElement(W+"gridCol",Attr(W+"w",w)))));
                        foreach (var row in block.Rows)
                            table.Add(new XElement(W+"tr",widths.Select((w,c)=>new XElement(W+"tc",
                                new XElement(W+"tcPr",new XElement(W+"tcW",Attr(W+"w",w),Attr(W+"type","dxa"))),
                                Paragraph(c<row.Count ? row[c] : "")))));
                        body.Add(table);
                    }
                    else if (block.Kind==BlockKind.Picture)
                    {
                        var (rel,w,h)=Picture(block,links,false,++id);
                        var picture=new XElement(Pic+"pic",new XElement(Pic+"nvPicPr",
                            new XElement(Pic+"cNvPr",Attr("id",id),Attr("name",rel)),new XElement(Pic+"cNvPicPr")),
                            Fill(Pic,rel),new XElement(Pic+"spPr",Transform(0,0,w,h,A),Rect()));
                        var inline=new XElement(Wp+"inline",new XElement(Wp+"extent",Attr("cx",w),Attr("cy",h)),
                            new XElement(Wp+"docPr",Attr("id",id),Attr("name",rel)),new XElement(A+"graphic",
                                new XElement(A+"graphicData",Attr("uri",Pic.NamespaceName),picture)));
                        body.Add(new XElement(W+"p",new XElement(W+"r",new XElement(W+"drawing",inline))));
                    }
                    else if (block.Text.Length!=0) body.Add(Paragraph(block.Text));
                }
                var section=new XElement(W+"sectPr",new XElement(W+"pgSz",
                    Attr(W+"w",(int)Math.Clamp(page.Width*20,1440,31680)),Attr(W+"h",(int)Math.Clamp(page.Height*20,1440,31680)),
                    Attr(W+"orient",page.Width>page.Height ? "landscape" : "portrait")),
                    new XElement(W+"pgMar",new[]{"top","bottom","left","right","header","footer","gutter"}
                        .Select(k=>Attr(W+k,k=="gutter" ? 0 : 360))));
                body.Add(page.Number==document.Pages.Count ? section : new XElement(W+"p",new XElement(W+"pPr",section)));
            }
            Xml("word/document.xml",new(W+"document",Attr(XNamespace.Xmlns+"w",W.NamespaceName),body),"wordprocessingml.document.main");
            if (links.HasElements) Xml("word/_rels/document.xml.rels",links);
        }

        private void Workbook()
        {
            var sheets=new XElement(S+"sheets");
            var links=new XElement(Rel+"Relationships");
            foreach (var page in document.Pages)
            {
                var rows=new XElement(S+"sheetData");
                int number=0;
                var widths=new List<int>();
                void Row(IReadOnlyList<string> values,DocumentBlock block)
                {
                    if (values.Count>16384) throw new NotSupportedException("Too many spreadsheet columns.");
                    Count(values.Count);
                    var row=new XElement(S+"row",Attr("r",++number),Attr("customHeight",1),
                        Attr("ht",Math.Clamp(Size(block,1.3),15,400)));
                    int column=0;
                    foreach (string value in values)
                    {
                        if (value.Length>32767) throw new NotSupportedException("Cell longer than 32767 characters.");
                        string key="";
                        for (int i=++column;i>0;i=(i-1)/26) key=(char)('A'+(i-1)%26)+key;
                        if (widths.Count<column) widths.Add(0);
                        widths[column-1]=Math.Max(widths[column-1],Math.Clamp(value.Length+3,6,80));
                        row.Add(new XElement(S+"c",Attr("r",key+number),Attr("t","inlineStr"),
                            new XElement(S+"is",new XElement(S+"t",Attr(XNamespace.Xml+"space","preserve"),value))));
                    }
                    rows.Add(row);
                }
                foreach (var block in pages[page.Number])
                {
                    if (Grid(block)) foreach (var row in block.Rows) Row(row,block);
                    else if (block.Kind!=BlockKind.Picture && block.Text.Length!=0) Row([block.Text],block);
                }
                string id="rId"+page.Number,path="worksheets/sheet"+page.Number+".xml";
                sheets.Add(new XElement(S+"sheet",Attr("name","Page "+page.Number),Attr("sheetId",page.Number),Attr(R+"id",id)));
                links.Add(Link(id,"worksheet",path));
                var cols=widths.Count==0 ? null : new XElement(S+"cols",widths.Select((width,i)=>
                    new XElement(S+"col",Attr("min",i+1),Attr("max",i+1),Attr("width",width),Attr("customWidth",1))));
                Xml("xl/"+path,new(S+"worksheet",cols,rows,new XElement(S+"pageSetup",
                    Attr("orientation",page.Width>page.Height ? "landscape" : "portrait"))),"spreadsheetml.worksheet");
            }
            Xml("xl/workbook.xml",new(S+"workbook",sheets),"spreadsheetml.sheet.main");
            Xml("xl/_rels/workbook.xml.rels",links);
        }
    }
}
