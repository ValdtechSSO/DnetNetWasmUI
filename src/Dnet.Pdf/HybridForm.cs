using Dnet.Docling;

namespace Dnet.Pdf;

public sealed partial class PdfDocument
{
    /// <summary>Updates an unsigned hybrid form using a caller-reviewed map from unique AcroForm
    /// field names to exact indexed XFA template paths. Values are keyed by AcroForm name.
    /// Requires complete one-to-one mapping, compatible types and consistent existing values.</summary>
    public byte[] FillHybrid(IReadOnlyDictionary<string,string> bindings,IReadOnlyDictionary<string,string> values,
        byte[]? trueType=null)
    {
        ArgumentNullException.ThrowIfNull(bindings);
        ArgumentNullException.ThrowIfNull(values);
        if (bindings.Count is <1 or >4096 || values.Count<1 || values.Count>bindings.Count) throw Invalid();
        var copy=Open(Save());
        var form=new InteractiveForm(copy,true,new Dictionary<string,string>(bindings,StringComparer.Ordinal));
        return form.ApplyNamed(values,trueType);
    }

    internal sealed partial class InteractiveForm
    {
        private string[]? hybridPaths;
        private int hybridCount;

        internal byte[] ApplyNamed(IReadOnlyDictionary<string,string> values,byte[]? font)
        {
            if (hybridPaths==null) throw new NotSupportedException("Expected a mapped hybrid form.");
            var ids=controlsById.ToDictionary(c=>c.Name,c=>c.Id,StringComparer.Ordinal);
            return Apply(values.ToDictionary(e=>ids[e.Key],e=>e.Value),font);
        }

        private void BindHybrid(IReadOnlyDictionary<string,string>? bindings)
        {
            if (Calculations+Formats+Validations+OtherRules!=0) throw new NotSupportedException();
            var (_,_,nodes)=PdfReader.HybridValues(doc.original,new Dictionary<string,string>());
            hybridCount=nodes.Count;
            // Each template path and each bound data path must identify a single
            // widget. Never treat a missing index on a repeated leaf as "first".
            var steps=new Dictionary<(int,string),int>();
            var targets=new Dictionary<int,string?>();
            foreach (var (path,field) in nodes)
            {
                Add(path,path);
                if (field.Binding!=path) Add(field.Binding,path);
            }
            void Add(string alias,string path)
            {
                int parent=0;
                foreach (string step in alias.Split('.'))
                {
                    if (!steps.TryGetValue((parent,step),out int id))
                        steps.Add((parent,step),id=steps.Count+1);
                    int index=step.LastIndexOf('[');
                    if (index>0 && step.EndsWith(']'))
                    {
                        var key=(parent,step[..index]);
                        if (!steps.TryAdd(key,id) && steps[key]!=id) steps[key]=-1;
                    }
                    parent=id;
                }
                if (!targets.TryAdd(parent,path) && targets[parent]!=path) targets[parent]=null;
            }
            if (bindings!=null && (bindings.Count!=Count || controlsById.Select(c=>c.Name).Distinct().Count()!=Count))
                throw new NotSupportedException("Each hybrid control needs a unique mapping.");
            hybridPaths=new string[Count];
            foreach (var control in controlsById)
            {
                string? path;
                if (bindings!=null)
                {
                    if (!bindings.TryGetValue(control.Name,out path)) throw new NotSupportedException();
                }
                else
                {
                    int id=0;
                    foreach (string step in control.Name.Split('.'))
                        if (!steps.TryGetValue((id,step),out id) || id<0) throw new NotSupportedException();
                    if (!targets.TryGetValue(id,out path)) throw new NotSupportedException();
                }
                if (path==null || !nodes.Remove(path,out var node) || !Compatible(control,node) ||
                    control.Value.Length!=0 && control.Value!=node.Value) throw new NotSupportedException();
                hybridPaths[control.Id]=path;
                controlsById[control.Id]=control with { Value=node.Value, Locked=control.Locked || !node.Editable || node.Calculated };
            }
            // Derived dataset-only values are written by UpdateDatasets.
            if (nodes.Values.Any(node=>!node.Calculated)) throw new NotSupportedException();
            for (int i=0;i<controls.Count;i++)
            {
                var control=controls[i];
                var field=controlsById[control.Id];
                controls[i]=control with { Value=field.Value, Locked=field.Locked };
            }

            static bool Compatible(Control c,PdfReader.HybridField node) => c.Kind switch
            {
                "text" or "multiline"=>node.Type=="/Tx",
                "choice" or "combo"=>node.Type=="/Ch",
                "checkbox"=>node.Type=="/Btn" && c.On=="Yes",
                _=>false
            };
        }

        private void UpdateHybrid(Dictionary<int,string> changes)
        {
            var edits=changes.ToDictionary(p=>hybridPaths![p.Key],p=>p.Value);
            var (id,packet,nodes)=PdfReader.HybridValues(doc.original,edits);
            if (nodes.Count!=hybridCount) throw new NotSupportedException();
            foreach (var control in controlsById)
            {
                if (!nodes.TryGetValue(hybridPaths![control.Id],out var node)) throw new NotSupportedException();
                if (node.Calculated || changes.ContainsKey(control.Id)) changes[control.Id]=node.Value;
                else if (node.Value!=control.Value) throw new NotSupportedException();
            }
            var stream=doc.Dictionary(new Reference(id));
            stream.Remove("/Filter");
            stream.Remove("/DecodeParms");
            stream["/Length"]=I(packet.Length);
            doc.data[stream]=packet;
        }
    }
}
