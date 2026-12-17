namespace Dnet.Pdf;

/// <summary>Number format for the logical page label displayed by a viewer.</summary>
public enum PdfLabelStyle
{
    /// <summary>Arabic numerals.</summary>
    Decimal,
    /// <summary>Uppercase Roman numerals.</summary>
    RomanUpper,
    /// <summary>Lowercase Roman numerals.</summary>
    RomanLower,
    /// <summary>A through Z, then AA through ZZ.</summary>
    LettersUpper,
    /// <summary>a through z, then aa through zz.</summary>
    LettersLower,
    /// <summary>Display only the prefix.</summary>
    PrefixOnly
}

/// <summary>Numbering from the zero-based PageIndex until the next range or the end of the document.</summary>
public readonly record struct PdfLabelRange(int PageIndex,PdfLabelStyle Style=PdfLabelStyle.Decimal,string Prefix="",int Start=1);

public sealed partial class PdfDocument
{
    /// <summary>Sets logical page numbers after assembling pages. The first range starts at index zero.
    /// Empty input removes custom labels so pages can be assembled again.</summary>
    public void SetPageLabels(ReadOnlySpan<PdfLabelRange> ranges)
    {
        Writable();
        if (ranges.IsEmpty) { Edit(root).Remove("/PageLabels"); return; }
        if (ranges.Length>PageCount) throw new ArgumentOutOfRangeException(nameof(ranges));
        var numbers=new List<object>(2*ranges.Length);
        int budget=1048576;
        for (int i=0;i<ranges.Length;i++)
        {
            var range=ranges[i];
            int end=i+1<ranges.Length ? ranges[i+1].PageIndex : PageCount;
            if (i==0 && range.PageIndex!=0 || end<=range.PageIndex || end>PageCount ||
                range.Prefix is not {Length:<=256} || (budget-=range.Prefix.Length)<0 ||
                range.Start<1 || range.Start>int.MaxValue-(end-range.PageIndex-1))
                throw new ArgumentException("Expected ordered page labels within the document.",nameof(ranges));
            string? style=range.Style switch
            {
                PdfLabelStyle.Decimal=>"/D",PdfLabelStyle.RomanUpper=>"/R",PdfLabelStyle.RomanLower=>"/r",
                PdfLabelStyle.LettersUpper=>"/A",PdfLabelStyle.LettersLower=>"/a",PdfLabelStyle.PrefixOnly=>null,
                _=>throw new ArgumentOutOfRangeException(nameof(ranges))
            };
            _=LabelNumber(style,range.Start+(end-range.PageIndex-1));
            var label=new Dict();
            if (style!=null) label["/S"]=style;
            if (range.Prefix.Length>0) label["/P"]=Text(range.Prefix);
            if (style!=null && range.Start!=1) label["/St"]=I(range.Start);
            numbers.Add(I(range.PageIndex));
            numbers.Add(label);
        }
        Edit(root)["/PageLabels"]=new Dict{["/Nums"]=numbers};
    }

    /// <summary>Returns the display label of every page in physical order. Without a label tree, returns 1, 2, …</summary>
    public IReadOnlyList<string> PageLabels()
    {
        if (catalog.Get("/PageLabels") is not object treeNode) return Enumerable.Range(1,PageCount).Select(I).ToArray();
        var result=new string[PageCount];
        int previous=-1,number=1;
        string prefix="";
        string? style=null;
        foreach (var (key,value) in TreePairs(treeNode,"/Nums",PageCount))
        {
            if (!int.TryParse(key as string,NumberStyles.None,CultureInfo.InvariantCulture,out int start) ||
                start<=previous || start>=PageCount || previous<0 && start!=0) throw Invalid();
            if (previous>=0) Fill(start);
            previous=start;
            var range=Dictionary(value);
            style=Resolve(range.Get("/S")) switch {null=>null,string s=>s,_=>throw Invalid()};
            prefix=range.Get("/P") is object p ? DocumentString(Resolve(p)) : "";
            if (prefix.Length>256 || !int.TryParse(Resolve(range.Get("/St")) as string ?? "1",NumberStyles.None,
                CultureInfo.InvariantCulture,out number) || number<1) throw Invalid();
        }
        if (previous<0) throw Invalid();
        Fill(PageCount);
        return result;

        void Fill(int end)
        {
            if (number>int.MaxValue-(end-previous-1)) throw Invalid();
            for (int i=previous;i<end;i++)
                result[i]=prefix+LabelNumber(style,number+(i-previous));
        }
    }

    private static string LabelNumber(string? style,int n)
    {
        switch (style)
        {
            case null: return "";
            case "/D": return I(n);
            case "/A" or "/a" when n<=26*512:
                return new string((char)((style=="/A" ? 'A' : 'a')+(n-1)%26),1+(n-1)/26);
            case "/R" or "/r" when n<=3999:
                var output=new StringBuilder();
                foreach (var (value,symbol) in RomanDigits)
                    while (n>=value) { output.Append(symbol); n-=value; }
                return style=="/R" ? output.ToString() : output.ToString().ToLowerInvariant();
            default: throw new NotSupportedException("Unsupported page number style or range.");
        }
    }

    private static readonly (int Value,string Symbol)[] RomanDigits=
        [(1000,"M"),(900,"CM"),(500,"D"),(400,"CD"),(100,"C"),(90,"XC"),(50,"L"),(40,"XL"),
         (10,"X"),(9,"IX"),(5,"V"),(4,"IV"),(1,"I")];

    // Name trees and number trees share their node layout. Treat /Limits as hints only.
    private IEnumerable<(object Key,object Value)> TreePairs(object start,string leaf,int limit)
    {
        int remaining=limit;
        var seen=new HashSet<Dict>();
        var pending=new Stack<(object Token,int Depth)>();
        pending.Push((start,0));
        while (pending.TryPop(out var entry))
        {
            var node=Dictionary(entry.Token);
            if (entry.Depth>32 || !seen.Add(node) || seen.Count>2*limit+32) throw Invalid();
            if (node.Get("/Kids") is object children)
            {
                if (Resolve(children) is not List<object> kids || node.ContainsKey(leaf) || kids.Count+pending.Count>limit) throw Invalid();
                for (int i=kids.Count-1;i>=0;i--) pending.Push((kids[i],entry.Depth+1));
                continue;
            }
            if (Resolve(node.Get(leaf)) is not List<object> pairs || pairs.Count%2!=0) throw Invalid();
            for (int i=0;i<pairs.Count;i+=2)
            {
                if (--remaining<0) throw Invalid();
                yield return (pairs[i],pairs[i+1]);
            }
        }
    }
}
