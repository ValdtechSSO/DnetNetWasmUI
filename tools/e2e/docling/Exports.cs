using System.Runtime.InteropServices.JavaScript;
using Dnet.Docling;

namespace DoclingSmoke;

public static partial class Exports
{
    [JSExport("convert")]
    public static string Convert(byte[] bytes, string name)
    {
        var document = DocumentConverter.Convert(bytes, name);
        var chunks = document.Chunk(3, 1);
        return document.ToMarkdown() + "\n---\n" + chunks.Count + "\n" + chunks[^1].Text;
    }
}
