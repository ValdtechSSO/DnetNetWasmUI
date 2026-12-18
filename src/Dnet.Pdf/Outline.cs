namespace Dnet.Pdf;

/// <summary>One bookmark in reading order. Depth zero denotes a top-level entry. PageIndex is zero-based.</summary>
public readonly record struct PdfOutlineItem(string Title,int PageIndex,int Depth=0,bool Expanded=true);

public sealed partial class PdfDocument
{
    /// <summary>Replaces the outline with a hierarchy of fit-page destinations. Empty input removes it.
    /// Depth may increase by one at a time. Closed branches keep their descendants.</summary>
    public void SetOutline(ReadOnlySpan<PdfOutlineItem> entries)
    {
        Writable();
        if (entries.IsEmpty) { Edit(root).Remove("/Outlines"); return; }
        if (entries.Length>10000 || next+entries.Length>MaxObjects) throw Invalid();
        var nodes=new Dict[entries.Length+1];
        var counts=new int[nodes.Length];
        var parents=new int[nodes.Length];
        var path=new int[33];
        nodes[0]=new Dict { ["/Type"]="/Outlines" };
        int budget=1048576,depth=-1;
        // Reserve consecutive IDs logically. Publish only after validating the entire input.
        Reference Id(int i)=>new(next+i);
        for (int i=1;i<nodes.Length;i++)
        {
            var entry=entries[i-1];
            if (entry.Depth<0 || entry.Depth>=32 || entry.Depth>depth+1 ||
                (uint)entry.PageIndex>=PageCount || string.IsNullOrWhiteSpace(entry.Title) ||
                (budget-=entry.Title.Length)<0) throw new ArgumentException("Invalid bookmark hierarchy.",nameof(entries));
            depth=entry.Depth;
            int parent=parents[i]=path[depth];
            path[depth+1]=i;
            var node=nodes[i]=new Dict
            {
                ["/Title"]=Text(entry.Title),["/Parent"]=Id(parent),
                ["/Dest"]=new List<object>{pages[entry.PageIndex],"/Fit"}
            };
            if (nodes[parent].Get("/Last") is Reference previous)
            {
                nodes[previous.Id-next]["/Next"]=Id(i);
                node["/Prev"]=previous;
            }
            else nodes[parent]["/First"]=Id(i);
            nodes[parent]["/Last"]=Id(i);
        }
        for (int i=nodes.Length-1;i>0;i--)
        {
            bool open=entries[i-1].Expanded;
            if (counts[i]>0) nodes[i]["/Count"]=I(open ? counts[i] : -counts[i]);
            counts[parents[i]]+=1+(open ? counts[i] : 0);
        }
        nodes[0]["/Count"]=I(counts[0]);
        var outline=Id(0);
        foreach (var node in nodes) Add(node);
        Edit(root)["/Outlines"]=outline;
    }

    /// <summary>Reads bookmarks in depth-first order, including closed branches. Supports explicit and named
    /// local destinations and local GoTo actions. Does not execute actions or preserve zoom settings.</summary>
    public IReadOnlyList<PdfOutlineItem> ReadOutline()
    {
        if (catalog.Get("/Outlines") is not object rootNode) return [];
        var indices=pages.Select((page,i)=>(page,i)).ToDictionary(x=>x.page,x=>x.i);
        var visited=new HashSet<Dict>();
        var result=new List<PdfOutlineItem>();
        int budget=1048576;
        Dictionary<string,object>? destinations=null;
        Visit(rootNode,0);
        return result;

        object? Destination(object? token)
        {
            var value=Resolve(token);
            if (value is string key)
            {
                if (key.StartsWith('/') && catalog.Get("/Dests") is object legacy)
                    value=Resolve(Dictionary(legacy).Get(key));
                else if (key.StartsWith('(') && catalog.Get("/Names") is object names &&
                    Dictionary(names).Get("/Dests") is object destTree)
                {
                    if (destinations==null)
                    {
                        destinations=new(StringComparer.Ordinal);
                        int nameBudget=1048576;
                        foreach (var (name,target) in TreePairs(destTree,"/Names",10000))
                            if (name is not string raw || !raw.StartsWith('(') || (nameBudget-=raw.Length)<0 ||
                                !destinations.TryAdd(raw,target)) throw Invalid();
                    }
                    value=Resolve(destinations.GetValueOrDefault(key));
                }
            }
            return value is Dict dict ? Resolve(dict.Get("/D")) : value;
        }

        void Visit(object parent,int depth)
        {
            var branch=Dictionary(parent);
            object? previous=null;
            for (object? item=branch.Get("/First");item!=null;)
            {
                var node=Dictionary(item);
                if (depth>=32 || !visited.Add(node) || visited.Count>10000 ||
                    !Equals(node.Get("/Parent"),parent) || !Equals(node.Get("/Prev"),previous)) throw Invalid();
                string title=DocumentString(Resolve(node.Get("/Title")));
                if ((budget-=title.Length)<0) throw Invalid();
                object? destination=node.Get("/Dest");
                if (destination==null && Resolve(node.Get("/A")) is Dict action && action.Get("/S") is "/GoTo")
                    destination=action.Get("/D");
                if (Destination(destination) is not List<object> {Count:>=2} target || target[0] is not Reference page ||
                    !indices.TryGetValue(page,out int index)) throw new NotSupportedException("Expected a local page destination.");
                if (!int.TryParse(Resolve(node.Get("/Count")) as string ?? "0",NumberStyles.Integer,
                    CultureInfo.InvariantCulture,out int count)) throw Invalid();
                result.Add(new(title,index,depth,count>=0));
                Visit(item,depth+1);
                previous=item;
                item=node.Get("/Next");
            }
            if (!Equals(previous,branch.Get("/Last"))) throw Invalid();
        }
    }
}
