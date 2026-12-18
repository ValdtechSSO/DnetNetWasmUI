using Dnet.Docling;
using System.Security.Cryptography;

namespace Dnet.Pdf;

public sealed partial class PdfDocument
{
    internal sealed partial class InteractiveForm
    {
        private Control[] controlsById=[];
        private readonly Dictionary<int,string> calculations=[];
        private readonly Dictionary<int,string> validators=[];
        private readonly Dictionary<int,string> displayScripts=[];
        private enum Format { Parcel, Phone }
        private readonly Dictionary<int,Format> formats=[];
        private readonly List<int> order=[];
        internal int Calculations => calculations.Count;
        internal int Formats => formats.Count+displayScripts.Count;
        internal int Validations => validators.Count;
        internal int OtherRules { get; private set; }

        private void ReadRules(Dict form)
        {
            int budget=262144;
            string Source(object? token)
            {
                if (budget<=0 || token is not Dict action || Get(action,"/S") is not "/JavaScript" ||
                    action.ContainsKey("/Next")) return "";
                budget-=128;
                try
                {
                    var code=doc.JavaScriptSource(action);
                    return (budget-=code.Length)>=0 ? code : "";
                }
                catch (Exception e) when (e is InvalidDataException or NotSupportedException or ArgumentException)
                {
                    budget-=16384;
                    return "";
                }
            }

            var locked=controls.Where(c=>c.Locked).Select(c=>c.Id).ToHashSet();
            foreach (var c in controls.DistinctBy(c=>c.Id))
            {
                if (c.Kind is not ("text" or "multiline") || Get(fields[c.Id],"/AA") is not Dict actions) continue;
                if (actions.ContainsKey("/C"))
                {
                    calculations.Add(c.Id,Source(Get(actions,"/C")));
                    locked.Add(c.Id);
                }
                if (actions.ContainsKey("/F"))
                {
                    // Match reviewed formatters exactly, ignoring surrounding whitespace and CRLF.
                    // Never compile a regular expression or execute source supplied by the PDF.
                    string source=Source(Get(actions,"/F")).Trim().ReplaceLineEndings("\n");
                    switch (Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(source))))
                    {
                        case "5A1A18240387B73D50847681E6F18D7A5D5D666F4F25EB4F733FCB107C750FC6":
                            formats.Add(c.Id,Format.Parcel); break;
                        case "DEE795A1873C9DF2FBC744F1E651EF9333F5FBEE2094D8FDA3A0E08D45030C6A":
                            formats.Add(c.Id,Format.Phone); break;
                        default:
                            if (source.StartsWith("AFNumber_Format",StringComparison.Ordinal) ||
                                source.StartsWith("AFPercent_Format",StringComparison.Ordinal) ||
                                source.StartsWith("event.value",StringComparison.Ordinal)) displayScripts.Add(c.Id,source);
                            else OtherRules++;
                            break;
                    }
                }
                if (actions.ContainsKey("/V")) validators.Add(c.Id,Source(Get(actions,"/V")));
                if (actions.ContainsKey("/K")) OtherRules++;
            }
            for (int i=0;i<controls.Count;i++)
                if (locked.Contains(controls[i].Id)) controls[i]=controls[i] with { Locked=true };
            controlsById=controls.DistinctBy(c=>c.Id).ToArray();
            if (calculations.Count==0) return;
            var pending=calculations.Keys.ToHashSet();
            if (Get(form,"/CO") is List<object> sequence)
            {
                if (sequence.Count>65536) throw Invalid();
                foreach (var item in sequence)
                    if (doc.Resolve(item) is Dict d && ids.TryGetValue(d,out int id) && pending.Remove(id)) order.Add(id);
            }
            foreach (int id in calculations.Keys) if (pending.Contains(id)) order.Add(id);
        }

        // All results are staged before writing. Do not substitute stale inputs
        // for unresolved dependencies, cycles, private fields or ambiguous names.
        private Dictionary<int,string> Evaluate(Dictionary<int,string> changes)
        {
            if (Calculations+Formats+Validations>256 || Calculations>128 || Calculations+Formats+Validations==0) throw Invalid();
            var names=new Dictionary<string,int>(StringComparer.Ordinal);
            foreach (var c in controlsById)
                if (!names.TryAdd(c.Name,c.Id)) names[c.Name]=-1;
            var done=new HashSet<int>();
            int budget=262144;
            string Read(string name)
            {
                if (!names.TryGetValue(name,out int id) || id<0 ||
                    controlsById[id].Kind is "password" or "signature" ||
                    calculations.ContainsKey(id) && !done.Contains(id)) throw Invalid();
                string value=changes.GetValueOrDefault(id,controlsById[id].Value);
                if ((budget-=value.Length+1)<0) throw Invalid();
                return value;
            }
            foreach (int id in order)
            {
                string result=PdfReader.AcroCalculation(calculations[id],Read);
                if ((budget-=result.Length)<0) throw Invalid();
                changes.Add(id,result);
                done.Add(id);
            }
            var display=new Dictionary<int,string>();
            foreach (var (id,script) in validators)
                if (changes.TryGetValue(id,out string? input) && PdfReader.AcroCalculation(script,Read,input,true)!="true")
                    throw new ArgumentException("Rejected form value.");
            foreach (var (id,script) in displayScripts)
                if (changes.TryGetValue(id,out string? input))
                {
                    string label=PdfReader.AcroCalculation(script,Read,input);
                    if (label.Length>4096 || (budget-=label.Length)<0 || label.Contains('\0')) throw Invalid();
                    display.Add(id,label);
                }
            foreach (var (id,format) in formats)
            {
                if (!changes.TryGetValue(id,out string? value) || !value.All(char.IsAsciiDigit)) continue;
                changes[id]=format switch
                {
                    Format.Phone when value.Length==10=>$"({value[..3]}) {value[3..6]}-{value[6..]}",
                    Format.Parcel when value.Length==14=>$"{value[..2]}-{value[2..4]}-{value[4..7]}-{value[7..10]}-{value[10..]}",
                    _=>value
                };
            }
            return display;
        }

        // Work on an isolated copy. The unsigned placeholder is never a downloadable PDF.
        internal byte[] Signature(int id,byte[] cms,DateTimeOffset? claimed,bool requestStamp,byte[] token)
        {
            doc.Writable();
            if ((uint)id>=fields.Count || controlsById[id] is not { Kind:"signature",Locked:false } target ||
                controlsById.Count(c=>c.Name==target.Name)!=1 || cms.Length>32768) throw Invalid();
            var copy=Open(doc.Save());
            var session=new InteractiveForm(copy);
            if (session.controlsById[id].Name!=target.Name ||
                session.controlsById[id] is not { Kind:"signature",Locked:false }) throw Invalid();
            var field=session.fields[id];
            if (field.ContainsKey("/SV") || field.ContainsKey("/Lock")) throw Invalid();
            var slot=new SignatureSlot(32768,false,claimed);
            field["/V"]=copy.Add(slot);
            copy.Dictionary(copy.catalog["/AcroForm"])["/SigFlags"]="3";
            byte[] pdf=copy.Save();
            if (pdf.Length>32*1024*1024) throw Invalid();
            var (start,end)=slot.Prepare(pdf);
            var payload=new byte[start+pdf.Length-end];
            pdf.AsSpan(0,start).CopyTo(payload);
            pdf.AsSpan(end).CopyTo(payload.AsSpan(start));
            if (requestStamp || token.Length!=0)
            {
                if (cms.Length==0 || claimed==null || token.Length>32768) throw Invalid();
                if (token.Length!=0) cms=TimestampCms(cms,(_,_)=>token,32768);
            }
            if (cms.Length==0) return payload;
            var verified=PdfCms.Verify(cms,algorithm=>PdfCms.Hash(algorithm,payload),null,false);
            if (claimed!=null)
            {
                if (!verified.CertificateBound || verified.SigningTime) throw Invalid();
                if (requestStamp)
                {
                    if (verified.Unsigned!=null) throw Invalid();
                    return TimestampRequest(SHA256.HashData(verified.Signature));
                }
                if (verified.Unsigned!=null)
                {
                    var embedded=PdfCms.TimestampToken(verified.Unsigned);
                    if (!embedded.IsEmpty)
                        PdfCms.Verify(embedded,algorithm=>PdfCms.Hash(algorithm,verified.Signature),null,true);
                }
            }
            Encoding.ASCII.GetBytes(Convert.ToHexString(cms),pdf.AsSpan(start+1));
            return pdf;
        }
    }
}
