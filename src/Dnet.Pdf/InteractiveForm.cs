using Dnet.Docling;

namespace Dnet.Pdf;

public sealed partial class PdfDocument
{
    internal bool Restricted => HasSignatures || catalog.ContainsKey("/Perms");
    internal bool HasXfa => Resolve(catalog.Get("/AcroForm")) is Dict form && form.ContainsKey("/XFA");

    // One session per Lab worker revision. An ID refers to a terminal field,
    // never to its (possibly non-unique) label, page or annotation index.
    internal sealed partial class InteractiveForm
    {
        internal sealed record Control(int Id,int Page,int Slot,PdfBox Box,string Name,string Label,
            string Kind,bool Locked,string Value,int Limit,string On,List<(string Code,string Label)> Options);
        private readonly PdfDocument doc;
        private readonly List<Dict> fields=[];
        private readonly Dictionary<Dict,int> ids=[];
        private readonly List<Control> controls=[];
        internal IEnumerable<Control> Page(int index) => controls.Where(c=>c.Page==index);
        internal int Count => fields.Count;

        internal InteractiveForm(PdfDocument source,bool hybrid=false,IReadOnlyDictionary<string,string>? bindings=null)
        {
            doc=source;
            if (doc.Restricted ||
                Get(doc.catalog,"/AcroForm") is not Dict form || form.ContainsKey("/XFA")!=hybrid ||
                Get(form,"/Fields") is not List<object> roots) return;
            var tree=new HashSet<Dict>();
            int budget=65536;
            void Visit(List<object> nodes,int depth)
            {
                if (depth>32) throw Invalid();
                foreach (var token in nodes)
                {
                    if (--budget<0) throw Invalid();
                    if (doc.Resolve(token) is not Dict node || !tree.Add(node)) continue;
                    if (Get(node,"/Kids") is List<object> kids) Visit(kids,depth+1);
                }
            }
            Visit(roots,0);
            for (int page=0;page<doc.pages.Count;page++)
            {
                if (Get(doc.Dictionary(doc.pages[page]),"/Annots") is not List<object> items) continue;
                if ((budget-=items.Count)<0) throw Invalid();
                for (int slot=0;slot<items.Count;slot++)
                {
                    if (doc.Resolve(items[slot]) is not Dict widget || !tree.Contains(widget) ||
                        widget.Get("/Subtype") is not "/Widget") continue;
                    try { AddControl(widget,page,slot,tree); }
                    catch (InvalidDataException) { /* Leave a malformed widget in the original artwork. */ }
                }
            }
            ReadRules(form);
            if (hybrid) BindHybrid(bindings);
        }

        private object? Get(Dict node,string key) => doc.Resolve(node.Get(key));
        private int remaining=1_000_000;
        private string Label(object? value)
        {
            if (value is not string { Length:<=8195 } s || (remaining-=s.Length+1)<0) throw Invalid();
            return PdfReader.FieldText(s) ?? throw Invalid();
        }

        private void AddControl(Dict widget,int page,int slot,HashSet<Dict> tree)
        {
            static int Number(object? value) => value==null ? 0 :
                int.TryParse(value as string,NumberStyles.Integer,CultureInfo.InvariantCulture,out int n) ? n : throw Invalid();
            if ((Number(Get(widget,"/F"))&(1|2|32))!=0 || controls.Count>=8192) return;
            var owner=widget.ContainsKey("/T") ? widget : Get(widget,"/Parent") as Dict;
            if (owner==null || !tree.Contains(owner) || !owner.ContainsKey("/T")) return;
            var chain=new List<Dict>();
            for (Dict? node=widget;node!=null;node=Get(node,"/Parent") as Dict)
            {
                if (chain.Count>=32 || !tree.Contains(node) || chain.Contains(node)) return;
                chain.Add(node);
            }
            object? Attribute(string key)
            {
                foreach (var node in chain) if (Get(node,key) is { } item) return item;
                return null;
            }
            int flags=Number(Attribute("/Ff"));
            int protection=chain.Aggregate(0,(mask,d)=>mask|Number(Get(d,"/Ff")));
            bool locked=(protection&1)!=0 || (Number(Get(widget,"/F"))&64)!=0 || chain.Any(n=>n.ContainsKey("/Lock") || n.ContainsKey("/SV"));
            if ((protection&1048576)!=0) return;
            string? kind=Attribute("/FT") switch
            {
                "/Sig" when Attribute("/V") is null or "null" => "signature",
                "/Tx" when (protection&8192)!=0 => "password",
                "/Tx" => (flags&4096)==0 ? "text" : "multiline",
                "/Btn" when (flags&65536)==0 => (flags&32768)==0 ? "checkbox" : "radio",
                "/Ch" when (flags&2097152)==0 => (flags&393216)==393216 ? "combo" : "choice",
                _ => null
            };
            if (kind==null) return;
            var box=doc.Box(Get(widget,"/Rect") ?? throw Invalid());
            var crop=doc.Page(page).CropBox;
            if (box.X>=crop.X+crop.Width || box.Y>=crop.Y+crop.Height ||
                box.X+box.Width<=crop.X || box.Y+box.Height<=crop.Y) return;
            var name=doc.WidgetName(widget);
            var label=Attribute("/TU") is string tip ? Label(tip) : name;
            var raw=Get(owner,"/V") ?? Attribute("/V") ?? Attribute("/DV");
            var value=kind=="password" || raw is null or "null" ? "" : Label(raw);
            int max=Number(Attribute("/MaxLen"));
            var options=new List<(string,string)>();
            string on="";
            if (kind is "choice" or "combo")
            {
                if (Attribute("/Opt") is List<object> choices)
                {
                    if (choices.Count>4096) return;
                    foreach (var item in choices)
                    {
                        if (doc.Resolve(item) is List<object> pair && pair.Count==2)
                            options.Add((Label(doc.Resolve(pair[0])),Label(doc.Resolve(pair[1]))));
                        else
                        {
                            string code=Label(doc.Resolve(item));
                            options.Add((code,code));
                        }
                    }
                }
                if (kind=="choice" && options.Count==0) return;
            }
            if (kind is "checkbox" or "radio")
            {
                if (Get(widget,"/AP") is Dict ap && Get(ap,"/N") is Dict { Offset:0 } states)
                {
                    foreach (string key in states.Keys)
                    {
                        if (key=="/Off") continue;
                        if (on.Length!=0 || key.Length>256) return;
                        on=key[1..];
                    }
                }
                if (value.Length==0) value=Get(widget,"/AS") is string state ? Label(state) : "Off";
                if (on.Length==0 && kind=="radio") return;
                if (on.Length==0) on=value=="Off" ? "Yes" : value;
            }
            if (value.Length>4096 || (remaining-=name.Length)<0) return;
            if (!ids.TryGetValue(owner,out int id))
            {
                id=fields.Count;
                ids.Add(owner,id);
                fields.Add(owner);
            }
            controls.Add(new(id,page,slot,box,name,string.IsNullOrWhiteSpace(label) ? name : label,kind,locked,value,
                max>0 ? Math.Min(max,4096) : 4096,on,options));
        }

        // The worker discards the entire working document on any failed save.
        // Generate only changed appearances and leave unrelated artwork alone.
        internal byte[] Apply(Dictionary<int,string> changes,byte[]? font,bool calculate=false,PdfXfaSession? xfa=null)
        {
            doc.Writable();
            if (changes.Keys.Any(id=>(uint)id>=fields.Count || controlsById[id].Locked ||
                controlsById[id].Kind=="signature")) throw Invalid();
            if (hybridPaths!=null) UpdateHybrid(changes);
            var display=calculate ? Evaluate(changes) : null;
            if (changes.Count==0) throw Invalid();
            var updates=new Dictionary<string,string>();
            var fragments=new Dictionary<string,string>();
            var paths=xfa?.Current.FieldNames.ToDictionary(x=>x.Value,x=>x.Key);
            var writer=new WidgetWriter(doc,font,false);
            foreach (var group in controls.Where(c=>changes.ContainsKey(c.Id)).GroupBy(c=>c.Id))
            {
                var control=group.First();
                var field=fields[group.Key];
                string value=changes[group.Key];
                bool button=control.Kind is "checkbox" or "radio";
                if (value.Length>4096 || value.Contains('\0') || value.EnumerateRunes().Count()>control.Limit ||
                    button && value!="Off" && !group.Any(c=>c.On==value) ||
                    control.Kind=="choice" && !control.Options.Any(o=>o.Code==value)) throw Invalid();
                if (paths!=null)
                {
                    if (xfa!.Current.Fragments.ContainsKey(control.Name)) fragments.Add(control.Name,value);
                    else updates.Add(paths[control.Name],value);
                    continue;
                }
                object encoded=button ? "/"+value : Text(value);
                field["/V"]=encoded;
                if (control.Kind=="password") field.Remove("/DV");
                field.Remove("/RV");
                field.Remove("/I");
                foreach (var item in group)
                {
                    var items=(List<object>)Get(doc.Dictionary(doc.pages[item.Page]),"/Annots")!;
                    var widget=doc.Dictionary(items[item.Slot]);
                    if (widget!=field)
                    {
                        if (control.Kind=="password") widget.Remove("/DV");
                        widget.Remove("/V");
                        widget.Remove("/RV");
                        widget.Remove("/I");
                    }
                    writer.Repair(item.Page,item.Slot,false,display?.GetValueOrDefault(control.Id));
                }
            }
            if (xfa==null) return writer.Finish().Save();
            if (fragments.Count==0) xfa.Apply(updates);
            else xfa.ApplyFragments(fragments,updates);
            return xfa.SaveDynamic();
        }
    }
}
