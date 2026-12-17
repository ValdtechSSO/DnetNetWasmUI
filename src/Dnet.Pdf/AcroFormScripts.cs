using System.Text.Json;
using Dnet.Docling;

namespace Dnet.Pdf;

public sealed partial class PdfDocument
{
    /// <summary>Prepares field JavaScript for a trusted external host on a private unsigned AcroForm
    /// snapshot. Supports text edits, commit-time keystrokes, validation, ordered calculations and
    /// display formatting. Only the application can authorize execution of the pending requests.</summary>
    public PdfAcroFormScriptJob BeginAcroFormScripts(IReadOnlyDictionary<string,string>? values=null,byte[]? trueType=null)
    {
        Writable();
        return Open(Save()).PrepareScripts(values==null ? [] : PdfXfaSession.CopyEdits(values),trueType);
    }

    private string JavaScriptSource(Dict action)
    {
        var js=Resolve(action.Get("/JS"));
        int available=32770;
        if (js is Dict stream)
        {
            if (stream.ContainsKey("/F")) throw new NotSupportedException("External script stream.");
            var bytes=PdfReader.DecodeStream(stream,ref available,Resolve,Bytes(stream));
            js="("+Encoding.Latin1.GetString(bytes.Span);
        }
        string code=js is string s && s.StartsWith('(') ? PdfReader.FieldText(s) ?? throw Invalid() : throw Invalid();
        if (code.Length is 0 or >16384 || code.Contains('\0')) throw Invalid();
        return code;
    }

    private PdfAcroFormScriptJob PrepareScripts(Dictionary<string,string> edits,byte[]? trueType)
    {
        if (Resolve(catalog.Get("/AcroForm")) is not Dict form)
            throw new NotSupportedException("Expected an AcroForm.");
        if (form.ContainsKey("/XFA") || Resolve(form.Get("/Fields")) is not List<object> roots)
            throw new NotSupportedException("Expected an AcroForm without XFA.");
        var fields=new Dictionary<string,PdfAcroFormScriptJob.Field>(StringComparer.Ordinal);
        var visited=new HashSet<Dict>();
        var handlers=new Dictionary<(string Name,string Activity),string>();
        var order=new Dictionary<Dict,int>();
        int budget=1048576;
        if (Resolve(form.Get("/CO")) is List<object> sequence)
        {
            foreach (var item in sequence)
                if (order.Count>=4096 || !order.TryAdd(Dictionary(item),order.Count)) throw Invalid();
        }
        else if (form.ContainsKey("/CO")) throw Invalid();

        string ReadScript(object token)
        {
            var action=Dictionary(token);
            if (Resolve(action.Get("/S")) is not "/JavaScript" || action.ContainsKey("/Next"))
                throw new NotSupportedException("Only a single JavaScript action per field event is supported.");
            string code=JavaScriptSource(action);
            if ((budget-=code.Length)<0) throw Invalid();
            return code;
        }

        int Integer(Dict d,string name,int fallback) => Resolve(d.Get(name)) switch
        {
            null => fallback,
            string s when int.TryParse(s,NumberStyles.Integer,CultureInfo.InvariantCulture,out int value) && value>=0 => value,
            _ => throw Invalid()
        };

        void Visit(object token,string prefix,string? inheritedType,int inheritedFlags,int inheritedMax,int depth)
        {
            var d=Dictionary(token);
            if (depth>=32 || visited.Count>=8192 || !visited.Add(d)) throw Invalid();
            string partial=PdfReader.FieldText(Resolve(d.Get("/T"))) ?? throw Invalid();
            string name=prefix+partial;
            if (partial.Length==0 || name.Length>1024 || (budget-=name.Length)<0) throw Invalid();
            string? type=Resolve(d.Get("/FT")) as string ?? inheritedType;
            int flags=Integer(d,"/Ff",inheritedFlags);
            int max=Integer(d,"/MaxLen",inheritedMax);
            if ((flags&(8192|1048576))!=0 || type=="/Sig")
                throw new NotSupportedException("Password, file and signature fields cannot enter script requests.");
            var kids=Resolve(d.Get("/Kids")) as List<object>;
            if (kids is {Count:>8192} || kids==null && d.ContainsKey("/Kids")) throw Invalid();
            if (kids is {Count:>0} && kids.Any(k=>Dictionary(k).ContainsKey("/T")))
            {
                if (d.ContainsKey("/AA")) throw new NotSupportedException("Actions on parent fields.");
                foreach (var kid in kids) Visit(kid,name+".",type,flags,max,depth+1);
                return;
            }
            if (fields.Count>=4096 || type is not ("/Tx" or "/Btn" or "/Ch") ||
                type=="/Btn" && (flags&65536)!=0) throw new NotSupportedException("Unsupported AcroForm field.");
            var raw=Resolve(d.Get("/V") ?? d.Get("/DV"));
            string current=raw is null or "null" ? "" : PdfReader.FieldText(raw) ?? throw Invalid();
            if (current.Length>4096 || (budget-=current.Length)<0) throw Invalid();
            var widgets=kids is {Count:>0} ? kids.Select(Dictionary).ToArray() : [d];
            foreach (var widget in widgets)
                if (widget!=d && (!visited.Add(widget) || visited.Count>8192 || widget.ContainsKey("/AA")))
                    throw new NotSupportedException("Shared or scripted child widget.");
            if (d.Get("/AA") is { } aa)
            {
                foreach (var (key,action) in Dictionary(aa))
                {
                    if (type!="/Tx") throw new NotSupportedException("Only text fields can host actions.");
                    string activity=key switch
                    {
                        "/K"=>"Keystroke", "/V"=>"Validate", "/C"=>"Calculate", "/F"=>"Format",
                        _=>throw new NotSupportedException("Unsupported AcroForm event.")
                    };
                    if (handlers.Count>=256) throw Invalid();
                    handlers.Add((name,activity),ReadScript(action));
                }
                d.Remove("/AA");
            }
            bool calculated=handlers.ContainsKey((name,"Calculate"));
            if (edits.Remove(name,out var edit))
            {
                if (type!="/Tx" || calculated || (flags&1)!=0) throw new ArgumentException("Noneditable field.",nameof(edits));
            }
            if (!fields.TryAdd(name,new(d,widgets,type,flags,max,order.GetValueOrDefault(d,int.MaxValue),current,edit)))
                throw Invalid();
        }
        foreach (var rootField in roots) Visit(rootField,"",null,0,0,0);
        if (edits.Count!=0 || order.Keys.Any(d=>!visited.Contains(d))) throw new ArgumentException("Unknown field.");
        form.Remove("/CO");
        var face=trueType==null ? null : new EmbeddedFace(trueType);
        return new(fields,handlers,PageCount,()=>
        {
            Reference? font=null;
            foreach (var field in fields.Values)
            {
                if (!field.Changed) continue;
                field.Node["/V"]=Text(field.Value);
                field.Node.Remove("/RV");
                font ??=face==null ? Font() : Add(new Dict());
                var resources=new Dict { ["/Font"]=new Dict { ["/DnAppearance"]=font.Value } };
                foreach (var widget in field.Widgets)
                {
                    var box=Box(widget.Get("/Rect") ?? throw Invalid());
                    string ops=XfaAppearance(field.Node,box,field.Display ?? field.Value,"/DnAppearance",
                        (field.Flags&4096)!=0,face);
                    widget["/AP"]=new Dict { ["/N"]=StreamObject(new Dict {
                        ["/Type"]="/XObject",["/Subtype"]="/Form",["/Resources"]=resources,
                        ["/BBox"]=new PdfBox(0,0,box.Width,box.Height).Array() },Encoding.ASCII.GetBytes(ops)) };
                }
            }
            if (font!=null && face!=null)
            {
                _=face.Encode(" ");
                face.Finish(this,Dictionary(font.Value));
            }
            if (fields.Values.All(f=>f.Widgets.All(w=>w.ContainsKey("/AP")))) form.Remove("/NeedAppearances");
            return Open(Save());
        });
    }
}

/// <summary>Single-owner transaction for supported AcroForm field actions. Requests include
/// the form's scalar values. The host must authorize the script, field and event before running it.</summary>
public sealed class PdfAcroFormScriptJob
{
    internal sealed record Field(Dict Node,Dict[] Widgets,string Type,int Flags,int Max,int Order,string Original,string? Edit)
    {
        internal string Value=Edit ?? Original;
        internal string? Display;
        internal bool Changed=Edit!=null;
    }
    private readonly Dictionary<string,Field> fields;
    private readonly Queue<(string Name,string Activity,string Code)> queue=[];
    private readonly Func<PdfDocument> finish;
    private readonly int pages;
    private int budget=16*1024*1024;
    private PdfDocument? result;

    internal PdfAcroFormScriptJob(Dictionary<string,Field> inputs,Dictionary<(string,string),string> scripts,
        int pageCount,Func<PdfDocument> complete)
    {
        fields=inputs;
        finish=complete;
        pages=pageCount;
        void Add(string name,string activity)
        {
            if (scripts.TryGetValue((name,activity),out string? code)) queue.Enqueue((name,activity,code));
        }
        foreach (var (name,field) in fields)
            if (field.Edit!=null) { Add(name,"Keystroke"); Add(name,"Validate"); }
        foreach (var pair in fields.OrderBy(p=>p.Value.Order)) Add(pair.Key,"Calculate");
        foreach (string name in fields.Keys) Add(name,"Format");
        Next();
    }

    /// <summary>JSON for the next field action, or null after completion or failure.</summary>
    public string? Pending { get; private set; }

    /// <summary>Independent full rewrite with processed field actions removed. Other document actions
    /// may remain. Unavailable after rejection or before the last response.</summary>
    public PdfDocument Result => result ?? throw new InvalidOperationException("No completed AcroForm view.");

    /// <summary>Supplies a scalar event.value. Passing false for event.rc rejects the entire edit.</summary>
    public void Accept(string value,bool accepted=true)
    {
        if (Pending==null) throw new InvalidOperationException("No pending field action.");
        Pending=null;
        if (!accepted) throw new InvalidOperationException("AcroForm event rejected the transaction.");
        if (value==null || value.Length>4096) throw new ArgumentException("Expected a bounded scalar.",nameof(value));
        var (name,activity,_)=queue.Dequeue();
        var field=fields[name];
        if (activity=="Format") field.Display=value;
        else field.Value=value;
        field.Changed=true;
        Next();
    }

    private void Next()
    {
        if (queue.Count==0)
        {
            foreach (var field in fields.Values)
                if (field.Changed && field.Max>0 && field.Value.EnumerateRunes().Count()>field.Max)
                    throw new ArgumentException("Field exceeds MaxLen.");
            result=finish();
            return;
        }
        var (name,activity,code)=queue.Peek();
        using var buffer=new MemoryStream();
        using (var json=new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            json.WriteString("model","AcroForm");
            json.WriteNumber("pages",pages);
            json.WriteString("source",code);
            json.WriteString("target",name);
            json.WriteString("activity",activity);
            json.WriteStartObject("fields");
            foreach (var (key,field) in fields) json.WriteString(key,field.Value);
            json.WriteEndObject();
            json.WriteStartObject("types");
            foreach (var (key,field) in fields)
                json.WriteString(key,field.Type switch
                {
                    "/Tx"=>"text","/Btn"=>(field.Flags&32768)!=0 ? "radiobutton" : "checkbox",
                    _=>(field.Flags&131072)!=0 ? "combobox" : "listbox"
                });
            json.WriteEndObject();
            json.WriteEndObject();
        }
        if (buffer.Length>2097152 || (budget-=(int)buffer.Length)<0) throw new InvalidDataException("AcroForm request limit.");
        Pending=Encoding.UTF8.GetString(buffer.GetBuffer(),0,(int)buffer.Length);
    }
}
