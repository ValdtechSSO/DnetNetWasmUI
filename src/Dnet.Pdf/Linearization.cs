using System.Buffers.Binary;

namespace Dnet.Pdf;

public sealed partial class PdfDocument
{
    /// <summary>Writes a web-optimized full copy with first-page and shared-object hints.
    /// Requires an unsigned document. Keeps tags, layers and vacant signature widgets. Preserves form packets without executing them. Supports nested fit-page bookmarks and page labels.</summary>
    public byte[] SaveLinearized()
    {
        // Materializing inherited resources must never alter a subsequent incremental save.
        var doc = Open(Save());
        if (doc.catalog.Keys.Any(k=>k is not ("/Pages" or "/Type" or "/Lang" or "/Metadata" or
            "/OutputIntents" or "/ViewerPreferences" or "/Version" or "/Outlines" or "/PageLabels" or "/AcroForm" or "/NeedsRendering" or
            "/StructTreeRoot" or "/MarkInfo" or "/OCProperties")))
            throw new NotSupportedException("Unsupported catalog dependency for linearization.");
        if (doc.catalog.ContainsKey("/AcroForm")) doc.ValidateLinearForm();
        else if (doc.catalog.ContainsKey("/NeedsRendering")) throw Invalid();
        doc.FlattenTree(preserveOrder:true);
        doc.UpdateTree();
        return doc.LinearizedBytes();
    }

    private void ValidateLinearForm()
    {
        static Exception Unsupported() => new NotSupportedException("Expected a complete unsigned AcroForm widget tree.");
        var form=Dictionary(catalog["/AcroForm"]);
        if (form.Get("/XFA") is object xfa)
        {
            // Packet bytes are copied verbatim. Validate only the container and references.
            if (Resolve(xfa) is List<object> packets)
            {
                if (packets.Count is <2 or >256 || packets.Count%2!=0) throw Unsupported();
                for (int i=0;i<packets.Count;i+=2)
                    if (Resolve(packets[i]) is not string label || !label.StartsWith('(') ||
                        packets[i+1] is not Reference r || Dictionary(r).Offset==0) throw Unsupported();
            }
            else if (xfa is not Reference id || Dictionary(id).Offset==0) throw Unsupported();
        }
        if (Resolve(form.Get("/SigFlags")) is not (null or "0" or "1" or "2" or "3") ||
            Resolve(form.Get("/Fields")) is not List<object> fields) throw Unsupported();
        int budget=500000;
        var widgets=new HashSet<Reference>();
        foreach (var page in pages)
        {
            if (Resolve(Dictionary(page).Get("/Annots")) is not List<object> annotations) continue;
            foreach (var item in annotations)
            {
                if (--budget<0) throw Unsupported();
                var widget=Dictionary(item);
                if (widget.Get("/Subtype") is not "/Widget") continue;
                if (item is not Reference r || !widgets.Add(r) ||
                    widget.Get("/P") is object owner && !Equals(owner,page)) throw Unsupported();
            }
        }
        var seen=new HashSet<Reference>();
        void VisitFields(List<object> list,Reference? parent,int depth,bool signature=false)
        {
            if (depth>32) throw Unsupported();
            foreach (var item in list)
            {
                if (--budget<0 || item is not Reference id || !seen.Add(id)) throw Unsupported();
                var field=Dictionary(id);
                bool signing=signature || Resolve(field.Get("/FT")) is "/Sig";
                if (!Equals(field.Get("/Parent"),parent) || signing && Resolve(field.Get("/V")) is not (null or "null")) throw Unsupported();
                if (field.Get("/Subtype") is "/Widget")
                {
                    if (field.ContainsKey("/Kids") || !widgets.Remove(id)) throw Unsupported();
                }
                else if (Resolve(field.Get("/Kids")) is List<object> kids) VisitFields(kids,id,depth+1,signing);
                else throw Unsupported();
            }
        }
        VisitFields(fields,null,0);
        if (widgets.Count!=0) throw Unsupported();
    }

    private byte[] LinearizedBytes()
    {
        var ids = Reachable();
        var pageIds = pages.Select(p=>p.Id).ToHashSet();
        var uses = new int[next];
        var groups = new List<int>[pages.Count];
        int budget = 2000000;
        // The AcroForm is a document dependency. Place its widgets, appearances and
        // default resources with the catalog, before hints, even when a page also uses them.
        var frontObjects=new HashSet<int>();
        if (catalog.Get("/AcroForm") is object form)
        {
            var pending=new Stack<object>();
            pending.Push(form);
            while (pending.TryPop(out var obj))
            {
                if (--budget<0) throw Invalid();
                if (obj is Reference r)
                {
                    if (pageIds.Contains(r.Id)) continue;
                    if (r.Id==root.Id || r.Id==tree.Id || !ids.Contains(r.Id)) throw Invalid();
                    if (frontObjects.Add(r.Id)) pending.Push(objects[r.Id]);
                }
                else if (obj is Dict dict)
                {
                    foreach (var (key,item) in dict)
                        if (key!="/Length" || dict.Offset==0) pending.Push(item);
                }
                else if (obj is List<object> array) foreach (var item in array) pending.Push(item);
            }
        }
        for (int i=0;i<pages.Count;i++)
        {
            var list = groups[i] = [pages[i].Id];
            var visited = new HashSet<int>(list);
            for (int at=0;at<list.Count;at++)
            {
                uses[list[at]]++;
                Visit(objects[list[at]]);
            }
            void Visit(object obj)
            {
                if (--budget<0) throw Invalid();
                if (obj is Reference r)
                {
                    if (r.Id!=tree.Id && !pageIds.Contains(r.Id) && !frontObjects.Contains(r.Id) && visited.Add(r.Id))
                    {
                        if (r.Id==root.Id || !ids.Contains(r.Id)) throw Invalid();
                        list.Add(r.Id);
                    }
                }
                else if (obj is Dict dict)
                {
                    foreach (var (key,item) in dict)
                        if (key!="/Length" || dict.Offset==0) Visit(item);
                }
                else if (obj is List<object> array) foreach (var item in array) Visit(item);
            }
        }

        // ISO 32000 Annex F. Later private objects precede shared resources in number
        // order. The high-numbered first-page section is physically written first.
        var first = groups[0];
        var shared = ids.Where(id=>uses[id]>1).Except(first).Order().ToArray();
        var sharedIndex = first.Concat(shared).Select((id,n)=>(id,n)).ToDictionary(x=>x.id,x=>x.n);
        var links = new int[pages.Count][];
        links[0] = [];
        var tail = new List<int>();
        for (int i=1;i<pages.Count;i++)
        {
            var group = groups[i];
            links[i] = group.Where(sharedIndex.ContainsKey).Select(id=>sharedIndex[id]).Order().ToArray();
            group.RemoveAll(id=>uses[id]>1);
            tail.AddRange(group);
        }
        tail.AddRange(shared);
        // Keep the outline dictionary and its direct destinations contiguous for the /O hint.
        var outlines=new List<int>();
        if (catalog.Get("/Outlines") is object outline)
        {
            static Exception Unsupported() => new NotSupportedException("Expected hierarchical fit-page bookmarks.");
            if (outline is not Reference parent || Dictionary(parent) is not { } header ||
                header.Keys.Any(k=>k is not ("/Type" or "/First" or "/Last" or "/Count"))) throw Unsupported();
            var seen=new HashSet<int>{parent.Id};
            outlines.Add(parent.Id);
            VisitLevel(parent,header,0);
            if (outlines.Any(id=>uses[id]!=0)) throw Unsupported();

            void VisitLevel(Reference owner,Dict branch,int depth)
            {
                if (depth>=32) throw Unsupported();
                object? item=branch.Get("/First"),previous=null;
                while (item!=null)
                {
                    if (item is not Reference entry || !seen.Add(entry.Id)) throw Unsupported();
                    var node=Dictionary(entry);
                    if (node.Keys.Any(k=>k is not ("/Title" or "/Parent" or "/Prev" or "/Next" or "/Dest" or "/Count" or "/First" or "/Last")) ||
                        node.Get("/Title") is not string || !Equals(node.Get("/Parent"),owner) ||
                        !Equals(node.Get("/Prev"),previous) ||
                        node.Get("/Dest") is not List<object> dest || dest is not [Reference page,"/Fit"] ||
                        !pageIds.Contains(page.Id)) throw Unsupported();
                    outlines.Add(entry.Id);
                    if (node.ContainsKey("/First") || node.ContainsKey("/Last")) VisitLevel(entry,node,depth+1);
                    previous=item;
                    item=node.Get("/Next");
                }
                if (previous==null || !Equals(branch.Get("/Last"),previous)) throw Unsupported();
            }
        }
        tail.AddRange(ids.Where(id=>id!=root.Id && uses[id]==0).Except(frontObjects).Except(outlines).Order());
        tail.AddRange(outlines);
        int linear = tail.Count+1, hint = linear+2+frontObjects.Count, size = hint+1+first.Count;
        if (size>MaxObjects+1 || size!=ids.Count+3) throw Invalid();
        var numbers = new int[next];
        for (int i=0;i<tail.Count;i++) numbers[tail[i]]=i+1;
        numbers[root.Id]=linear+1;
        var frontIds=frontObjects.Order().ToArray();
        for (int i=0;i<frontIds.Length;i++) numbers[frontIds[i]]=linear+2+i;
        for (int i=0;i<first.Count;i++) numbers[first[i]]=hint+1+i;
        var offsets = new int[size];
        var lengths = new int[next];
        using var buffer = new MemoryStream();
        var output = new Output(buffer,numbers);
        void Put(string s) => output.Raw(Encoding.ASCII.GetBytes(s));
        void Num(int value) => output.Number(value);
        int Slot()
        {
            int at = output.Count;
            output.Raw("0000000000"u8);
            return at;
        }
        void Patch(int position,int value)
        {
            if (!value.TryFormat(buffer.GetBuffer().AsSpan(position,10),out _,"D10",CultureInfo.InvariantCulture)) throw Invalid();
        }
        void Object(int id)
        {
            int n=numbers[id];
            offsets[n]=output.Count;
            Num(n);
            output.Raw(" 0 obj\n"u8);
            if (objects[id] is Dict d && d.Offset!=0)
            {
                var bytes=Bytes(d);
                output.Dictionary(d,bytes.Length);
                output.Raw("\nstream\n"u8);
                output.Raw(bytes.Span);
                output.Raw("\nendstream"u8);
            }
            else output.Value(objects[id]);
            output.Raw("\nendobj\n"u8);
            lengths[id]=output.Count-offsets[n];
        }
        void Identifier()
        {
            if (fileId is List<object> {Count:2} list && list.All(x=>x is string s && s.StartsWith('(')))
            {
                output.Raw(" /ID "u8);
                output.Value(list);
            }
        }
        output.Raw(original.AsSpan().StartsWith("%PDF-2.0"u8) ? "%PDF-2.0\n%\xE2\xE3\xCF\xD3\n"u8 :
            "%PDF-1.7\n%\xE2\xE3\xCF\xD3\n"u8);
        offsets[linear]=output.Count;
        Num(linear); Put(" 0 obj\n<< /Linearized 1 /L "); int length=Slot();
        Put(" /H ["); int hintAt=Slot(); Put(" "); int hintSize=Slot();
        Put("] /O "); Num(hint+1); Put(" /E "); int end=Slot();
        Put(" /N "); Num(pages.Count); Put(" /T "); int zero=Slot(); Put(" >>\nendobj\n");
        int front=output.Count;
        Put("xref\n"); Num(linear); Put(" "); Num(size-linear); Put("\n");
        int table=output.Count;
        for (int n=linear;n<size;n++) output.Raw("0000000000 00000 n \n"u8);
        Put("trailer\n<< /Size "); Num(size); Put(" /Root "); output.Value(root);
        if (info!=null) { Put(" /Info "); output.Value(info); }
        Identifier();
        Put(" /Prev "); int prev=Slot();
        Put(" >>\nstartxref\n0\n%%EOF\n");
        Object(root.Id);
        foreach (int id in frontIds) Object(id);

        // Reserve the exact hint extent using fixed-width columns. Offsets in
        // hint data exclude the entire hint stream object itself.
        offsets[hint]=output.Count;
        Patch(hintAt,output.Count);
        int members=sharedIndex.Count;
        int split=checked(36+16*pages.Count+4*links.Sum(a=>a.Length));
        int outlineAt=checked(split+24+4*members+(members+7)/8);
        int extent=outlineAt+(outlines.Count==0 ? 0 : 16);
        Num(hint); Put(" 0 obj\n<< /S "); Num(split);
        if (outlines.Count>0) { Put(" /O "); Num(outlineAt); }
        Put(" /Length "); Num(extent); Put(" >>\nstream\n");
        int start=output.Count;
        output.Raw(new byte[extent]);
        Put("\nendstream\nendobj\n");
        int skip=output.Count-offsets[hint];
        Patch(hintSize,skip);
        foreach (int id in first) Object(id);
        Patch(end,output.Count);
        foreach (int id in tail) Object(id);
        Patch(prev,output.Count);
        Put("xref\n0 "); Num(linear); Patch(zero,output.Count);
        Put("\n0000000000 65535 f \n");
        for (int n=1;n<linear;n++) { output.Number(offsets[n],true); output.Raw(" 00000 n \n"u8); }
        Put("trailer\n<< /Size "); Num(linear); Identifier();
        Put(" >>\nstartxref\n"); Num(front); Put("\n%%EOF\n");
        Patch(length,output.Count);
        for (int n=linear;n<size;n++) Patch(table+20*(n-linear),offsets[n]);

        var bytesOut=buffer.GetBuffer();
        int cursor=start;
        void Short(int value)
        {
            BinaryPrimitives.WriteUInt16BigEndian(bytesOut.AsSpan(cursor),checked((ushort)value));
            cursor+=2;
        }
        void Long(int value)
        {
            BinaryPrimitives.WriteInt32BigEndian(bytesOut.AsSpan(cursor),value);
            cursor+=4;
        }
        var sizes=groups.Select(g=>g.Sum(id=>lengths[id])).ToArray();
        int minSize=sizes.Min(), minCount=groups.Min(g=>g.Count);
        Long(minCount); Long(offsets[hint]); Short(32); Long(minSize); Short(32);
        Long(0); Short(0); Long(minSize); Short(32);
        Short(32); Short(32); Short(0); Short(4);
        foreach (var group in groups) Long(group.Count-minCount);
        foreach (int n in sizes) Long(n-minSize);
        foreach (var pageLinks in links) Long(pageLinks.Length);
        foreach (var pageLinks in links) foreach (int link in pageLinks) Long(link);
        foreach (int n in sizes) Long(n-minSize);
        if (cursor!=start+split) throw Invalid();
        int firstShared=shared.Length==0 ? 0 : numbers[shared[0]];
        Long(firstShared); Long(firstShared==0 ? 0 : offsets[firstShared]-skip);
        Long(first.Count); Long(members); Short(0);
        int minGroup=sharedIndex.Keys.Min(id=>lengths[id]);
        Long(minGroup); Short(32);
        foreach (int id in first.Concat(shared)) Long(lengths[id]-minGroup);
        cursor+=(members+7)/8;
        if (cursor!=start+outlineAt) throw Invalid();
        if (outlines.Count>0)
        {
            int number=numbers[outlines[0]];
            Long(number); Long(offsets[number]-skip);
            Long(outlines.Count); Long(outlines.Sum(id=>lengths[id]));
        }
        if (cursor!=start+extent) throw Invalid();
        return buffer.ToArray();
    }
}
