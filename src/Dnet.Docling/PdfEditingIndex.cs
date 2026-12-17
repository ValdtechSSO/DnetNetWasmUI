using static Dnet.Docling.PdfSyntax;

namespace Dnet.Docling;

internal sealed partial class PdfReader
{
    private bool editing;
    private Dictionary<int,int>? editingGenerations;

    // Return only the synthetic widget layout created by FlowXfa. Never expose the
    // input page tree, action dictionaries or original packet bytes to the importer.
    internal static Dict XfaLayout(byte[] owned,IReadOnlyDictionary<string,string>? values,
        IReadOnlyDictionary<string,Func<string,Func<string,string>,string>>? calculations=null,ScriptHost? host=null)
    {
        var reader = new PdfReader(new PdfInput(owned)) { editing=true,xfaHandlers=calculations,scriptHost=host };
        var root = reader.Index(null);
        reader.ReadFields(root,values,importingXfa:true);
        if (reader.xfaFormulas==null || !reader.metadata.ContainsKey("xfa.layout") ||
            reader.metadata.Keys.Any(k=>k.StartsWith("xfa.invalid.",StringComparison.Ordinal) ||
                k.StartsWith("xfa.unresolved.",StringComparison.Ordinal) ||
                k.StartsWith("compatibility.xfa-",StringComparison.Ordinal)) || root.Get("/Pages") is not Dict pages)
            throw new NotSupportedException("Expected a complete dynamic XFA layout with supported calculations.");
        if (values!=null && reader.applied.Count!=values.Count)
            throw new ArgumentException("Unknown or noneditable XFA field.",nameof(values));
        return pages;
    }

    // One parser for cross-reference streams, object streams and incremental revisions.
    // The editor owns the input buffer and this index. No conversion or page painting here.
    internal static (Dictionary<int,object> Objects, Dict Catalog, object? Info, object? Id,
        int Size, int Updates, Dictionary<int,int>? Generations) EditingIndex(byte[] owned,
        Func<Dict,Dict,IPdfDecryption>? unlock=null)
    {
        var reader = new PdfReader(new PdfInput(owned)) { editing=true };
        Dict? encryption=null;
        var catalog = reader.Index(unlock==null ? null : (parameters,trailer) =>
        {
            encryption=parameters;
            return unlock(parameters,trailer);
        });
        if (unlock!=null)
        {
            if (encryption==null) throw new InvalidDataException("Expected encrypted PDF input.");
            foreach (var (id,value) in reader.objects)
                if (ReferenceEquals(value,encryption)) { reader.objects.Remove(id); break; }
        }
        if (reader.editingGenerations is { } generations)
        {
            object Normalize(object value)
            {
                if (value is Reference r)
                {
                    if (generations.GetValueOrDefault(r.Id)!=r.Generation)
                        throw new InvalidDataException("PDF generation mismatch.");
                    return new Reference(r.Id);
                }
                if (value is Dict d)
                    foreach (string key in d.Keys.ToArray()) d[key] = Normalize(d[key]);
                if (value is List<object> array)
                    for (int i=0;i<array.Count;i++) array[i] = Normalize(array[i]);
                return value;
            }
            foreach (int id in reader.objects.Keys.ToArray()) reader.objects[id] = Normalize(reader.objects[id]);
            if (reader.trailerInfo != null) reader.trailerInfo = Normalize(reader.trailerInfo);
        }
        return (reader.objects,catalog,reader.trailerInfo,reader.trailerId,reader.trailerSize,reader.updateCount,reader.editingGenerations);
    }
}
