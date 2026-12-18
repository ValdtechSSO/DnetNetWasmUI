using System.IO.Compression;

namespace Dnet.Pdf;

public sealed partial class PdfDocument
{
    private Reference? courier;
    private readonly Dictionary<int,string> pageFonts = [];
    private readonly Dictionary<int,List<object>> commands = [];
    private readonly Dictionary<int,List<object>> annotations = [];

    private Reference Font() => courier ??= Add(new Dict {
        ["/Type"]="/Font", ["/Subtype"]="/Type1", ["/BaseFont"]="/Courier", ["/Encoding"]="/WinAnsiEncoding" });

    private string Resource(int index,string category,Reference reference)
    {
        var page = Edit(pages[index]);
        var resources = Inherited(page,"/Resources") is object originalResources ? Copy(Dictionary(originalResources)) : new Dict();
        var set = resources.Get(category) is object collection ? Copy(Dictionary(collection)) : new Dict();
        string key = "/Dn"+I(reference.Id);
        while (set.ContainsKey(key)) key += "x";
        set.Add(key,reference);
        resources[category] = set;
        page["/Resources"] = resources;
        return key;
    }

    private List<object> ArrayEntry(int index,string name,Dictionary<int,List<object>> cache)
    {
        var id = pages[index];
        if (cache.TryGetValue(id.Id,out var own)) return own;
        var page = Edit(id);
        object? originalEntry = page.Get(name);
        own = Resolve(originalEntry) switch
        {
            null or "null" => [],
            List<object> items => [..items],
            Dict when name == "/Contents" && originalEntry is Reference => [originalEntry],
            _ => throw Invalid()
        };
        page[name] = own;
        cache[id.Id] = own;
        return own;
    }

    private void Paint(int index,string operators)
    {
        var list = ArrayEntry(index,"/Contents",commands);
        if (list.Count > 0 && !isolated.Contains(pages[index].Id))
        {
            list.Insert(0,StreamObject(new Dict(),"q\n"u8.ToArray()));
            list.Add(StreamObject(new Dict(),"\nQ\n"u8.ToArray()));
        }
        isolated.Add(pages[index].Id);
        list.Add(StreamObject(new Dict(),Encoding.ASCII.GetBytes("q\n"+operators+"\nQ\n")));
    }
    private readonly HashSet<int> isolated = [];

    internal static string Latin(string text)
    {
        if (text.Length > 32766 || text.Any(c => c < 32 || c is >= (char)127 and < (char)160 || c > 255))
            throw new ArgumentException("Expected printable Latin-1 text.",nameof(text));
        return Convert.ToHexString(Encoding.Latin1.GetBytes(text));
    }

    /// <summary>Appends selectable Courier text on a baseline in unrotated PDF coordinates. Supports printable Latin-1.</summary>
    public void AddText(int index,string text,double x,double baseline,double fontSize = 12) =>
        Draw(index,text,x,baseline,fontSize,false,100);

    internal void Draw(int index,string text,double x,double baseline,double fontSize,bool invisible,double widthPercent)
    {
        Writable();
        if (!(fontSize >= .01 && fontSize <= 4096)) throw new ArgumentOutOfRangeException(nameof(fontSize));
        string hex = Latin(text);
        int id = pages[index].Id;
        if (!pageFonts.TryGetValue(id,out var name)) pageFonts[id] = name = Resource(index,"/Font",Font());
        Paint(index,$"0 g BT {name} {N(fontSize)} Tf {(invisible ? "3" : "0")} Tr {N(widthPercent)} Tz {N(x)} {N(baseline)} Td <{hex}> Tj ET");
    }

    /// <summary>Embeds tightly packed top-down RGB8 rows. Image bytes are compressed before returning.</summary>
    public void AddImage(int index,PdfBox box,int width,int height,ReadOnlySpan<byte> rgb) =>
        AddDeviceImage(index,box,width,height,rgb,false);

    internal void AddDeviceImage(int index,PdfBox box,int width,int height,ReadOnlySpan<byte> samples,bool cmyk,string? figureId=null)
    {
        Writable();
        _ = pages[index];
        _ = box.Array();
        if (width <= 0 || height <= 0 || (long)width*height > 16777216 || samples.Length != width*height*(cmyk ? 4 : 3))
            throw new ArgumentException("Invalid image samples.");
        using var buffer = new MemoryStream();
        using (var z = new ZLibStream(buffer,CompressionLevel.Fastest,true)) z.Write(samples);
        var image = StreamObject(new Dict { ["/Type"]="/XObject", ["/Subtype"]="/Image", ["/Width"]=I(width),
            ["/Height"]=I(height), ["/ColorSpace"]=cmyk ? "/DeviceCMYK" : "/DeviceRGB", ["/BitsPerComponent"]="8", ["/Filter"]="/FlateDecode" },
            buffer.GetBuffer().AsMemory(0,(int)buffer.Length));
        string name = Resource(index,"/XObject",image);
        string draw=$"{N(box.Width)} 0 0 {N(box.Height)} {N(box.X)} {N(box.Y)} cm {name} Do";
        Paint(index,figureId==null ? draw : $"/Figure << /MCID {figureId} >> BDC\n{draw}\nEMC");
    }

    /// <summary>Replaces all page drawing commands with a new blank canvas. Annotations and other resources remain.</summary>
    public void ClearPageContent(int index)
    {
        var page = Edit(pages[index]);
        page.Remove("/Contents");
        commands.Remove(pages[index].Id);
        isolated.Remove(pages[index].Id);
    }

    private Dict Appearance(PdfBox box,string drawing,bool translucent = false)
    {
        var resources = new Dict();
        if (translucent) resources["/ExtGState"] = new Dict { ["/Fade"]=new Dict { ["/ca"]="0.35" } };
        var form = StreamObject(new Dict { ["/Type"]="/XObject", ["/Subtype"]="/Form",
            ["/BBox"]=new PdfBox(0,0,box.Width,box.Height).Array(), ["/Resources"]=resources },
            Encoding.ASCII.GetBytes(drawing+" 0 0 "+N(box.Width)+" "+N(box.Height)+" re f"));
        return new Dict { ["/N"]=form };
    }

    /// <summary>Adds a standard text note with an optional author.</summary>
    public void AddNote(int index,PdfBox box,string message,string author = "") =>
        ArrayEntry(index,"/Annots",annotations).Add(Add(new Dict { ["/Type"]="/Annot", ["/Subtype"]="/Text",
            ["/Rect"]=box.Array(), ["/Contents"]=Text(message), ["/T"]=Text(author), ["/P"]=pages[index], ["/F"]="4",
            ["/AP"]=Appearance(box,"1 0.72 0.1 rg") }));

    /// <summary>Adds a yellow highlight spanning the supplied rectangle.</summary>
    public void Highlight(int index,PdfBox box)
    {
        var b = box.Array();
        ArrayEntry(index,"/Annots",annotations).Add(Add(new Dict { ["/Type"]="/Annot", ["/Subtype"]="/Highlight",
            ["/Rect"]=b, ["/C"]=new List<object>{"1","1","0"}, ["/F"]="4", ["/P"]=pages[index],
            ["/AP"]=Appearance(box,"/Fade gs 1 1 0 rg",true),
            ["/QuadPoints"]=new List<object>{b[0],b[3],b[2],b[3],b[0],b[1],b[2],b[1]} }));
    }

    /// <summary>Returns the annotation count, including widgets.</summary>
    public int AnnotationCount(int index) =>
        (Resolve(Dictionary(pages[index]).Get("/Annots")) as List<object>)?.Count ?? 0;

    /// <summary>Removes a non-widget annotation. This does not erase historical data.</summary>
    public void RemoveAnnotation(int index,int position)
    {
        Writable();
        var list = ArrayEntry(index,"/Annots",annotations);
        if (Dictionary(list[position]).Get("/Subtype") is "/Widget") throw new NotSupportedException("Form widget.");
        if (list[position] is Reference target && list.Any(a=>Equals(Dictionary(a).Get("/IRT"),target)))
            throw new InvalidOperationException("Remove replies before removing their parent.");
        list.RemoveAt(position);
    }

    /// <summary>Creates a top-level single-line AcroForm field with a printable Latin-1 value.</summary>
    public void AddTextField(int index,string name,PdfBox box,string value = "")
    {
        string encoded = Latin(value);
        var (form,field) = NewField(index,name,box,"/Tx");
        field["/V"] = "("+value;
        var appearance = StreamObject(new Dict { ["/Type"]="/XObject", ["/Subtype"]="/Form",
            ["/BBox"]=new PdfBox(0,0,box.Width,box.Height).Array(), ["/Resources"]=form["/DR"] },
            Encoding.ASCII.GetBytes($"BT /DnField 12 Tf 2 4 Td <{encoded}> Tj ET"));
        field["/AP"] = new Dict { ["/N"]=appearance };
    }

    /// <summary>Adds a checkbox with Off and Yes states and explicit vector appearances.</summary>
    public void AddCheckBox(int index,string name,PdfBox box,bool selected = false)
    {
        var (_,field) = NewField(index,name,box,"/Btn");
        string state = selected ? "/Yes" : "/Off";
        field["/AS"] = field["/V"] = state;
        Reference Mark(bool on) => StreamObject(new Dict { ["/Type"]="/XObject", ["/Subtype"]="/Form",
            ["/BBox"]=new PdfBox(0,0,20,20).Array(), ["/Resources"]=new Dict() },
            Encoding.ASCII.GetBytes("0 G 1 w 1 1 18 18 re S"+(on ? " 2 w 4 10 m 8 5 l 16 15 l S" : "")));
        field["/AP"] = new Dict { ["/N"]=new Dict { ["/Off"]=Mark(false), ["/Yes"]=Mark(true) } };
    }

    /// <summary>Adds a noneditable drop-down with distinct printable Latin-1 labels.</summary>
    public void AddChoiceField(int index,string name,PdfBox box,IReadOnlyList<string> options,int selected = 0)
    {
        if (options.Count is < 1 or > 4096 || (uint)selected>=options.Count ||
            options.Distinct(StringComparer.Ordinal).Count()!=options.Count) throw new ArgumentException("Invalid choices.");
        int budget = 1048576;
        foreach (var item in options)
        {
            if (string.IsNullOrEmpty(item) || (budget-=item.Length)<0) throw new ArgumentException("Invalid option.");
            _ = Latin(item);
        }
        var (form,field) = NewField(index,name,box,"/Ch");
        field["/Ff"] = "131072";
        field["/Opt"] = options.Select(s=>(object)("("+s)).ToList();
        field["/V"] = "("+options[selected];
        field["/AP"] = new Dict { ["/N"]=StreamObject(new Dict { ["/Type"]="/XObject", ["/Subtype"]="/Form",
            ["/BBox"]=new PdfBox(0,0,box.Width,box.Height).Array(), ["/Resources"]=form["/DR"] },
            Encoding.ASCII.GetBytes($"BT /DnField 12 Tf 2 4 Td <{Latin(options[selected])}> Tj ET")) };
    }

    private (Dict Form,Dict Field) NewField(int index,string name,PdfBox box,string type)
    {
        Writable();
        _ = pages[index];
        if (string.IsNullOrWhiteSpace(name) || name.Contains('.')) throw new ArgumentException("Invalid field name.",nameof(name));
        _ = Latin(name);
        var rect = box.Array();
        if (catalog.Get("/AcroForm") == null)
        {
            Edit(root)["/AcroForm"] = Add(new Dict { ["/Fields"]=new List<object>(), ["/DA"]="(/DnField 12 Tf 0 g",
                ["/DR"]=new Dict { ["/Font"]=new Dict { ["/DnField"]=Font() } } });
        }
        if (catalog.Get("/AcroForm") is not Reference r || Edit(r) is not Dict form ||
            form.ContainsKey("/XFA") || form.Get("/Fields") is not List<object> fields ||
            Resolve(Dictionary(Dictionary(form.Get("/DR")).Get("/Font")).Get("/DnField")) is not Dict font ||
            font.Get("/BaseFont") is not "/Courier")
            throw new NotSupportedException("Only forms created with Dnet.Pdf can be extended.");
        if (fields.Any(f=>Dictionary(f).Get("/T") as string == "("+name)) throw new ArgumentException("Duplicate field name.",nameof(name));
        var field = new Dict { ["/Type"]="/Annot", ["/Subtype"]="/Widget", ["/FT"]=type,
            ["/T"]="("+name, ["/F"]="4", ["/Rect"]=rect, ["/P"]=pages[index] };
        var annotationsOnPage = ArrayEntry(index,"/Annots",annotations);
        var reference = Add(field);
        fields.Add(reference);
        annotationsOnPage.Add(reference);
        return (form,field);
    }

    /// <summary>Fills supported unsigned fields by appending an incremental revision to a fresh copy. Previous values remain.</summary>
    public byte[] FillFields(IReadOnlyDictionary<string,string> values) =>
        Dnet.Docling.DocumentConverter.WritePdfFields(Save(),values,MaxBytes);
}
