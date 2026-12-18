using System.Xml;
using Dnet.Docling;

namespace Dnet.Pdf;

/// <summary>A static form and the mapping from indexed XFA paths to flat AcroForm field names.</summary>
public sealed record PdfXfaImport(PdfDocument Document,IReadOnlyDictionary<string,string> FieldNames)
{
    /// <summary>Split widgets keyed by flat field name. Start and Length address the LF-normalized XFA value.</summary>
    public IReadOnlyDictionary<string,(string Path,int Start,int Length)> Fragments { get; internal init; } =
        new Dictionary<string,(string,int,int)>();
    internal Dictionary<string,string> Originals { get; init; }=new(StringComparer.Ordinal);
}

/// <summary>Optional embeddable static TrueType face for Unicode widget appearances and captions.</summary>
public sealed record PdfXfaOptions(byte[]? TrueType=null)
{
    /// <summary>Expose each multiline continuation as a separate editable widget in the static view.
    /// Use ApplyFragments to merge edits back into a single dynamic value.</summary>
    public bool EditableFragments { get; init; }

    /// <summary>Optional trusted calculation handlers, keyed by complete JavaScript source with ordinal matching.
    /// Each receives its indexed field name and a synchronous reader for indexed dependencies. Return a scalar.
    /// Handlers must be pure and bounded. The source itself is never executed by the host.</summary>
    public IReadOnlyDictionary<string,Func<string,Func<string,string>,string>>? Calculations { get; init; }
}

public sealed partial class PdfDocument
{
    /// <summary>Converts a UTF-8 XDP template and datasets to static AcroForm fields.
    /// Supports the bounded Docling layout and calculation subset. Scripts and unbound data are discarded.</summary>
    public static PdfXfaImport ImportXdp(ReadOnlySpan<byte> xdp,IReadOnlyDictionary<string,string>? values = null)
        => XdpSource(xdp).ConvertXfa(values);

    /// <summary>Starts a recalculating session from an XDP packet with a private copy of the input.</summary>
    public static PdfXfaSession OpenXdpSession(ReadOnlySpan<byte> xdp,PdfXfaOptions? options=null) =>
        XdpSource(xdp).OpenXfaSession(options);

    /// <summary>Combines separate template and datasets XML packets. Reuse the template with new
    /// datasets to add or remove repeating rows without carrying edits into unrelated records.</summary>
    public static PdfXfaSession OpenXdpSession(ReadOnlySpan<byte> template,ReadOnlySpan<byte> datasets,PdfXfaOptions? options=null) =>
        XdpSource(template,datasets).OpenXfaSession(options);

    private static PdfDocument XdpSource(ReadOnlySpan<byte> template,ReadOnlySpan<byte> datasets)
    {
        if (template.IsEmpty || datasets.IsEmpty || (long)template.Length+datasets.Length>2097152)
            throw new ArgumentOutOfRangeException(nameof(template));
        using var buffer=new MemoryStream();
        using (var writer=XmlWriter.Create(buffer,new XmlWriterSettings
            { Encoding=new UTF8Encoding(false),OmitXmlDeclaration=true,NewLineHandling=NewLineHandling.Entitize }))
        {
            void Packet(ReadOnlySpan<byte> bytes,string expected)
            {
                var copy=bytes.ToArray();
                var root=Part.Parse(copy);
                if (root.Child(expected) is not { } packet || packet.All("template").Any() || packet.All("datasets").Any() ||
                    expected=="datasets" && (packet.Children.Count(c=>c.Name=="data")!=1 || packet.All("script").Any()))
                    throw new InvalidDataException("Unexpected XFA packet.");
                using var input=new MemoryStream(copy,false);
                using var reader=XmlReader.Create(input,new XmlReaderSettings
                    { DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=2097152 });
                reader.MoveToContent();
                writer.WriteNode(reader,true);
            }
            writer.WriteStartElement("xdp","xdp","http://ns.adobe.com/xdp/");
            Packet(template,"template");
            Packet(datasets,"datasets");
            writer.WriteEndElement();
        }
        return XdpSource(buffer.GetBuffer().AsSpan(0,(int)buffer.Length));
    }

    /// <summary>Starts a recalculating session from this document's current unsigned snapshot.</summary>
    public PdfXfaSession OpenXfaSession(PdfXfaOptions? options=null) => new(Save(),options);

    private static PdfDocument XdpSource(ReadOnlySpan<byte> xdp)
    {
        if (xdp.Length is <1 or >2097152) throw new ArgumentOutOfRangeException(nameof(xdp));
        var input=new PdfDocument();
        input.AddPage();
        input.catalog["/NeedsRendering"]="true";
        input.catalog["/AcroForm"]=new Dict{["/Fields"]=new List<object>(),["/XFA"]=input.StreamObject(new Dict(),xdp.ToArray())};
        return input;
    }

    /// <summary>Reflows dynamic XFA with optional values keyed by indexed paths. Returns an independent
    /// AcroForm document. Formula results become read-only values. No formula runs in the output.</summary>
    public PdfXfaImport ConvertXfa(IReadOnlyDictionary<string,string>? values = null)
    {
        if (catalog.Get("/AcroForm") is not object form || !Dictionary(form).ContainsKey("/XFA"))
            throw new NotSupportedException("Expected an XFA form.");
        return XfaView(Save(),values);
    }

    internal static PdfXfaImport XfaView(byte[] source,IReadOnlyDictionary<string,string>? values,byte[]? trueType=null,
        IReadOnlyDictionary<string,Func<string,Func<string,string>,string>>? calculations=null,PdfReader.ScriptHost? host=null,bool editableFragments=false)
    {
        var layout = PdfReader.XfaLayout(source,values,calculations,host);
        var result = new PdfDocument();
        var face=trueType==null ? null : new EmbeddedFace(trueType);
        Reference? fontId=null;
        Reference AppearanceFont() => face==null ? result.Font() : fontId ??= result.Add(new Dict());
        var defaultMedia = result.Box(layout["/MediaBox"]);
        var names = new Dictionary<string,string>(StringComparer.Ordinal);
        var fragments=new Dictionary<string,(string Path,int Start,int Length)>(StringComparer.Ordinal);
        var originals=new Dictionary<string,string>(StringComparer.Ordinal);
        foreach (Dict page in (List<object>)layout["/Kids"])
        {
            int index=result.PageCount;
            var media=page.Get("/MediaBox") is object boxOverride ? result.Box(boxOverride) : defaultMedia;
            result.AddPage(media.Width,media.Height);
            string? captionFont=null;
            foreach (Dict item in (List<object>)page["/Annots"])
            {
                if (item.Get("/F") is "2" or "32") continue;
                var box=result.Box(item["/Rect"]);
                string value=PdfReader.FieldText(item.Get("/V")) ?? "";
                string? path=PdfReader.FieldText(item.Get("/T"));
                int.TryParse(item.Get("/Ff") as string,out int flags);
                string? appearance=null;
                string name="xfa_"+I(names.Count+fragments.Count+1);
                if (editableFragments && item.Get("/DnPath") is object raw)
                {
                    path=PdfReader.FieldText(raw) ?? throw Invalid();
                    if (!originals.TryGetValue(path,out var sourceValue))
                        originals[path]=sourceValue=(PdfReader.FieldText(item["/DnOriginal"]) ?? throw Invalid()).ReplaceLineEndings("\n");
                    int start=(int)item["/DnStart"],end=(int)item["/DnEnd"];
                    if (start<0 || start>end || end>sourceValue.Length) throw Invalid();
                    appearance=value;
                    value=sourceValue[start..end];
                    fragments.Add(name,(path,start,end-start));
                }
                if (path==null)
                {
                    if (value.Length>0)
                    {
                        captionFont ??= result.Resource(index,"/Font",AppearanceFont());
                        result.Paint(index,$"1 0 0 1 {N(box.X)} {N(box.Y)} cm\n"+XfaAppearance(item,box,value,captionFont,true,face));
                    }
                    continue;
                }
                if (appearance==null && !names.TryAdd(path,name) || names.Count+fragments.Count>4096) throw Invalid();
                Dict field;
                if (item.Get("/FT") is "/Btn")
                {
                    result.AddCheckBox(index,name,box,value=="Yes");
                    field=result.Dictionary(result.annotations[result.pages[index].Id][^1]);
                }
                else
                {
                    string label=appearance ?? value;
                    if (item.Get("/FT") is "/Ch")
                    {
                        var pairs=((List<object>)item["/Opt"]).Cast<List<object>>();
                        var match=pairs.FirstOrDefault(pair=>PdfReader.FieldText(pair[0])==value);
                        if (match!=null) label=PdfReader.FieldText(match[1]) ?? throw Invalid();
                        else if (value.Length!=0 && (flags&262144)==0)
                            throw new NotSupportedException("Missing choice value.");
                    }
                    else if (item.Get("/FT") is not "/Tx") throw Invalid();
                    var widget=result.NewField(index,name,box,(string)item["/FT"]);
                    field=widget.Field;
                    field["/Q"]=item.Get("/Q") ?? "0";
                    string font=face==null ? "/DnField" : "/DnXfa";
                    if (face!=null)
                        result.Dictionary(result.Dictionary(widget.Form["/DR"])["/Font"])[font]=AppearanceFont();
                    string ops=XfaAppearance(item,box,label,font,(flags&4096)!=0,face);
                    field["/DA"]="("+font+" 0 Tf 0 g";
                    field["/AP"]=new Dict { ["/N"]=result.StreamObject(new Dict {
                        ["/Type"]="/XObject", ["/Subtype"]="/Form", ["/Resources"]=widget.Form["/DR"],
                        ["/BBox"]=new PdfBox(0,0,box.Width,box.Height).Array() },Encoding.ASCII.GetBytes(ops)) };
                }
                field["/TU"]=Text(path);
                field["/Ff"]=I(flags);
                if (item.Get("/MaxLen") is string limit) field["/MaxLen"]=limit;
                if (item.Get("/FT") is "/Ch" or "/Tx")
                {
                    field["/V"]=Text(value);
                    if (item.Get("/Opt") is List<object> options) field["/Opt"]=options;
                }
            }
        }
        if (fontId!=null && face!=null)
        {
            // Empty editable fields still need a valid font resource.
            _=face.Encode(" ");
            face.Finish(result,result.Dictionary(fontId));
        }
        return new(result,names){Fragments=fragments,Originals=originals};
    }

    private static string XfaAppearance(Dict item,PdfBox box,string value,string font,bool multiline,EmbeddedFace? face)
    {
        var da=(item.Get("/DA") as string)?.Split(' ');
        double size=da is { Length: >=2 } && double.TryParse(da[1],NumberStyles.Float,CultureInfo.InvariantCulture,
            out var preferred) && preferred is >0 and <=96 ? preferred : 11;
        if (face!=null)
        {
            var alignment=item.Get("/Q") switch { "1"=>PdfAlignment.Center,"2"=>PdfAlignment.Right,_=>PdfAlignment.Left };
            return RichFlow.Appearance(face,font,value,size,box,alignment,multiline);
        }
        double width=box.Width-4,height=box.Height-4;
        if (width<=0 || height<=0) throw Invalid();
        string[] lines;
        value=value.Replace('\t',' ');
        do
        {
            int columns=(int)Math.Clamp(Math.Floor(width/(size*.6)),1,32766);
            lines=multiline ? PdfWrapping.Lines(value,columns).Select(l=>l.Text).ToArray() : [value.ReplaceLineEndings(" ")];
            if (lines.Length*1.25*size<=height+.001 && lines.Max(l=>l.Length)*.6*size<=width+.001) break;
            size*=.9;
            if (size<.1) throw new NotSupportedException("XFA value cannot fit the appearance.");
        } while (true);
        var ops=new StringBuilder($"q 0 0 {N(box.Width)} {N(box.Height)} re W n BT {font} {N(size)} Tf 0 g\n");
        double y=multiline ? box.Height-2-size : (box.Height-.65*size)/2;
        foreach (string line in lines)
        {
            double slack=width-line.Length*.6*size;
            double x=2+(item.Get("/Q") switch { "1"=>slack/2, "2"=>slack, _=>0 });
            ops.Append($"1 0 0 1 {N(x)} {N(y)} Tm <{Latin(line)}> Tj\n");
            y-=1.25*size;
        }
        return ops.Append("ET Q").ToString();
    }
}

/// <summary>Single-owner XFA editing session. Each batch produces a fresh, independent static view.</summary>
public sealed partial class PdfXfaSession
{
    private readonly byte[] initial;
    private byte[] source;
    private readonly byte[]? trueType;
    private readonly Dictionary<string,Func<string,Func<string,string>,string>>? calculations;
    private Dictionary<string,string> edits=new(StringComparer.Ordinal);

    private readonly bool editableFragments;
    internal PdfXfaSession(byte[] snapshot,PdfXfaOptions? options)
    {
        editableFragments=options?.EditableFragments==true;
        if (options?.Calculations is { } handlers)
        {
            calculations=new(StringComparer.Ordinal);
            int budget=1048576;
            foreach (var (script,handler) in handlers)
            {
                if (script.Length is 0 or >16384 || handler==null || calculations.Count>=1024 || (budget-=script.Length)<0)
                    throw new ArgumentException("Invalid XFA handler registration.",nameof(options));
                calculations.Add(script,handler);
            }
        }
        if (options?.TrueType!=null)
        {
            if (options.TrueType.Length is <12 or >8388608) throw new ArgumentOutOfRangeException(nameof(options));
            trueType=options.TrueType.ToArray();
        }
        initial=source=snapshot;
        Current=PdfDocument.XfaView(source,null,trueType,calculations,editableFragments:editableFragments);
    }

    /// <summary>Last successfully calculated view. Direct edits to its AcroForm do not update the session.</summary>
    public PdfXfaImport Current { get; private set; }

    /// <summary>Applies indexed inputs together, recalculates and reflows from the snapshot. Failure leaves the previous view intact.</summary>
    public void Apply(IReadOnlyDictionary<string,string> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var next=CopyEdits(values,edits);
        var view=PdfDocument.XfaView(source,next,trueType,calculations,editableFragments:editableFragments);
        edits=next;
        Current=view;
    }

    /// <summary>Replaces edited fragment values by their current flat AcroForm names and reflows once.
    /// Supply ordinary indexed edits separately. Use the new mapping after each successful revision.</summary>
    public void ApplyFragments(IReadOnlyDictionary<string,string> fragments,IReadOnlyDictionary<string,string>? values=null)
    {
        ArgumentNullException.ThrowIfNull(fragments);
        var updates=values==null ? new Dictionary<string,string>(StringComparer.Ordinal) : CopyEdits(values);
        var changes=CopyEdits(fragments);
        foreach (var group in changes.GroupBy(e=>Current.Fragments.TryGetValue(e.Key,out var f) ? f.Path :
            throw new ArgumentException("Unknown XFA fragment.",nameof(fragments))))
        {
            var original=Current.Originals[group.Key];
            var builder=new StringBuilder();
            int offset=0;
            foreach (var change in group.OrderBy(e=>Current.Fragments[e.Key].Start))
            {
                var slice=Current.Fragments[change.Key];
                if (slice.Start<offset) throw new InvalidDataException("Overlapping XFA fragments.");
                builder.Append(original,offset,slice.Start-offset).Append(change.Value);
                offset=slice.Start+slice.Length;
            }
            builder.Append(original,offset,original.Length-offset);
            updates.Add(group.Key,builder.ToString());
        }
        Apply(updates);
    }

    internal static Dictionary<string,string> CopyEdits(IReadOnlyDictionary<string,string> values,
        Dictionary<string,string>? previous=null)
    {
        var next=previous==null ? new Dictionary<string,string>(StringComparer.Ordinal) : new(previous,StringComparer.Ordinal);
        int budget=1_000_000;
        foreach (var (key,value) in values)
        {
            if (key.Length>1024 || value is null || value.Length>4096 || (budget-=key.Length+value.Length+1)<0)
                throw new ArgumentException("XFA edit limit.",nameof(values));
            next[key]=value;
            if (next.Count>4096) throw new ArgumentException("XFA field limit.",nameof(values));
        }
        return next;
    }

    /// <summary>Discards all edits and rebuilds the initial view.</summary>
    public void Reset()
    {
        Current=PdfDocument.XfaView(initial,null,trueType,calculations,editableFragments:editableFragments);
        source=initial;
        edits.Clear();
    }

    /// <summary>Writes an incremental dataset update for supported, unambiguous bound leaves.
    /// The output retains the original packets, scripts and previous values. Use Current.Document.Save() for static delivery.</summary>
    public byte[] SaveDynamic() => edits.Count==0 ? source.ToArray() :
        PdfReader.WriteFields(source,edits,calculations);
}
