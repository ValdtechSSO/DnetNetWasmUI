using Dnet.Docling;

namespace Dnet.Pdf;

/// <summary>A zero-based source page fitted into a rectangle on a sheet. The origin is at bottom left.</summary>
public readonly record struct PdfArtworkPlacement(int Page,PdfBox Area);

/// <summary>One output sheet in points. Placements paint in list order.</summary>
public sealed record PdfArtworkSheet(double Width,double Height,IReadOnlyList<PdfArtworkPlacement> Placements);

public sealed partial class PdfDocument
{
    /// <summary>Builds independent pages from native artwork, preserving source paint operators, fonts,
    /// color resources and page geometry. Optionally paints normal annotation appearances,
    /// generating missing AcroForm widget appearances where supported.
    /// Use trusted files. Discards interactivity and structure. Does not redact or sanitize content.</summary>
    public PdfDocument RebuildArtwork(IReadOnlyList<int>? indices=null,bool includeAppearances=true,
        CancellationToken cancellation=default)
        => BuildArtwork(indices,includeAppearances ? AppearanceMode.Screen : AppearanceMode.None,cancellation);

    /// <summary>Copies page artwork for display, keeping passive markup for the viewer to render
    /// at its current rotation and zoom. Widget appearances become static. Omits action triggers,
    /// navigation and form interaction. Use only with trusted files. This is not a sanitizer.</summary>
    public PdfDocument CopyForViewing(IReadOnlyList<int>? indices=null,CancellationToken cancellation=default)
        => BuildArtwork(indices,AppearanceMode.Viewer,cancellation);

    private enum AppearanceMode { None,Screen,Print,Viewer }

    internal PdfDocument PrintArtwork(int[] indices,CancellationToken cancellation)
        => BuildArtwork(indices,AppearanceMode.Print,cancellation);

    private PdfDocument BuildArtwork(IReadOnlyList<int>? indices,AppearanceMode mode,CancellationToken cancellation)
    {
        Writable();
        cancellation.ThrowIfCancellationRequested();
        if (indices is { Count:0 or >MaxPages }) throw new ArgumentOutOfRangeException(nameof(indices));
        var selection=indices?.ToArray() ?? Enumerable.Range(0,PageCount).ToArray();
        if (selection.Any(i=>(uint)i>=PageCount)) throw new ArgumentOutOfRangeException(nameof(indices));
        var result=new PdfDocument();
        var source=mode==AppearanceMode.None ? this : PrepareWidgets(selection,mode,null,false,cancellation);
        result.Import(source,selection,mode,cancellation);
        int budget=64*1024*1024;
        for (int i=0;i<result.PageCount;i++)
        {
            cancellation.ThrowIfCancellationRequested();
            // Keep page streams intact when there is no appearance to isolate. In particular,
            // operators in the original content array remain addressable by the text editor.
            var page=result.Dictionary(result.pages[i]);
            if (page.Remove("/DnMarkup",out var markup))
            {
                var annotations=new List<object>();
                foreach (Dict note in (List<object>)markup)
                {
                    note["/P"]=result.pages[i];
                    annotations.Add(result.Add(note));
                }
                page["/Annots"]=annotations;
            }
            if (page.ContainsKey("/DnAppearances"))
                result.WrapArtwork(i,ref budget);
        }
        return result;
    }

    /// <summary>Imposes source artwork on new sheets without rasterization. Fits the rotated crop
    /// proportionally and centers it. Repeated placements share a Form XObject.</summary>
    public PdfDocument ComposeSheets(IReadOnlyList<PdfArtworkSheet> sheets,bool includeAppearances=true,
        CancellationToken cancellation=default)
    {
        cancellation.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(sheets);
        if (sheets.Count is <1 or >MaxPages) throw new ArgumentOutOfRangeException(nameof(sheets));
        var selected=new Dictionary<int,int>();
        int count=0;
        foreach (var sheet in sheets)
        {
            if (sheet?.Placements==null || sheet.Placements.Count>16384-count)
                throw new ArgumentException("Invalid placement list.",nameof(sheets));
            _=new PdfBox(0,0,sheet.Width,sheet.Height).Array();
            foreach (var placement in sheet.Placements)
            {
                _=placement.Area.Array();
                selected.TryAdd(placement.Page,selected.Count);
                count++;
            }
        }
        if (count==0) throw new ArgumentException("Expected at least one source page.",nameof(sheets));
        var result=RebuildArtwork(selected.Keys.ToArray(),includeAppearances,cancellation);
        var forms=new (PdfPageInfo Page,Reference Form)[result.PageCount];
        int budget=32*1024*1024;
        for (int i=0;i<forms.Length;i++)
        {
            cancellation.ThrowIfCancellationRequested();
            var page=result.Dictionary(result.pages[i]);
            var geometry=result.Page(i);
            forms[i]=(geometry,result.ArtworkForm(page,geometry.CropBox,true,ref budget));
        }
        result.pages.Clear();
        foreach (var sheet in sheets)
        {
            cancellation.ThrowIfCancellationRequested();
            result.AddPage(sheet.Width,sheet.Height);
            var objects=new Dict();
            var content=new StringBuilder();
            foreach (var placement in sheet.Placements)
            {
                var (page,form)=forms[selected[placement.Page]];
                string name="/Art"+I(form.Id);
                objects[name]=form;
                var (x,y,w,h)=page.CropBox;
                var (a,b,c,d,tx,ty)=page.Rotation switch
                {
                    0=>(1,0,0,1,-x,-y),
                    90=>(0,-1,1,0,-y,x+w),
                    180=>(-1,0,0,-1,x+w,y+h),
                    270=>(0,1,-1,0,y+h,-x),
                    _=>throw Invalid()
                };
                if (page.Rotation is 90 or 270) (w,h)=(h,w);
                var r=placement.Area;
                double scale=Math.Min(r.Width/w,r.Height/h);
                double e=r.X+(r.Width-w*scale)/2+scale*tx,f=r.Y+(r.Height-h*scale)/2+scale*ty;
                content.Append($"q {N(a*scale)} {N(b*scale)} {N(c*scale)} {N(d*scale)} {N(e)} {N(f)} cm {name} Do Q\n");
            }
            var output=result.Edit(result.pages[^1]);
            output["/Resources"]=new Dict{["/XObject"]=objects};
            output["/Contents"]=result.StreamObject(new Dict(),Encoding.ASCII.GetBytes(content.ToString()));
        }
        return result;
    }

    private Dict ArtworkPage(Dict page,AppearanceMode mode)
    {
        var kept=new Dict{["/Type"]="/Page"};
        foreach (string key in new[]{"/Contents","/Resources","/MediaBox","/CropBox","/Rotate","/UserUnit",
            "/ArtBox","/TrimBox","/BleedBox","/Group"})
            if (page.Get(key) is object item) kept[key]=item;
        if (mode==AppearanceMode.None || Resolve(page.Get("/Annots")) is not List<object> annotationsOnPage) return kept;
        var marks=new List<object>();
        var markup=new List<object>();
        if (annotationsOnPage.Count>4096) throw Invalid();
        foreach (var item in annotationsOnPage)
        {
            var annotation=Dictionary(item);
            if (!int.TryParse(Resolve(annotation.Get("/F")) as string ?? "0",NumberStyles.Integer,
                CultureInfo.InvariantCulture,out int flags)) throw Invalid();
            if (mode==AppearanceMode.Viewer && Resolve(annotation.Get("/Subtype")) is
                "/Text" or "/FreeText" or "/Line" or "/Square" or "/Circle" or "/Polygon" or "/PolyLine" or
                "/Highlight" or "/Underline" or "/Squiggly" or "/StrikeOut" or "/Stamp" or "/Caret" or "/Ink")
            {
                // Keep presentation properties only. A source page, reply or popup reference can
                // pull in unrelated pages and actions even when the selection has just one page.
                var note=new Dict{["/Type"]="/Annot"};
                foreach (var (key,value) in annotation)
                    if (key is "/Subtype" or "/Rect" or "/Contents" or "/F" or "/AP" or "/AS" or "/Border" or
                        "/C" or "/OC" or "/CA" or "/ca" or "/BM" or "/Name" or "/DA" or "/Q" or "/DS" or
                        "/CL" or "/IT" or "/BE" or "/RD" or "/BS" or "/LE" or "/L" or "/IC" or "/LL" or
                        "/LLE" or "/Cap" or "/LLO" or "/CP" or "/CO" or "/Vertices" or "/QuadPoints" or
                        "/Sy" or "/InkList" or "/Rotate" or "/T" or "/Subj" or "/M")
                        note[key]=value;
                markup.Add(note);
                continue;
            }
            if ((flags&3)!=0 || (mode==AppearanceMode.Print ? (flags&4)==0 : (flags&32)!=0)) continue;
            if (Resolve(annotation.Get("/AP")) is not Dict ap) continue;
            object? normal=ap.Get("/N");
            if (Resolve(normal) is Dict states && states.Offset==0 && !data.ContainsKey(states))
                normal=Resolve(annotation.Get("/AS")) is string state ? states.Get(state) : null;
            if (normal is not Reference id || Resolve(normal) is not Dict appearance) continue;
            if (appearance.Get("/Subtype") is not "/Form" || (flags&(8|16))!=0)
                throw new NotSupportedException("Unsupported annotation appearance or view-dependent flags.");
            var mark=new Dict{["/Rect"]=annotation.Get("/Rect") ?? throw Invalid(),["/Form"]=id};
            if (annotation.Get("/OC") is object visibility) mark["/OC"]=visibility;
            marks.Add(mark);
        }
        if (markup.Count!=0) kept["/DnMarkup"]=markup;
        if (marks.Count!=0) kept["/DnAppearances"]=marks;
        return kept;
    }

    private Reference ArtworkForm(Dict page,PdfBox bounds,bool group,ref int budget)
    {
        var form=new Dict{["/Type"]="/XObject",["/Subtype"]="/Form",["/BBox"]=bounds.Array(),
            ["/Resources"]=page.Get("/Resources") ?? new Dict()};
        if (group && page.Get("/Group") is object entry) form["/Group"]=entry;
        var contents=Resolve(page.Get("/Contents"));
        if (contents is List<object> { Count:1 } single) contents=Resolve(single[0]);
        if (contents is Dict stream)
        {
            if (stream.ContainsKey("/F")) throw new NotSupportedException("External page stream.");
            foreach (string key in new[]{"/Filter","/DecodeParms"})
                if (stream.Get(key) is object value) form[key]=value;
            // Import already copied this stream into the new graph. Reuse its owned storage.
            var bytes=Bytes(stream);
            form["/Length"]=I(bytes.Length);
            data.Add(form,bytes);
            return Add(form);
        }
        if (contents is null or "null") return StreamObject(form,ReadOnlyMemory<byte>.Empty);
        if (contents is not List<object> parts || parts.Count>16384) throw Invalid();
        using var buffer=new MemoryStream();
        Func<object?,object?> resolve=Resolve;
        foreach (object part in parts)
        {
            var segment=Dictionary(part);
            if (segment.ContainsKey("/F")) throw new NotSupportedException("External page stream.");
            buffer.Write(PdfReader.DecodeStream(segment,ref budget,resolve,Bytes(segment)).Span);
        }
        // A token may straddle a stream boundary. No separators may be inserted.
        return StreamObject(form,buffer.GetBuffer().AsMemory(0,(int)buffer.Length));
    }

    private void WrapArtwork(int index,ref int budget)
    {
        var page=Edit(pages[index]);
        var form=ArtworkForm(page,Page(index).MediaBox,false,ref budget);
        var resources=new Dict{["/Art"]=form};
        var paint=new StringBuilder("q /Art Do Q\n");
        var properties=new Dict();
        if (page.Remove("/DnAppearances",out var saved))
        {
            foreach (Dict mark in (List<object>)saved)
            {
                var target=Box(mark["/Rect"]);
                var appearance=Dictionary(mark["/Form"]);
                var (x,y,w,h)=Box(appearance.Get("/BBox") ?? throw Invalid());
                double a=1,b=0,c=0,d=1,e=0,f=0;
                if (appearance.ContainsKey("/Matrix"))
                {
                    if (Resolve(appearance.Get("/Matrix")) is not List<object> { Count:6 } matrix) throw Invalid();
                    double At(int i) => double.TryParse(Resolve(matrix[i]) as string,NumberStyles.Float,
                        CultureInfo.InvariantCulture,out double n) && double.IsFinite(n) ? n : throw Invalid();
                    (a,b,c,d,e,f)=(At(0),At(1),At(2),At(3),At(4),At(5));
                }
                double left=a*x+c*y+e+Math.Min(0,a*w)+Math.Min(0,c*h);
                double bottom=b*x+d*y+f+Math.Min(0,b*w)+Math.Min(0,d*h);
                double sx=target.Width/(Math.Abs(a*w)+Math.Abs(c*h));
                double sy=target.Height/(Math.Abs(b*w)+Math.Abs(d*h));
                string name="/Ap"+I(resources.Count);
                resources[name]=mark["/Form"];
                bool layer=mark.TryGetValue("/OC",out object? oc);
                if (layer)
                {
                    properties[name]=oc!;
                    paint.Append($"/OC {name} BDC\n");
                }
                paint.Append($"q {N(sx)} 0 0 {N(sy)} {N(target.X-left*sx)} {N(target.Y-bottom*sy)} cm {name} Do Q\n");
                if (layer) paint.Append("EMC\n");
            }
        }
        var entries=new Dict{["/XObject"]=resources};
        if (properties.Count>0) entries["/Properties"]=properties;
        page["/Resources"]=entries;
        page["/Contents"]=StreamObject(new Dict(),Encoding.ASCII.GetBytes(paint.ToString()));
    }
}
