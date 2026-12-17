using System.IO.Compression;
using Dnet.Docling;

namespace Dnet.Pdf;

public sealed partial class PdfDocument
{
    /// <summary>Replaces exact text-show operands of a WinAnsi Type 1 font in plain or Flate page streams.
    /// Leaves shared resources untouched. No reflow or removal of historical copies is implied.</summary>
    public int ReplaceText(int index,string before,string after) => Replace(index,before,after,true);

    /// <summary>Replaces all non-overlapping Latin-1 occurrences within individual WinAnsi Tj, TJ or quote strings.
    /// No cross-operand matching, layout adjustment or redaction is performed.</summary>
    public int ReplaceOccurrences(int index,string before,string after) => Replace(index,before,after,false);

    private int Replace(int index,string before,string after,bool exact)
    {
        Writable();
        ArgumentException.ThrowIfNullOrEmpty(before);
        _ = Latin(before);
        _ = Latin(after);
        var page = Dictionary(pages[index]);
        if (Inherited(page,"/Resources") is not object scope || Resolve(Dictionary(scope).Get("/Font")) is not Dict fonts)
            return 0;
        var originalEntry = page.Get("/Contents");
        if (originalEntry == null) return 0;
        List<object> parts = Resolve(originalEntry) is List<object> streams ? [..streams] : [originalEntry];
        var edits = new List<(int Index,byte[] Data)>();
        int count = 0, budget = 16*1024*1024, output = 0;
        for (int i=0;i<parts.Count;i++)
        {
            var stream = Dictionary(parts[i]);
            string source = Decode(stream,ref budget);
            var syntax = new PdfSyntax(source) { Editing=true };
            int copied = 0, tokenStart = 0, tokenEnd = 0;
            string previous = "", older = "";
            bool text = false, supported = false;
            StringBuilder? edited = null;
            while (true)
            {
                int start = syntax.Position;
                string token = syntax.Next();
                if (token.Length == 0) break;
                if (token == "BI") throw new NotSupportedException("Inline images require a dedicated content editor.");
                if (token == "BT") { text = true; supported = false; }
                if (token is "ET" or "Q") supported = false;
                if (token == "ET") text = false;
                if (text && token == "Tf")
                    supported = Resolve(fonts.Get(older)) is Dict font && (font.Get("/Subtype") is "/Type1" || !exact && font.Get("/Subtype") is "/TrueType") &&
                        font.Get("/Encoding") is "/WinAnsiEncoding" && !font.ContainsKey("/ToUnicode");
                if (text && supported && !exact && token=="[")
                {
                    // Rewrite individual TJ strings only. Leave positioning adjustments and other arrays intact.
                    int restore = syntax.Position;
                    var strings = new List<(string Token,int Start,int End)>();
                    while (true)
                    {
                        int at = syntax.Position;
                        string part = syntax.Next();
                        if (part=="]")
                        {
                            if (syntax.Next()=="TJ")
                            {
                                foreach (var item in strings) ReplaceString(item.Token,item.Start,item.End);
                                restore=syntax.Position;
                            }
                            break;
                        }
                        if (part.StartsWith('('))
                        {
                            if (strings.Count>=65536) throw Invalid();
                            strings.Add((part,at,syntax.Position));
                        }
                        else if (!double.TryParse(part,NumberStyles.Float,CultureInfo.InvariantCulture,out _)) break;
                    }
                    syntax.Position=restore;
                }
                if (text && supported && (token=="Tj" || !exact && token is "'" or "\""))
                    ReplaceString(previous,tokenStart,tokenEnd);
                older = previous;
                previous = token;
                tokenStart = start;
                tokenEnd = syntax.Position;
            }
            void ReplaceString(string operand,int start,int end)
            {
                if (!operand.StartsWith('(')) return;
                var value = operand.AsSpan(1);
                int hits = exact ? (value.SequenceEqual(before) ? 1 : 0) : value.Count(before.AsSpan());
                if (hits==0) return;
                long length = value.Length+(long)hits*(after.Length-before.Length);
                if (length>32766 || 2*length+2 > 16*1024*1024-output) throw Invalid();
                string replacement = "<"+Latin(exact ? after : value.ToString().Replace(before,after,StringComparison.Ordinal))+">";
                output += replacement.Length;
                count+=hits;
                edited ??= new StringBuilder();
                edited.Append(source,copied,start-copied).Append(' ').Append(replacement);
                copied=end;
            }
            if (edited == null) continue;
            edited.Append(source,copied,source.Length-copied);
            edits.Add((i,Encoding.Latin1.GetBytes(edited.ToString())));
        }
        if (count == 0) return 0;
        if (next+edits.Count-1 > MaxObjects || addedBytes+edits.Sum(e=>(long)e.Data.Length)>MaxBytes) throw Invalid();
        foreach (var (position,bytes) in edits)
        {
            var dict = Copy(Dictionary(parts[position]));
            dict.Remove("/Filter");
            dict.Remove("/DecodeParms");
            parts[position] = StreamObject(dict,bytes);
        }
        Edit(pages[index])["/Contents"] = parts;
        commands[pages[index].Id] = parts;
        return count;
    }

    private string Decode(Dict dict,ref int budget)
    {
        if (dict.ContainsKey("/F") || dict.ContainsKey("/DecodeParms")) throw new NotSupportedException("External or parameterized content.");
        var bytes = Bytes(dict);
        if (dict.Get("/Filter") is null)
        {
            if ((budget-=bytes.Length)<0) throw Invalid();
            return Encoding.Latin1.GetString(bytes.Span);
        }
        if (dict.Get("/Filter") is not "/FlateDecode" || bytes.Length>16*1024*1024)
            throw new NotSupportedException("Expected unfiltered or Flate content.");
        using var source = new MemoryStream(bytes.ToArray(),false);
        using var z = new ZLibStream(source,CompressionMode.Decompress);
        using var expanded = new MemoryStream();
        Span<byte> block = stackalloc byte[4096];
        int n;
        while ((n=z.Read(block))>0)
        {
            if ((budget-=n)<0) throw Invalid();
            expanded.Write(block[..n]);
        }
        return Encoding.Latin1.GetString(expanded.GetBuffer(),0,(int)expanded.Length);
    }
}
