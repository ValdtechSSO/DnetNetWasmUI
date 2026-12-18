using System.Xml.Linq;
using Dnet.Docling;

namespace Dnet.Pdf.Rendering;

public sealed partial class PdfPreview
{
    private sealed partial class OfficeExport
    {
        private static XElement Tree()=>new(P+"spTree",
            new XElement(P+"nvGrpSpPr",new XElement(P+"cNvPr",Attr("id",1),Attr("name","Page")),
                new XElement(P+"cNvGrpSpPr"),new XElement(P+"nvPr")),new XElement(P+"grpSpPr"));

        private void Presentation()
        {
            var ids=new XElement(P+"sldIdLst");
            var links=new XElement(Rel+"Relationships",Link("master","slideMaster","slideMasters/slideMaster1.xml"));
            double width=document.Pages.Max(p=>p.Width),height=document.Pages.Max(p=>p.Height);
            double scale=Math.Min(1,4032/Math.Max(width,height));
            foreach (var page in document.Pages)
            {
                string key="slide"+page.Number;
                ids.Add(new XElement(P+"sldId",Attr("id",255+page.Number),Attr(R+"id",key)));
                links.Add(Link(key,"slide","slides/"+key+".xml"));
                var slideLinks=new XElement(Rel+"Relationships",Link("layout","slideLayout","../slideLayouts/slideLayout1.xml"));
                var tree=Tree();
                int id=1;
                double fallback=12;
                foreach (var b in pages[page.Number])
                {
                    if (b.Kind!=BlockKind.Picture && !Grid(b) && string.IsNullOrWhiteSpace(b.Text)) continue;
                    id++;
                    var box=b.Box ?? new DocumentBox(12,fallback,width-12,fallback+16);
                    fallback=box.Bottom+4;
                    int x=Emu(box.Left*scale),y=Emu(box.Top*scale),w=Math.Max(1,Emu((box.Right-box.Left)*scale)),
                        h=Math.Max(1,Emu((box.Bottom-box.Top)*scale));
                    XElement Nv(string kind)=>new(P+("nv"+kind+"Pr"),new XElement(P+"cNvPr",
                        Attr("id",id),Attr("name",kind+" "+id)),new XElement(P+("cNv"+kind+"Pr")),new XElement(P+"nvPr"));
                    XElement Text(XNamespace ns,string text)=>new(ns+"txBody",new XElement(A+"bodyPr",Attr("wrap","none"),
                        Attr("lIns",0),Attr("rIns",0),Attr("tIns",0),Attr("bIns",0),new XElement(A+"normAutofit")),
                        new XElement(A+"lstStyle"),text.ReplaceLineEndings("\n").Split('\n').Select(line=>new XElement(A+"p",
                            new XElement(A+"r",new XElement(A+"rPr",Attr("sz",Math.Max(100,Size(b,100*scale))),
                                Attr("b",b.Kind==BlockKind.Heading ? 1 : 0),
                                new XElement(A+"solidFill",new XElement(A+"srgbClr",Attr("val",Color(b)))),
                                new XElement(A+"latin",Attr("typeface",Typeface(b)))),new XElement(A+"t",line)))));
                    if (Grid(b))
                    {
                        int columns=b.Rows.Max(r=>r.Count);
                        Count(checked(b.Rows.Count*columns));
                        var table=new XElement(A+"tbl",new XElement(A+"tblPr"),new XElement(A+"tblGrid",
                            Widths(b,columns,w).Select(width=>new XElement(A+"gridCol",Attr("w",width)))));
                        foreach (var row in b.Rows)
                            table.Add(new XElement(A+"tr",Attr("h",h/b.Rows.Count),Enumerable.Range(0,columns)
                                .Select(c=>new XElement(A+"tc",Text(A,c<row.Count ? row[c] : ""),new XElement(A+"tcPr")))));
                        tree.Add(new XElement(P+"graphicFrame",Nv("GraphicFrame"),Transform(x,y,w,h,P),
                            new XElement(A+"graphic",new XElement(A+"graphicData",Attr("uri",Base+"drawingml/2006/table"),table))));
                    }
                    else if (b.Kind==BlockKind.Picture)
                    {
                        var (rel,_,_)=Picture(b,slideLinks,true,id);
                        tree.Add(new XElement(P+"pic",Nv("Pic"),Fill(P,rel),
                            new XElement(P+"spPr",Transform(x,y,w,h,A),Rect())));
                    }
                    else tree.Add(new XElement(P+"sp",Nv("Sp"),new XElement(P+"spPr",Transform(x,y,w,h,A),
                        Rect(),new XElement(A+"noFill"),new XElement(A+"ln",new XElement(A+"noFill"))),Text(P,b.Text)));
                }
                Xml("ppt/slides/"+key+".xml",new(P+"sld",new XElement(P+"cSld",tree)),"presentationml.slide");
                Xml("ppt/slides/_rels/"+key+".xml.rels",slideLinks);
            }
            Xml("ppt/presentation.xml",new(P+"presentation",
                new XElement(P+"sldMasterIdLst",new XElement(P+"sldMasterId",Attr("id",2147483648u),Attr(R+"id","master"))),
                ids,new XElement(P+"sldSz",Attr("cx",Math.Max(914400,Emu(width*scale))),Attr("cy",Math.Max(914400,Emu(height*scale)))),
                new XElement(P+"notesSz",Attr("cx",6858000),Attr("cy",9144000))),"presentationml.presentation.main");
            Xml("ppt/_rels/presentation.xml.rels",links);
            Master();
        }

        private void Master()
        {
            string[] colors=["dk1","lt1","dk2","lt2","accent1","accent2","accent3","accent4","accent5","accent6","hlink","folHlink"];
            string[] rgb=["000000","FFFFFF","242930","EEEEEE","236A64","305490","CF622A","806EB0","C08219","507030","0045BA","63288B"];
            Xml("ppt/slideMasters/slideMaster1.xml",new(P+"sldMaster",new XElement(P+"cSld",Tree()),
                new XElement(P+"clrMap",Attr("bg1","lt1"),Attr("tx1","dk1"),Attr("bg2","lt2"),Attr("tx2","dk2"),
                    colors.Skip(4).Select(k=>Attr(k,k))),
                new XElement(P+"sldLayoutIdLst",new XElement(P+"sldLayoutId",Attr("id",2147483649u),Attr(R+"id","layout")))),
                "presentationml.slideMaster");
            Xml("ppt/slideMasters/_rels/slideMaster1.xml.rels",new(Rel+"Relationships",
                Link("layout","slideLayout","../slideLayouts/slideLayout1.xml"),Link("theme","theme","../theme/theme1.xml")));
            Xml("ppt/slideLayouts/slideLayout1.xml",new(P+"sldLayout",Attr("type","blank"),
                new XElement(P+"cSld",Attr("name","Blank"),Tree())),"presentationml.slideLayout");
            Xml("ppt/slideLayouts/_rels/slideLayout1.xml.rels",new(Rel+"Relationships",
                Link("master","slideMaster","../slideMasters/slideMaster1.xml")));
            XElement Fonts(string type)=>new(A+type,new XElement(A+"latin",Attr("typeface","Arial")),
                new XElement(A+"ea",Attr("typeface","")),new XElement(A+"cs",Attr("typeface","")));
            XElement Paint()=>new(A+"solidFill",new XElement(A+"schemeClr",Attr("val","phClr")));
            Xml("ppt/theme/theme1.xml",new(A+"theme",Attr("name","Document"),new XElement(A+"themeElements",
                new XElement(A+"clrScheme",Attr("name","Document"),colors.Select((key,i)=>
                    new XElement(A+key,new XElement(A+"srgbClr",Attr("val",rgb[i]))))),
                new XElement(A+"fontScheme",Attr("name","Document"),Fonts("majorFont"),Fonts("minorFont")),
                new XElement(A+"fmtScheme",Attr("name","Document"),
                    new XElement(A+"fillStyleLst",Paint(),Paint(),Paint()),
                    new XElement(A+"lnStyleLst",Enumerable.Range(1,3).Select(i=>new XElement(A+"ln",Attr("w",12700*i),Paint()))),
                    new XElement(A+"effectStyleLst",Enumerable.Range(1,3).Select(_=>new XElement(A+"effectStyle",new XElement(A+"effectLst")))),
                    new XElement(A+"bgFillStyleLst",Paint(),Paint(),Paint())))),"theme");
        }
    }
}
