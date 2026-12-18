using Dnet.Docling;

namespace Dnet.Pdf;

public sealed partial class PdfDocument
{
    /// <summary>Returns an independent interactive AcroForm with normal appearances for page widgets.
    /// Existing usable appearances are preserved unless regenerate is set. Supply an embeddable
    /// TrueType font for Unicode. Does not execute scripts, change field values or preserve signatures.</summary>
    public PdfDocument WithFormAppearances(byte[]? trueType=null,bool regenerate=false,
        CancellationToken cancellation=default)
        => RepairForm(trueType,regenerate,false,cancellation);

    /// <summary>Regenerates interactive field appearances using selectable text as a clipping path.
    /// This avoids separate form and page font smoothing in PDFium. Viewer edits can replace the
    /// generated appearance. Regeneration can replace custom artwork and formatted labels.
    /// Supply a licensed embeddable TrueType face so every renderer has the required outlines.</summary>
    public PdfDocument WithClippedFormText(byte[] trueType,CancellationToken cancellation=default)
    {
        ArgumentNullException.ThrowIfNull(trueType);
        return RepairForm(trueType,true,true,cancellation);
    }

    private PdfDocument RepairForm(byte[]? trueType,bool regenerate,bool clipText,CancellationToken cancellation)
    {
        Writable();
        cancellation.ThrowIfCancellationRequested();
        if (Resolve(catalog.Get("/AcroForm")) is not Dict form || form.ContainsKey("/XFA"))
            throw new NotSupportedException("Expected an AcroForm without XFA.");
        var copy=PrepareWidgets(Enumerable.Range(0,PageCount).ToArray(),null,trueType,regenerate,cancellation,clipText);
        return Open(copy.Save());
    }

    private bool UsableAppearance(object? value) => Resolve(value) is Dict stream &&
        (stream.Offset!=0 || data.ContainsKey(stream)) && stream.Get("/Subtype") is "/Form" &&
        stream.ContainsKey("/BBox") && Bytes(stream).Length>0;

    private bool HasNormalAppearance(Dict widget)
    {
        if (Resolve(widget.Get("/AP")) is not Dict ap || Resolve(ap.Get("/N")) is not Dict normal) return false;
        if (normal.Offset==0 && !data.ContainsKey(normal))
        {
            if (Resolve(widget.Get("/AS")) is not string state || !UsableAppearance(normal.Get(state))) return false;
            // Keep the installed artwork, but supply the other state so the button can toggle.
            if (normal.ContainsKey("/Off") || widget.Get("/FT") is "/Btn")
                return UsableAppearance(normal.Get("/Off")) && normal.Any(k=>k.Key!="/Off" && UsableAppearance(k.Value));
            return true;
        }
        return UsableAppearance(normal);
    }

    // Only take a private snapshot when a selected page needs repair. Do not let an unsupported
    // field on an unrelated page block printing, extraction or imposition of the selected pages.
    private PdfDocument PrepareWidgets(int[] selection,AppearanceMode? mode,byte[]? trueType,bool regenerate,
        CancellationToken cancellation,bool clipText=false)
    {
        IEnumerable<(int Page,int At)> Missing()
        {
            int budget=65536;
            foreach (int i in selection.Distinct())
            {
                cancellation.ThrowIfCancellationRequested();
                if (Resolve(Dictionary(pages[i]).Get("/Annots")) is not List<object> list) continue;
                if (list.Count>4096 || (budget-=list.Count)<0) throw Invalid();
                for (int j=0;j<list.Count;j++)
                {
                    var widget=Dictionary(list[j]);
                    if (Resolve(widget.Get("/Subtype")) is not "/Widget") continue;
                    if (mode!=null)
                    {
                        if (!int.TryParse(Resolve(widget.Get("/F")) as string ?? "0",NumberStyles.Integer,
                            CultureInfo.InvariantCulture,out int flags)) throw Invalid();
                        if ((flags&3)!=0 || (mode==AppearanceMode.Print ? (flags&4)==0 : (flags&32)!=0)) continue;
                    }
                    if (regenerate || !HasNormalAppearance(widget)) yield return (i,j);
                }
            }
        }

        WidgetWriter? writer=null;
        foreach (var (page,index) in Missing())
        {
            cancellation.ThrowIfCancellationRequested();
            writer ??= new(Open(Save()),trueType,clipText);
            writer.Repair(page,index,regenerate);
        }
        if (writer==null && mode!=null) return this;
        var copy=writer?.Finish() ?? Open(Save());
        if (mode==null) copy.Dictionary(copy.catalog.Get("/AcroForm")).Remove("/NeedAppearances");
        return copy;
    }

    private sealed class WidgetWriter(PdfDocument doc,byte[]? trueType,bool clipText)
    {
        private readonly Dict form=doc.Resolve(doc.catalog.Get("/AcroForm")) as Dict ?? new();
        private readonly Dictionary<string,(Reference Id,PdfFont Metrics)> standard=new();
        private readonly EmbeddedFace? face=trueType==null ? null : new EmbeddedFace(trueType);
        private Reference? embedded;
        private int budget=1_000_000;
        private int remaining=8192;

        internal PdfDocument Finish()
        {
            if (embedded is Reference id)
            {
                _=face!.Encode(" ");
                face.Finish(doc,doc.Dictionary(id));
            }
            return doc;
        }

        private object? Get(Dict? dict,string key) => doc.Resolve(dict?.Get(key));
        private string Label(object? value)
        {
            if (value==null || value is "null") return "";
            if (value is not string { Length:<=8195 } s || (budget-=s.Length+1)<0) throw Invalid();
            return PdfReader.FieldText(s) ?? throw Invalid();
        }

        private static int Number(object? value,int fallback=0) => value==null ? fallback :
            int.TryParse(value as string,NumberStyles.Integer,CultureInfo.InvariantCulture,out int n) ? n : throw Invalid();

        internal void Repair(int page,int at,bool regenerate,string? formatted=null)
        {
            if (--remaining<0) throw Invalid();
            var items=(List<object>)Get(doc.Dictionary(doc.pages[page]),"/Annots")!;
            var widget=doc.Dictionary(items[at]);
            var chain=new List<Dict>();
            for (Dict? node=widget;node!=null;node=Get(node,"/Parent") as Dict)
            {
                if (chain.Count>=32 || chain.Contains(node)) throw Invalid();
                chain.Add(node);
            }
            object? Field(string key)
            {
                foreach (var node in chain) if (Get(node,key) is { } item) return item;
                return null;
            }

            var type=Field("/FT") as string;
            if (type=="/Sig") return;
            if (type is not ("/Tx" or "/Btn" or "/Ch"))
                throw new NotSupportedException("Unsupported widget field type.");
            int flags=Number(Field("/Ff"));
            // Never copy password or file-picker data into a readable content stream.
            bool privateValue=chain.Any(d=>(Number(Get(d,"/Ff"))&(8192|1048576))!=0);
            var value=privateValue ? null : Field("/V") ?? Field("/DV");
            var ap=Get(widget,"/AP") is Dict existing ? Copy(existing) : new Dict();
            var box=doc.Box(widget.Get("/Rect") ?? throw Invalid());
            var mk=Get(widget,"/MK") as Dict;
            int angle=(Number(Get(mk,"/R"))%360+360)%360;
            double w=box.Width,h=box.Height;
            if (angle is 90 or 270) (w,h)=(h,w);
            string matrix=angle switch
            {
                0=>"",90=>$"0 1 -1 0 {N(h)} 0 cm\n",180=>$"-1 0 0 -1 {N(w)} {N(h)} cm\n",
                270=>$"0 -1 1 0 0 {N(w)} cm\n",_=>throw Invalid()
            };
            var resources=new Dict();
            var paint=new StringBuilder("q\n").Append(matrix);
            bool radio=type=="/Btn" && (flags&(32768|65536))==32768;
            double pen=Frame(paint,w,h,mk,widget,radio);
            Reference SaveMark(string ops) => doc.StreamObject(new Dict {
                ["/Type"]="/XObject",["/Subtype"]="/Form",["/BBox"]=new PdfBox(0,0,box.Width,box.Height).Array(),
                ["/Resources"]=resources },Encoding.ASCII.GetBytes(ops+"\nQ"));

            if (type=="/Btn" && (flags&65536)==0)
            {
                var states=Get(ap,"/N") is Dict normal && normal.Offset==0 && !doc.data.ContainsKey(normal)
                    ? Copy(normal) : new Dict();
                string? current=Get(widget,"/AS") as string;
                string selected=value as string ?? current ?? "/Off";
                if (selected.Length<2 || !selected.StartsWith('/')) throw Invalid();
                string? on=selected!="/Off" && states.ContainsKey(selected) ? selected :
                    states.Keys.FirstOrDefault(k=>k!="/Off") ?? (current=="/Off" ? null : current);
                if (radio && on==null)
                {
                    if (Field("/Kids") is not List<object> kids || kids.Count>4096 || (budget-=kids.Count)<0) throw Invalid();
                    int index=kids.FindIndex(item=>doc.Resolve(item)==widget);
                    if (index<0) throw Invalid();
                    on="/"+I(index);
                    if (Field("/Opt") is List<object> options && index<options.Count &&
                        !int.TryParse(selected.AsSpan(1),out _))
                        on="/"+Label(doc.Resolve(options[index]));
                    else if (current!="/Off" && selected!="/Off" && !int.TryParse(selected.AsSpan(1),out _))
                        throw new NotSupportedException("Radio button needs an export state or an option mapping.");
                }
                on ??=selected=="/Off" ? "/Yes" : selected;
                if (!on.StartsWith('/') || on.Length<2 || on=="/Off") throw Invalid();
                bool Usable(string key) => !regenerate && doc.UsableAppearance(states.Get(key));
                if (!Usable("/Off")) states["/Off"]=SaveMark(paint.ToString());
                if (!Usable(on)) states[on]=SaveMark(paint.Append(CheckMark(w,h,radio)).ToString());
                widget["/AS"]=selected==on ? on : "/Off";
                ap["/N"]=states;
            }
            else
            {
                var style=PdfReader.WidgetStyle(Label(Field("/DA") ?? Get(form,"/DA")));
                string font=StandardName(style.Font,Field("/DR") as Dict ?? Get(form,"/DR") as Dict);
                int align=type=="/Btn" ? 1 : Number(Field("/Q") ?? Get(form,"/Q"));
                double pad=Math.Min(Math.Min(w,h)/4,Math.Max(2,pen));
                double width=w-2*pad,height=h-2*pad;
                paint.Append($"/Tx BMC q 1 0 0 1 {N(pad)} {N(pad)} cm 0 0 {N(width)} {N(height)} re W n\n");
                if (type=="/Ch" && Field("/Opt") is List<object> choices)
                    Choices(paint,resources,choices,value,Field("/I") as List<object>,Number(Field("/TI")),
                        (flags&131072)!=0,font,style.Size,style.Ink,align,width,height);
                else
                {
                    string text=type=="/Tx" && !privateValue && formatted!=null ? formatted : Label(type=="/Btn" ? Get(mk,"/CA") : value);
                    bool multiline=type=="/Tx" && (flags&4096)!=0;
                    int cells=type=="/Tx" && !multiline && (flags&16777216)!=0 ? Number(Field("/MaxLen")) : 0;
                    if (cells is <0 or >4096) throw Invalid();
                    Draw(paint,resources,text,font,style.Size,style.Ink,align,width,height,multiline,cells);
                }
                ap["/N"]=SaveMark(paint.Append("Q EMC").ToString());
            }
            widget["/AP"]=ap;
        }

        private double Frame(StringBuilder ops,double w,double h,Dict? mk,Dict widget,bool radio)
        {
            var bs=Get(widget,"/BS") as Dict;
            var border=Get(widget,"/Border") as List<object>;
            var weight=Get(bs,"/W") ?? (border is { Count:>=3 } ? doc.Resolve(border[2]) : null);
            int? edge=PdfReader.AnnotationColor(Get(mk,"/BC"));
            double pen=double.TryParse(weight as string ?? (edge==null ? "0" : "1"),NumberStyles.Float,
                CultureInfo.InvariantCulture,out double size) && double.IsFinite(size) ? Math.Clamp(size,0,Math.Min(w,h)/2) : throw Invalid();
            if (PdfReader.AnnotationColor(Get(mk,"/BG")) is int fill)
            {
                ops.Append($"{Rgb(fill)} rg ");
                if (radio) ops.Append(Circle(w,h,Math.Min(w,h)/2)).Append(" f\n");
                else ops.Append($"0 0 {N(w)} {N(h)} re f\n");
            }
            if (pen==0) return 0;
            string d=N(pen/2);
            ops.Append($"{Rgb(edge ?? 0)} RG {N(pen)} w ");
            if (radio) ops.Append(Circle(w,h,(Math.Min(w,h)-pen)/2)).Append(" S\n");
            else if (Get(bs,"/S") is "/U") ops.Append($"0 {d} m {N(w)} {d} l S\n");
            else ops.Append($"{d} {d} {N(w-pen)} {N(h-pen)} re S\n");
            return pen;
        }

        private static string Rgb(int rgb) => $"{N((rgb>>16&255)/255d)} {N((rgb>>8&255)/255d)} {N((rgb&255)/255d)}";

        private static string CheckMark(double w,double h,bool radio)
        {
            if (!radio)
                return $"0 G {N(.1*Math.Min(w,h))} w {N(.15*w)} {N(.5*h)} m {N(.4*w)} {N(.22*h)} l {N(.85*w)} {N(.8*h)} l S";
            return "0 g "+Circle(w,h,.28*Math.Min(w,h))+" f";
        }

        private static string Circle(double w,double h,double radius)
        {
            double x=w/2,y=h/2,k=.55228475*radius;
            return $"{N(x+radius)} {N(y)} m {N(x+radius)} {N(y+k)} {N(x+k)} {N(y+radius)} {N(x)} {N(y+radius)} c "+
                $"{N(x-k)} {N(y+radius)} {N(x-radius)} {N(y+k)} {N(x-radius)} {N(y)} c "+
                $"{N(x-radius)} {N(y-k)} {N(x-k)} {N(y-radius)} {N(x)} {N(y-radius)} c "+
                $"{N(x+k)} {N(y-radius)} {N(x+radius)} {N(y-k)} {N(x+radius)} {N(y)} c h";
        }

        private string StandardName(string key,Dict? dr)
        {
            var fonts=Get(dr,"/Font") as Dict;
            var resource=Get(fonts,key) as Dict;
            string name=Get(resource,"/BaseFont") as string ?? key;
            return name switch
            {
                "/Cour"=>"/Courier", "/TiRo"=>"/Times-Roman", "/Helv"=>"/Helvetica",
                "/Helvetica" or "/Helvetica-Bold" or "/Helvetica-Oblique" or "/Helvetica-BoldOblique" or
                "/Courier" or "/Courier-Bold" or "/Courier-Oblique" or "/Courier-BoldOblique" or
                "/Times-Roman" or "/Times-Bold" or "/Times-Italic" or "/Times-BoldItalic"=>name,
                _=>"/Helvetica"
            };
        }

        private void Choices(StringBuilder ops,Dict resources,List<object> choices,object? value,List<object>? indices,
            int first,bool combo,string font,double size,int ink,int align,double width,double height)
        {
            if (choices.Count>4096 || first<0 || indices?.Count>4096 || value is List<object> {Count:>4096}) throw Invalid();
            var selected=new HashSet<int>();
            if (indices!=null) foreach (object id in indices) selected.Add(Number(doc.Resolve(id)));
            var values=new HashSet<string>(StringComparer.Ordinal);
            if (value is List<object> items) foreach (var item in items) values.Add(Label(doc.Resolve(item)));
            else if (value!=null) values.Add(Label(value));
            double row=1.2*(size==0 ? 12 : size);
            double y=height;
            for (int i=combo ? 0 : first;i<choices.Count && y>0;i++)
            {
                object? option=doc.Resolve(choices[i]);
                string export,display;
                if (option is List<object> { Count:2 } pair)
                    (export,display)=(Label(doc.Resolve(pair[0])),Label(doc.Resolve(pair[1])));
                else export=display=Label(option);
                bool highlight=selected.Count!=0 ? selected.Contains(i) : values.Contains(export);
                if (combo)
                {
                    if (!highlight) continue;
                    Draw(ops,resources,display,font,size,ink,align,width,height,false,0);
                    return;
                }
                y-=row;
                ops.Append($"q 1 0 0 1 0 {N(y)} cm\n");
                if (highlight) ops.Append($"0.705882 0.835294 0.996078 rg 0 0 {N(width)} {N(row)} re f\n");
                Draw(ops,resources,display,font,size==0 ? 12 : size,ink,align,width,row,false,0);
                ops.Append("Q\n");
            }
            if (combo) Draw(ops,resources,Label(value),font,size,ink,align,width,height,false,0);
        }

        private static int ByteCode(int code)
        {
            if (code is >=32 and <=126 or >=160 and <=255) return code;
            const string special="€\0‚ƒ„…†‡ˆ‰Š‹Œ\0Ž\0\0‘’“”•–—˜™š›œ\0žŸ";
            int at=code is >0 and <=65535 ? special.IndexOf((char)code) : -1;
            return at>=0 ? 128+at : throw new NotSupportedException("Supply an embeddable TrueType face for this field value.");
        }

        private void Draw(StringBuilder ops,Dict resources,string value,string font,double size,int ink,int align,
            double width,double height,bool multiline,int cells)
        {
            if (value.Length==0) return;
            if (!standard.TryGetValue(font,out var entry))
            {
                var definition=new Dict { ["/Type"]="/Font",["/Subtype"]="/Type1",["/BaseFont"]=font,["/Encoding"]="/WinAnsiEncoding" };
                entry=(face==null ? doc.Add(definition) : embedded ??=doc.Add(new Dict()),
                    new PdfFont(definition,null,doc.Resolve,null,new PdfCMap.Cache()));
                standard.Add(font,entry);
            }
            resources["/Font"]=new Dict{["/DnWidget"]=entry.Id};
            value=value.Replace('\t',' ').ReplaceLineEndings("\n");
            double Width(int code) => face==null ? entry.Metrics.GlyphWidth(ByteCode(code)) : double.NaN;
            List<PdfText.FieldGlyph> Shape(string text) => face?.ShapeRun(text,cells>0) ??
                PdfText.ShapeLine(text,cells>0,null,Width);
            string[] lines=multiline ? value.Split('\n') : [value.Replace('\n',' ')];
            var shaped=lines.Select(Shape).ToArray();
            static double Measure(List<PdfText.FieldGlyph> line) => line.Sum(g=>g.Advance);
            if (size==0)
            {
                double length=cells>0 ? cells : shaped.Max(Measure);
                size=Math.Min(height/(1+1.2*(lines.Length-1)),width/Math.Max(.01,length));
            }
            if (multiline && shaped.Any(line=>Measure(line)*size>width))
                shaped=PdfText.WrapField(lines,width/size,face?.Outlines,Width).Select(Shape).ToArray();
            if (!(size>0 && double.IsFinite(size))) throw Invalid();
            // Clip only the current value. An empty text object would leave the rectangle unmasked.
            int start=ops.Length;
            bool hasInk=false;
            ops.Append(clipText ? "q BT 7 Tr " : "BT ");
            ops.Append($"/DnWidget {N(size)} Tf {Rgb(ink)} rg\n");
            double y=(multiline ? height : (height+size)/2)-.85*size;
            foreach (var line in shaped)
            {
                if (y+.85*size<=0) break;
                double slack=width-Measure(line)*size;
                double x=align switch { 1=>slack/2,2=>slack,_=>0 };
                if (face==null && cells==0)
                {
                    ops.Append($"1 0 0 1 {N(x)} {N(y)} Tm <");
                    foreach (var glyph in line) ops.Append(ByteCode(glyph.Code).ToString("X2",CultureInfo.InvariantCulture));
                    ops.Append("> Tj\n");
                }
                else
                {
                    int i=0;
                    foreach (var glyph in line)
                    {
                        if (cells>0 && glyph.Advance!=0)
                        {
                            if (i>=cells) break;
                            x=width*(i++ + .5)/cells-glyph.Advance*size/2;
                        }
                        if (clipText && !hasInk) hasInk=!string.IsNullOrWhiteSpace(glyph.Text);
                        string hex=face==null ? ByteCode(glyph.Code).ToString("X2",CultureInfo.InvariantCulture)
                            : face.Code(glyph.Id,glyph.Text);
                        ops.Append($"1 0 0 1 {N(x+glyph.OffsetX*size)} {N(y+glyph.OffsetY*size)} Tm <{hex}> Tj\n");
                        x+=glyph.Advance*size;
                    }
                }
                y-=size*1.2;
            }
            ops.Append("ET\n");
            if (clipText)
            {
                if (!hasInk) ops.Length=start;
                else ops.Append($"0 0 {N(width)} {N(height)} re f Q\n");
            }
        }
    }
}
