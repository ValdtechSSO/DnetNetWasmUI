using System.Text;

namespace Dnet.Docling;

internal static partial class WordReader
{
    // Keep repeating page text out of logical extraction and chunks. Wait for
    // pagination to finish so NUMPAGES and SECTIONPAGES have stable values.
    private static void RenderPageText(Package file,Part[] sections,List<int> owners,Dictionary<string,string> links,
        Dictionary<string,Part> parts,Dictionary<(string Kind,string Id),int> references,string family,bool evenOdd)
    {
        int work = 2_000_000;
        var notes = new Dictionary<int,List<(string Id,Part Paragraph)>>();
        foreach (string kind in new[] { "footnote","endnote" })
        {
            if (!parts.TryGetValue("word/"+kind+"s.xml",out var tree)) continue;
            foreach (var item in tree.All(kind))
            {
                string id = item.Attr("id");
                if (!references.TryGetValue((kind,id),out int number)) continue;
                if (kind == "endnote") number = file.Pages.Count;
                if (!notes.TryGetValue(number,out var list)) notes[number] = list = [];
                bool first = true;
                foreach (var paragraph in item.All("p"))
                {
                    list.Add((first ? id+" " : "",paragraph));
                    first = false;
                }
            }
        }

        var bodyBottom = new double[file.Pages.Count];
        foreach (var block in file.Blocks)
            if (block.PageNumber is int n && n > 0 && n <= bodyBottom.Length && block.Box is { } box)
                bodyBottom[n-1] = Math.Max(bodyBottom[n-1],box.Bottom);

        var totals = new int[sections.Length];
        foreach (int index in owners) totals[index]++;
        var selected = new Dictionary<(string Kind,string Type),Part>();
        int section = -1, pageNumber = 0, firstPage = 0;
        string? format = null;
        for (int i = 0; i < owners.Count; i++)
        {
            pageNumber++;
            while (section < owners[i])
            {
                var layout = sections[++section];
                firstPage = i;
                foreach (var reference in layout.Children)
                {
                    if (reference.Name is not ("headerReference" or "footerReference")) continue;
                    string kind = reference.Name == "headerReference" ? "header" : "footer";
                    var key = (kind,reference.Attr("type") is "first" or "even" ? reference.Attr("type") : "default");
                    if (links.TryGetValue(reference.Attr("id"),out var path) &&
                        path.StartsWith("word/"+kind,StringComparison.Ordinal) && parts.TryGetValue(path,out var value))
                        selected[key] = value;
                    else selected.Remove(key);
                }
                var numbering = layout.Child("pgNumType");
                if (int.TryParse(numbering?.Attr("start"),out int start) && start is >= 0 and <= 1000000) pageNumber = start;
                if (numbering?.Attr("fmt") is { Length: > 0 } fmt) format = fmt;
            }
            var page = file.Pages[i];
            var props = sections[section];
            var margins = props.Child("pgMar");
            double Margin(string key,int fallback) => int.TryParse(margins?.Attr(key),out int twips) && twips >= 0 ? twips/20d : fallback;
            double left = Margin("left",72), right = page.Width-Margin("right",72);
            if (right <= left) continue;
            bool first = i == firstPage && props.Child("titlePg") is { } title && title.Attr("val") is not ("false" or "0" or "off");
            string type = first ? "first" : evenOdd && pageNumber%2 == 0 ? "even" : "default";
            var words = new List<DocumentWord>();
            if (selected.TryGetValue(("header",type),out var header))
                Place(header.All("p").Select(p=>("",p)),Margin("header",36),false);
            if (selected.TryGetValue(("footer",type),out var footer))
                Place(footer.All("p").Select(p=>("",p)),page.Height-Margin("footer",36),true);
            if (notes.TryGetValue(i+1,out var items)) Place(items,page.Height-Margin("bottom",72),true,true);
            if (words.Count != 0) file.Pages[i] = page with { ArtifactWords = words.AsReadOnly() };

            string? Field(string instruction)
            {
                if ((work -= instruction.Length) < 0) throw new InvalidDataException("Word field limit.");
                var tokens = instruction.Split([' ','\t'],StringSplitOptions.RemoveEmptyEntries);
                if (tokens.Length == 0) return null;
                string? style = tokens[0].Equals("PAGE",StringComparison.OrdinalIgnoreCase) ? format : null;
                for (int k = 1; k+1 < tokens.Length; k++)
                    if (tokens[k] == "\\*") style = tokens[k+1] switch
                    {
                        "ROMAN" => "upperRoman", "roman" => "lowerRoman", "ALPHABETIC" => "upperLetter",
                        "alphabetic" => "lowerLetter", "Arabic" => "decimal", _ => style
                    };
                return tokens[0].ToUpperInvariant() switch
                {
                    "PAGE" => Label(pageNumber,style),
                    "NUMPAGES" => Label(file.Pages.Count,style),
                    "SECTION" => Label(section+1,style),
                    "SECTIONPAGES" => Label(totals[section],style),
                    _ => null
                };
            }

            void Place(IEnumerable<(string Prefix,Part Paragraph)> paragraphs,double edge,bool upwards,bool isNote = false)
            {
                var lines = new List<(string Text,OfficeLayout.Face Face,DocumentTextStyle Style,string? Align)>();
                double height = 0;
                foreach (var (prefix,p) in paragraphs)
                {
                    var value = new StringBuilder(prefix);
                    var instruction = new StringBuilder();
                    bool skip = false;
                    void Visit(Part node)
                    {
                        if ((work -= 1+node.Value.Length) < 0) throw new InvalidDataException("Word page text limit.");
                        switch (node.Name)
                        {
                            case "fldSimple" when Field(node.Attr("instr")) is { } resolved:
                                value.Append(resolved);
                                return;
                            case "fldChar":
                                if (node.Attr("fldCharType") == "begin") instruction.Clear();
                                if (node.Attr("fldCharType") == "separate" && Field(instruction.ToString()) is { } result)
                                {
                                    value.Append(result);
                                    skip = true;
                                }
                                if (node.Attr("fldCharType") == "end") skip = false;
                                return;
                            case "instrText": instruction.Append(node.Text()); break;
                            case "t" when !skip: value.Append(node.Text()); break;
                            case "tab" when !skip: value.Append(' '); break;
                            case "br" when !skip: value.Append('\n'); break;
                        }
                        foreach (var child in node.Children) Visit(child);
                    }
                    Visit(p);
                    if (value.Length == 0) continue;
                    var run = p.All("r").FirstOrDefault()?.Child("rPr");
                    double size = int.TryParse(run?.Child("sz")?.Attr("val"),out int half) && half is > 0 and <= 400 ? half/2d : 10;
                    string font = run?.Child("rFonts")?.Attr("ascii") is { Length: > 0 } faceName ? faceName : family;
                    var face = file.Layout.Resolve(font,run?.Child("b") != null,run?.Child("i") != null);
                    foreach (string line in face.Wrap(value.ToString(),right-left,size,128))
                    {
                        lines.Add((line,face,new(font,size,0),p.Child("pPr")?.Child("jc")?.Attr("val")));
                        height += size;
                    }
                }
                double y = upwards ? edge-height : edge;
                if (isNote && y < bodyBottom[i]) file.Layout.Warn("word-note-overflow");
                foreach (var (text,face,style,alignment) in lines)
                {
                    double size = style.Size;
                    if (y >= 0 && y+size <= page.Height && text.Length != 0)
                    {
                        var glyphs = face.Shape(text);
                        double width = Math.Min(right-left,glyphs == null ? face.Measure(text,size) : glyphs.Sum(g=>g.Advance)*size);
                        double x = alignment switch { "center" => (left+right-width)/2, "right" or "end" => right-width, _ => left };
                        if (width > 0) words.Add(new(text,new(x,y,x+width,y+size))
                            { Style = style, Glyphs = OfficeLayout.Face.Place(glyphs,x,y,size,width,0) });
                    }
                    else if (text.Length != 0) file.Layout.Warn("text-clipped");
                    y += size;
                }
            }
        }
    }
}
