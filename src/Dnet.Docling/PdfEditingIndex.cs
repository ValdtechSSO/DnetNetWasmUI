using static Dnet.Docling.PdfSyntax;

namespace Dnet.Docling;

internal sealed partial class PdfReader
{
    private bool editing;
    private Dictionary<int,int>? editingGenerations;

    // One parser for cross-reference streams, object streams and incremental revisions.
    // The editor owns the input buffer and this index. No conversion or page painting here.
    internal static (Dictionary<int,object> Objects, Dict Catalog, object? Info, object? Id,
        int Size, int Updates, bool ResetGenerations) EditingIndex(byte[] owned)
    {
        var reader = new PdfReader(new PdfInput(owned)) { editing=true };
        var catalog = reader.Index(null);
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
        return (reader.objects,catalog,reader.trailerInfo,reader.trailerId,reader.trailerSize,reader.updateCount,reader.hasGenerations);
    }
}
