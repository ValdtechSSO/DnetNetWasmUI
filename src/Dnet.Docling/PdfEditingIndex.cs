using static Dnet.Docling.PdfSyntax;

namespace Dnet.Docling;

internal sealed partial class PdfReader
{
    // One parser for cross-reference streams, object streams and incremental revisions.
    // The editor owns the input buffer and this index. No conversion or page painting here.
    internal static (Dictionary<int,object> Objects, Dict Catalog, object? Info, object? Id,
        int Size, int Updates) EditingIndex(byte[] owned)
    {
        var reader = new PdfReader(new PdfInput(owned));
        var catalog = reader.Index(null);
        if (reader.hasGenerations) throw new NotSupportedException("Editing nonzero PDF object generations.");
        return (reader.objects,catalog,reader.trailerInfo,reader.trailerId,reader.trailerSize,reader.updateCount);
    }
}
