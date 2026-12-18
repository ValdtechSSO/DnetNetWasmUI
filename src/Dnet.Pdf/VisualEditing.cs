using Dnet.Docling;

namespace Dnet.Pdf;

/// <summary>One isolated paint operation in unrotated PDF points. Text indicates a Courier line,
/// FillRgb a solid rectangle and both null an image. Refresh the selection after each edit.</summary>
public sealed record PdfVisualItem(int Slot,PdfBox Bounds,string? Text,int? FillRgb);

public sealed partial class PdfDocument
{
    /// <summary>Finds isolated Courier lines, image placements and solid rectangles on the current page.
    /// Content with unsupported operators is left alone. Text bounds approximate a Courier em box.</summary>
    public IReadOnlyList<PdfVisualItem> VisualItems(int index) =>
        VisualStreams(index).Select(pair=>pair.Item).ToArray();

    /// <summary>Moves or resizes one selected object, optionally changing the line of text.
    /// The height determines Courier size and the new text determines width. Shared streams are left intact.</summary>
    public void ChangeVisual(int index,PdfVisualItem selection,PdfBox bounds,string? text=null)
    {
        Writable();
        _=bounds.Array();
        var (item,name)=VisualStreams(index).FirstOrDefault(pair=>pair.Item==selection);
        if (item==null) throw new ArgumentException("Refresh the selected page object.",nameof(selection));
        if (item.Text==null && text!=null) throw new ArgumentException("Expected a text object.");
        string body;
        if (item.Text!=null)
        {
            string value=text ?? item.Text;
            if (value.Length==0 || bounds.Height is <.01 or >4096) throw Invalid();
            body=$"0 g BT {name} {N(bounds.Height)} Tf 0 Tr 100 Tz {N(bounds.X)} {N(bounds.Y+bounds.Height*.2)} Td <{Latin(value)}> Tj ET";
        }
        else if (item.FillRgb is int rgb) body=SolidRect(bounds,rgb);
        else body=$"{N(bounds.Width)} 0 0 {N(bounds.Height)} {N(bounds.X)} {N(bounds.Y)} cm {name} Do";
        var stream=StreamObject(new Dict(),Encoding.ASCII.GetBytes("q\n"+body+"\nQ\n"));
        ArrayEntry(index,"/Contents",commands)[item.Slot]=stream;
    }

    /// <summary>Removes the selected paint operation. Unused resources and prior revisions may remain.
    /// This operation is unsuitable for redaction.</summary>
    public void RemoveVisual(int index,PdfVisualItem selection)
    {
        Writable();
        if (!VisualItems(index).Contains(selection)) throw new ArgumentException("Refresh the selected page object.");
        ArrayEntry(index,"/Contents",commands).RemoveAt(selection.Slot);
    }

    /// <summary>Draws a solid editable rectangle in 0xRRGGBB.</summary>
    public void AddRectangle(int index,PdfBox bounds,int rgb)
    {
        Writable();
        _=bounds.Array();
        Paint(index,SolidRect(bounds,rgb));
    }

    private static string SolidRect(PdfBox box,int rgb)
    {
        if ((uint)rgb>0xffffff) throw new ArgumentOutOfRangeException(nameof(rgb));
        return $"{N((rgb>>16)/255d)} {N((rgb>>8&255)/255d)} {N((rgb&255)/255d)} rg "+
            $"{N(box.X)} {N(box.Y)} {N(box.Width)} {N(box.Height)} re f";
    }

    private List<(PdfVisualItem Item,string Name)> VisualStreams(int index)
    {
        var result=new List<(PdfVisualItem,string)>();
        var page=Dictionary(pages[index]);
        if (page.Get("/Contents") is not object entry) return result;
        var list=Resolve(entry) as List<object> ?? [entry];
        var resources=Resolve(Inherited(page,"/Resources")) as Dict;
        bool ResourceIs(string group,string name,string type)
        {
            if (!name.StartsWith('/') || name.Length>128 ||
                name.AsSpan(1).IndexOfAnyExcept("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789_-." )>=0 ||
                Resolve(resources?.Get(group)) is not Dict names || Resolve(names.Get(name)) is not Dict d) return false;
            return type=="/Image" ? d.Get("/Subtype") is "/Image" :
                d.Get("/BaseFont") is "/Courier" && d.Get("/Encoding") is "/WinAnsiEncoding" &&
                d.Get("/Subtype") is "/Type1" && !d.ContainsKey("/ToUnicode");
        }
        int budget=8*1024*1024;
        static bool Num(string value,out double n) => double.TryParse(value,NumberStyles.AllowLeadingSign |
            NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out n) && Math.Abs(n)<=10000000;
        for (int i=0;i<list.Count;i++)
        {
            var stream=Dictionary(list[i]);
            if (stream.Get("/Filter") is not (null or "/FlateDecode") || stream.ContainsKey("/F") ||
                stream.ContainsKey("/DecodeParms")) continue;
            var syntax=new PdfSyntax(Decode(stream,ref budget)){Editing=true};
            if (syntax.Next()!="q") continue;
            var t=new List<string>();
            while (t.Count<18 && syntax.Next() is {Length:>0} token) t.Add(token);
            if (t is ["0","g","BT",var font,var size,"Tf","0","Tr","100","Tz",var x,var y,"Td",var value,"Tj","ET","Q"] &&
                ResourceIs("/Font",font,"/Courier") && Num(size,out double em) && em is >=.01 and <=4096 &&
                Num(x,out double left) && Num(y,out double baseY) && value.StartsWith('(') && value.Length is >1 and <=32767 &&
                !value.Any(ch=>ch<32 || ch is >=(char)127 and <(char)160))
                result.Add((new(i,new(left,baseY-em*.2,(value.Length-1)*em*.6,em),value[1..],null),font));
            else if (t is [var w,"0","0",var h,var dx,var dy,"cm",var image,"Do","Q"] &&
                ResourceIs("/XObject",image,"/Image") && Num(w,out double width) && width>0 && Num(h,out double height) && height>0 &&
                Num(dx,out double ix) && Num(dy,out double iy))
                result.Add((new(i,new(ix,iy,width,height),null,null),image));
            else if (t is [var red,var green,var blue,"rg",var rx,var ry,var rw,var rh,"re","f","Q"] &&
                Num(red,out double r) && r is >=0 and <=1 && Num(green,out double g) && g is >=0 and <=1 &&
                Num(blue,out double b) && b is >=0 and <=1 && Num(rx,out double px) && Num(ry,out double py) &&
                Num(rw,out double pw) && pw>0 && Num(rh,out double ph) && ph>0)
                result.Add((new(i,new(px,py,pw,ph),null,(int)Math.Round(r*255)*65536+(int)Math.Round(g*255)*256+(int)Math.Round(b*255)),""));
            if (result.Count>4096) throw Invalid();
        }
        return result;
    }
}
