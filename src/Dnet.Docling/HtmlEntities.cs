using System.IO.Compression;
using System.Net;
using System.Text;

namespace Dnet.Docling;

internal static partial class HtmlEntities
{
    private static readonly Lazy<Dictionary<string,string>> Names = new(Load);

    private static Dictionary<string,string> Load()
    {
        using var data = new MemoryStream(Convert.FromBase64String(Data));
        using var compressed = new ZLibStream(data,CompressionMode.Decompress);
        using var reader = new StreamReader(compressed,Encoding.UTF8);
        var names = new Dictionary<string,string>(StringComparer.Ordinal);
        foreach (var item in reader.ReadToEnd().Split('\0',StringSplitOptions.RemoveEmptyEntries))
        {
            int split = item.IndexOf('=');
            names.Add(item[..split],item[(split+1)..]);
        }
        return names;
    }

    internal static string Decode(string text)
    {
        int at = text.IndexOf('&');
        if (at < 0) return text;
        int from = 0;
        var output = new StringBuilder();
        while (at >= 0)
        {
            int end = text.IndexOf(';',at,Math.Min(40,text.Length-at));
            if (end > at+1)
            {
                string key = text[(at+1)..end];
                string? value = key.StartsWith('#') ? WebUtility.HtmlDecode(text[at..(end+1)]).Replace('\0','\uFFFD') :
                    Names.Value.GetValueOrDefault(key);
                if (value != null)
                {
                    output.Append(text,from,at-from).Append(value);
                    from = end+1;
                    at = end;
                }
            }
            at = text.IndexOf('&',at+1);
        }
        return output.Append(text,from,text.Length-from).ToString();
    }
}
