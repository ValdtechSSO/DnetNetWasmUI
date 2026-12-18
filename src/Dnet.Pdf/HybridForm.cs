using Dnet.Docling;

namespace Dnet.Pdf;

public sealed partial class PdfDocument
{
    internal sealed partial class InteractiveForm
    {
        private string[]? hybridPaths;

        private void BindHybrid()
        {
            if (Calculations+Formats+Validations+OtherRules!=0) throw new NotSupportedException();
            var (_,_,nodes)=PdfReader.HybridValues(doc.original,new Dictionary<string,string>());
            if (nodes.Count!=Count) throw new NotSupportedException();
            hybridPaths=new string[Count];
            foreach (var control in controlsById)
            {
                string path=control.Name;
                if (!nodes.ContainsKey(path))
                    path=string.Join(".",path.Split('.').Select(x=>x.EndsWith(']') ? x : x+"[0]"));
                if (!nodes.Remove(path,out var node) || !Compatible(control,node) ||
                    control.Value.Length!=0 && control.Value!=node.Value) throw new NotSupportedException();
                hybridPaths[control.Id]=path;
                controlsById[control.Id]=control with { Value=node.Value, Locked=control.Locked || !node.Editable || node.Calculated };
            }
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
            if (nodes.Count!=Count) throw new NotSupportedException();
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
