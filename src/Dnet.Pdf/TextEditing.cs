using System.IO.Compression;
using Dnet.Docling;

namespace Dnet.Pdf;

public sealed partial class PdfDocument
{
    /// <summary>Replaces exact text-show operands of a WinAnsi Type 1 font in plain or Flate page streams.
    /// Leaves shared resources untouched. No reflow or removal of historical copies is implied.</summary>
    public int ReplaceText(int index,string before,string after) => Replace(index,before,after,true);

    /// <summary>Replaces all non-overlapping Latin-1 occurrences within WinAnsi Tj and quote strings or across
    /// adjacent Tj and TJ operators in the same stream and text object. Retains kerning numbers.
    /// No layout adjustment or redaction is performed.</summary>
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
            var run = new List<(string Token,int Start,int End)>();
            while (true)
            {
                int start = syntax.Position;
                string token = syntax.Next();
                if (token.Length == 0) { ReplaceArray(run); break; }
                if (!exact && text && supported && token.StartsWith('('))
                {
                    int end=syntax.Position;
                    if (syntax.Next()=="Tj")
                    {
                        if (run.Count>=65536) throw Invalid();
                        run.Add((token,start,end));
                        continue;
                    }
                    syntax.Position=end;
                }
                if (token == "BI") throw new NotSupportedException("Inline images require a dedicated content editor.");
                if (token == "BT") { text = true; supported = false; }
                if (token is "ET" or "Q") supported = false;
                if (token == "ET") text = false;
                if (text && token == "Tf")
                    supported = Resolve(fonts.Get(older)) is Dict font && (font.Get("/Subtype") is "/Type1" || !exact && font.Get("/Subtype") is "/TrueType") &&
                        font.Get("/Encoding") is "/WinAnsiEncoding" && !font.ContainsKey("/ToUnicode");
                if (text && supported && !exact && token=="[")
                {
                    // Keep the byte positions of strings. Never interpret non-TJ arrays as display text.
                    int restore = syntax.Position;
                    int checkpoint=run.Count;
                    bool show=false;
                    while (true)
                    {
                        int at = syntax.Position;
                        string part = syntax.Next();
                        if (part=="]")
                        {
                            if (syntax.Next()=="TJ")
                            {
                                show=true;
                            }
                            break;
                        }
                        if (part.StartsWith('('))
                        {
                            if (run.Count>=65536) throw Invalid();
                            run.Add((part,at,syntax.Position));
                        }
                        else if (!double.TryParse(part,NumberStyles.Float,CultureInfo.InvariantCulture,out _)) break;
                    }
                    if (show) continue;
                    run.RemoveRange(checkpoint,run.Count-checkpoint);
                    syntax.Position=restore;
                }
                // A positioning, font or graphics operator always ends the contiguous run.
                if (run.Count!=0) { ReplaceArray(run); run.Clear(); }
                if (text && supported && (exact && token=="Tj" || !exact && token is "'" or "\""))
                    ReplaceString(previous,tokenStart,tokenEnd);
                older = previous;
                previous = token;
                tokenStart = start;
                tokenEnd = syntax.Position;
            }
            void ReplaceArray(List<(string Token,int Start,int End)> items)
            {
                if (items.Count==0) return;
                if (items.Count==1)
                {
                    var item=items[0];
                    ReplaceString(item.Token,item.Start,item.End);
                    return;
                }
                var joined=new StringBuilder();
                foreach (var item in items) joined.Append(item.Token,1,item.Token.Length-1);
                string value=joined.ToString();
                int hits=value.AsSpan().Count(before.AsSpan());
                if (hits==0) return;
                if (2*(value.Length+(long)hits*(after.Length-before.Length))>16*1024*1024-output) throw Invalid();
                count+=hits;
                int nextHit=value.IndexOf(before,StringComparison.Ordinal), position=0, skipTo=0;
                foreach (var item in items)
                {
                    int limit=position+item.Token.Length-1;
                    int at=Math.Max(position,skipTo);
                    var part=new StringBuilder();
                    while (nextHit>=0 && nextHit<limit)
                    {
                        part.Append(value,at,nextHit-at).Append(after);
                        skipTo=at=nextHit+before.Length;
                        nextHit=value.IndexOf(before,at,StringComparison.Ordinal);
                    }
                    if (at<limit) part.Append(value,at,limit-at);
                    string updated=part.ToString();
                    if (!item.Token.AsSpan(1).SequenceEqual(updated)) Emit(updated,item.Start,item.End);
                    position=limit;
                }
            }

            void ReplaceString(string operand,int start,int end)
            {
                if (!operand.StartsWith('(')) return;
                var value = operand.AsSpan(1);
                int hits = exact ? (value.SequenceEqual(before) ? 1 : 0) : value.Count(before.AsSpan());
                if (hits==0) return;
                long length = value.Length+(long)hits*(after.Length-before.Length);
                if (length>32766 || 2*length+2 > 16*1024*1024-output) throw Invalid();
                count+=hits;
                Emit(exact ? after : value.ToString().Replace(before,after,StringComparison.Ordinal),start,end);
            }
            void Emit(string value,int start,int end)
            {
                if (value.Length>32766 || 2*value.Length+2>16*1024*1024-output) throw Invalid();
                string replacement = "<"+Latin(value)+">";
                output+=replacement.Length;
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
