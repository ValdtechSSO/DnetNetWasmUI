using System.Text;

namespace Dnet.Docling;

internal static partial class WordReader
{
    // Geometry belongs to a physical page, including all its columns. Commit
    // references only when the line or indivisible table group fits.
    private sealed class PageText(Package file,Part[] sections,Dictionary<string,string> links,
        Dictionary<string,Part> parts,string family,Func<string,string,string,Part?> inherited,
        Func<Part?,string,string> familyName,Part settings,Part? defaultSpacing,Func<Part?,double,double> noteHeight)
    {
        private sealed record Line(string Text,OfficeLayout.Face Face,DocumentTextStyle Style,string? Align)
        {
            public FieldSource? Fields { get; init; }
            public int Index { get; init; }
            public bool Endnote { get; init; }
            public double Advance { get; init; } = Style.Size;
            public string? TabMark { get; init; }
            public double TabWidth { get; init; }
            public string? Leader { get; init; }
        }
        private sealed record FieldSource(Part Paragraph,string Prefix,int Count);

        private sealed class Band(int section,int number,string? format,double left,double right,double top,double bottom)
        {
            public readonly int Section = section, Number = number;
            public readonly string? Format = format;
            public readonly double Left = left, Right = right;
            public double Top = top, Bottom = bottom, BodyEnd = top, Reserved;
            public Part? Header, Footer;
            public double HeaderEdge, FooterEdge, FootHeight, Gap, Separator;
            public double Used => Reserved+(FootHeight > 0 ? Separator : 0);
            public int Columns = 1;
            public int NextMark;
            public double ColumnWidth => (Right-Left-(Columns-1)*Gap)/Columns;
            public readonly List<Line> Notes = [];
        }

        private readonly bool separator = parts.TryGetValue("word/footnotes.xml",out var notes) &&
            notes.All("footnote").Any(n=>n.Attr("type") == "separator" && n.All("separator").Any());
        private readonly double tab = int.TryParse(settings.All("defaultTabStop").FirstOrDefault()?.Attr("val"),out int twips) &&
            twips > 0 ? twips/20d : 36;
        private readonly bool evenOdd = Enabled(settings.All("evenAndOddHeaders").FirstOrDefault());
        private readonly Dictionary<(string Kind,string Id),string> labels = [];
        private readonly Dictionary<string,(int Section,int Next)> counters = [];
        private readonly Dictionary<string,(int Start,string Format)> pageNumbers = [];
        private readonly Part? footSettings = settings.All("footnotePr").FirstOrDefault();
        private readonly Part? endSettings = settings.All("endnotePr").FirstOrDefault();
        private readonly Dictionary<(string Kind,string Type),Part> selected = [];
        private readonly Dictionary<(string Kind,string Id),Part> definitions = Index(parts);
        private readonly List<Band> pages = [];
        private readonly int[] totals = new int[sections.Length];
        private readonly Queue<Line> pending = [];
        private readonly List<(string Id,Part Item)> endings = [];
        private int section = -1, pageNumber, firstPage, work = 2_000_000;
        private string? format;

        // Word IDs link the parts. Automatic marks instead follow the order
        // of the first reference to each note, with independent counters.
        public void Register(Part reference,int owner)
        {
            string id = reference.Attr("id"), kind = reference.Name;
            var key = (kind,id);
            if (labels.ContainsKey(key) || !definitions.TryGetValue(key,out var item)) return;
            if (reference.Attr("customMarkFollows") is "1" or "true" or "on" ||
                item.Attr("suppressRef") is "1" or "true" or "on")
            {
                // The following literal run carries the mark. Keep the logical
                // reference in extraction without adding a second visible mark.
                labels[key] = "";
                return;
            }
            bool foot = kind == "footnoteReference";
            if (!item.All(foot ? "footnoteRef" : "endnoteRef").Any()) { labels[key] = id; return; }
            var defaults = foot ? footSettings : endSettings;
            var local = owner < sections.Length ? sections[owner].Child(foot ? "footnotePr" : "endnotePr") : null;
            string? Setting(string name) => (local?.Child(name) ?? defaults?.Child(name))?.Attr("val");
            int number = int.TryParse(Setting("numStart"),out int start) && start is > 0 and <= 1000000 ? start : 1;
            if (foot && Setting("numRestart") == "eachPage")
                pageNumbers[id] = (number,Setting("numFmt") ?? "decimal");
            if (counters.TryGetValue(kind,out var previous) &&
                (previous.Section == owner || Setting("numRestart") != "eachSect")) number = previous.Next;
            labels[key] = Label(number,Setting("numFmt") ?? (foot ? "decimal" : "lowerRoman"));
            counters[kind] = (owner,number+1);
        }

        // Preview the candidate group without consuming numbers. Layout can
        // reject it and retry on the next page or in another column.
        public int Prepare(int page,List<Part>? references)
        {
            int next = pages[page-1].NextMark;
            if (references == null || pageNumbers.Count == 0) return next;
            var seen = new HashSet<string>();
            foreach (var reference in references)
            {
                string id = reference.Attr("id");
                if (reference.Name != "footnoteReference" || !pageNumbers.TryGetValue(id,out var settings) ||
                    !definitions.ContainsKey((reference.Name,id)) || !seen.Add(id)) continue;
                if (next == 0) next = settings.Start;
                labels[(reference.Name,id)] = Label(next++,settings.Format);
            }
            return next;
        }

        public string Mark(Part reference)
        {
            string id = reference.Attr("id");
            return labels.GetValueOrDefault((reference.Name,id),id);
        }

        private static Dictionary<(string,string),Part> Index(Dictionary<string,Part> parts)
        {
            var result = new Dictionary<(string,string),Part>();
            foreach (string kind in new[] { "footnote","endnote" })
                if (parts.TryGetValue("word/"+kind+"s.xml",out var tree))
                    foreach (var item in tree.All(kind))
                        result.TryAdd((kind+"Reference",item.Attr("id")),item);
            return result;
        }

        private static bool Enabled(Part? part) => part != null && part.Attr("val") is not ("0" or "false" or "off");

        public (double Top,double Bottom) Bounds(int number,int owner)
        {
            if (number > 10000) throw new InvalidDataException("Too many Word pages.");
            while (pages.Count < number) Begin(owner);
            var frame = pages[number-1];
            return (frame.Top,frame.Bottom-frame.Used);
        }

        private void Begin(int owner)
        {
            pageNumber++;
            while (section < owner)
            {
                var layout = sections[++section];
                firstPage = pages.Count;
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
            var props = sections[owner];
            var size = props.Child("pgSz");
            var margins = props.Child("pgMar");
            double Margin(string key,int fallback) => int.TryParse(margins?.Attr(key),out int twips) && twips >= 0 ? twips/20d : fallback;
            double width = int.TryParse(size?.Attr("w"),out int w) ? w/20d : 0;
            double height = int.TryParse(size?.Attr("h"),out int h) ? h/20d : 0;
            bool first = pages.Count == firstPage && Enabled(props.Child("titlePg"));
            string type = first ? "first" : evenOdd && pageNumber%2 == 0 ? "even" : "default";
            var frame = new Band(owner,pageNumber,format,Margin("left",72),width-Margin("right",72),
                Margin("top",72),height-Margin("bottom",72))
            {
                Header = selected.GetValueOrDefault(("header",type)),
                Footer = selected.GetValueOrDefault(("footer",type)),
                HeaderEdge = Margin("header",36), FooterEdge = height-Margin("footer",36)
            };
            pages.Add(frame);
            totals[owner]++;
            if (frame.Right <= frame.Left) return;
            var columns = props.Child("cols");
            int count = int.TryParse(props.Child("footnoteColumns")?.Attr("val"),out int explicitCount) && explicitCount > 0
                ? explicitCount : int.TryParse(columns?.Attr("num"),out int inheritedCount) ? inheritedCount : 1;
            frame.Columns = Math.Clamp(count,1,45);
            double gap = int.TryParse(columns?.Attr("space"),out int space) && space >= 0 ? space/20d : 36;
            frame.Gap = Math.Min(gap,(frame.Right-frame.Left)/frame.Columns/2);
            if (frame.Header != null)
                frame.Top = Math.Max(frame.Top,frame.HeaderEdge+Measure(frame,frame.Header).Sum(l=>l.Style.Size));
            if (frame.Footer != null)
                frame.Bottom = Math.Min(frame.Bottom,frame.FooterEdge-Measure(frame,frame.Footer).Sum(l=>l.Style.Size));
            if (separator && frame.Bottom-frame.Top >= 18) frame.Separator = 8;
            frame.BodyEnd = frame.Top;
            Fill(frame);
        }

        // Use the same column breaks for measuring, reserving and painting.
        private struct Columns(int count,double height)
        {
            public int Index { get; private set; }
            public double Used { get; private set; }

            public bool Add(Line line,ref int work)
            {
                if (--work < 0) throw new InvalidDataException("Word note layout limit.");
                if (line.Advance > height+.0001) return false;
                if (Used+line.Advance > height+.0001)
                {
                    if (Index+1 >= count) return false;
                    Index++;
                    Used = 0;
                }
                Used += line.Advance;
                return true;
            }
        }

        private bool Fits(Band frame,double height,List<Line>? extra = null)
        {
            if (frame.Columns == 1) return frame.Reserved+(extra?.Sum(l=>l.Advance) ?? 0) <= height+.0001;
            var columns = new Columns(frame.Columns,height);
            foreach (var line in frame.Notes)
                if (!columns.Add(line,ref work)) return false;
            if (extra != null)
                foreach (var line in extra)
                    if (!columns.Add(line,ref work)) return false;
            return true;
        }

        private void Fill(Band frame)
        {
            if (pending.Count == 0) return;
            double available = frame.Bottom-frame.BodyEnd;
            if (frame.FootHeight > 0 || !pending.Peek().Endnote) available -= frame.Separator;
            if (frame.Columns > 1 && !pending.Peek().Endnote)
            {
                var columns = new Columns(frame.Columns,available);
                foreach (var existing in frame.Notes)
                    if (!columns.Add(existing,ref work)) return;
                while (pending.TryPeek(out var foot) && !foot.Endnote && columns.Add(foot,ref work))
                    frame.Notes.Add(pending.Dequeue());
                // Find the smallest common height on the half-point font grid.
                int lo = (int)(frame.FootHeight*2), hi = (int)Math.Floor(available*2+.0001);
                while (lo < hi)
                {
                    int mid = lo+(hi-lo)/2;
                    if (Fits(frame,mid/2d)) hi = mid;
                    else lo = mid+1;
                }
                frame.Reserved = frame.FootHeight = lo/2d;
            }
            while (pending.TryPeek(out var line) && (line.Endnote || frame.Columns == 1))
            {
                if (frame.Reserved+line.Advance > available+.0001) break;
                frame.Notes.Add(pending.Dequeue());
                frame.Reserved += line.Advance;
                if (!line.Endnote) frame.FootHeight = frame.Reserved;
            }
        }

        public bool Accept(int number,double end,List<Part>? references)
        {
            var frame = pages[number-1];
            double body = Math.Max(frame.BodyEnd,end);
            double available = frame.Bottom-frame.Used-body;
            if (frame.Reserved > 0 && available < -.0001) return false;
            if (frame.BodyEnd > frame.Top && pending.TryPeek(out var next) &&
                next.Advance <= frame.Bottom-frame.Top) return false;
            if (references != null && definitions.Count != 0)
            {
                int nextMark = Prepare(number,references);
                var added = new HashSet<(string Kind,string Id)>();
                var endnotes = new List<(string Id,Part Item)>();
                var lines = new List<Line>();
                foreach (var reference in references)
                {
                    var key = (Kind:reference.Name,Id:reference.Attr("id"));
                    if (!definitions.TryGetValue(key,out var item) || !added.Add(key)) continue;
                    string mark = Mark(reference);
                    string prefix = mark.Length == 0 ? "" : mark+" ";
                    if (key.Kind == "footnoteReference") lines.AddRange(Measure(frame,item,prefix));
                    else endnotes.Add((prefix,item));
                }
                if (lines.Count > 0 && (frame.BodyEnd > frame.Top || frame.Reserved > 0) &&
                    !Fits(frame,frame.Bottom-frame.Separator-body,lines))
                    return false;
                frame.NextMark = nextMark;
                foreach (var key in added) definitions.Remove(key);
                endings.AddRange(endnotes);
                foreach (var line in lines) pending.Enqueue(line);
            }
            frame.BodyEnd = body;
            Fill(frame);
            return true;
        }

        public void Finish(List<int> owners)
        {
            if (owners.Count == 0) return;
            Bounds(owners.Count,owners[^1]);
            var last = pages[owners.Count-1];
            foreach (var (prefix,item) in endings)
                foreach (var line in Measure(last,item,prefix)) pending.Enqueue(line);
            Fill(last);
            while (pending.Count != 0)
            {
                int count = pending.Count;
                Bounds(owners.Count+1,owners[^1]);
                if (pending.Count == count)
                {
                    // Skip only impossible lines. They remain in extraction.
                    var empty = pages[^1];
                    file.Layout.Warn("word-note-overflow");
                    while (pending.TryPeek(out var line) && (empty.Right <= empty.Left ||
                        line.Advance+(line.Endnote ? 0 : empty.Separator) > empty.Bottom-empty.Top+.0001)) pending.Dequeue();
                    Fill(empty);
                    if (empty.Notes.Count == 0)
                    {
                        pages.RemoveAt(pages.Count-1);
                        totals[empty.Section]--;
                        break;
                    }
                }
                owners.Add(owners[^1]);
                file.Pages.Add(new(owners.Count,file.Pages[^1].Width,file.Pages[^1].Height));
            }
            for (int i = 0; i < owners.Count; i++)
            {
                var page = file.Pages[i];
                var frame = pages[i];
                if (frame.Right <= frame.Left) continue;
                var words = new List<DocumentWord>();
                List<DocumentShape>? leaders = null;
                if (frame.Header != null) Place(Measure(frame,frame.Header),frame.HeaderEdge);
                if (frame.Footer != null)
                {
                    var footer = Measure(frame,frame.Footer);
                    Place(footer,frame.FooterEdge-footer.Sum(l=>l.Style.Size));
                }
                // Resolve page fields on the physical page that received the
                // note, including continuations and endnotes after pagination.
                FieldSource? current = null;
                List<Line>? resolved = null;
                for (int j = 0; j < frame.Notes.Count; j++)
                {
                    var line = frame.Notes[j];
                    if (line.Fields is not { } fields) continue;
                    if (current != fields)
                    {
                        current = fields;
                        resolved = Measure(frame,fields.Paragraph,fields.Prefix,true,line.Endnote);
                    }
                    if (resolved!.Count != fields.Count) file.Layout.Warn("text-clipped");
                    if (line.Index < resolved.Count) frame.Notes[j] = resolved[line.Index];
                    else frame.Notes[j] = line with { Text = "" };
                }
                if (frame.Separator > 0 && frame.FootHeight > 0)
                {
                    double y = frame.Bottom-frame.Used;
                    var rule = new DocumentShape(frame.Left,y,frame.Left+Math.Min(144,frame.ColumnWidth),y,0,1,false);
                    page = page with { Shapes = page.Shapes.Append(rule).ToArray() };
                }
                Place(frame.Notes,frame.Bottom-frame.Reserved,true);
                if (leaders != null) page = page with { Shapes = page.Shapes.Concat(leaders).ToArray() };
                if (words.Count != 0) file.Pages[i] = page with { ArtifactWords = words.AsReadOnly() };

                void Place(List<Line> lines,double y,bool notes = false)
                {
                    double start = y;
                    var columns = new Columns(frame.Columns,frame.FootHeight);
                    bool ending = false;
                    foreach (var line in lines)
                    {
                        var (text,face,style,alignment) = line;
                        double size = style.Size;
                        if (line.Endnote && !ending) { y = start+frame.FootHeight; ending = true; }
                        bool narrow = notes && !ending && frame.Columns > 1;
                        if (narrow)
                        {
                            if (!columns.Add(line,ref work)) { file.Layout.Warn("word-note-overflow"); continue; }
                            y = start+columns.Used-line.Advance;
                        }
                        double left = frame.Left+(narrow ? columns.Index*(frame.ColumnWidth+frame.Gap) : 0);
                        double span = narrow ? frame.ColumnWidth : frame.Right-frame.Left;
                        if (line.TabMark != null && span > line.TabWidth)
                        {
                            double labelWidth = Math.Min(line.TabWidth,face.Measure(line.TabMark,size));
                            if (labelWidth > 0) words.Add(new(line.TabMark,new(left,y,left+labelWidth,y+size))
                            {
                                Style = style, Glyphs = OfficeLayout.Face.Place(face.Shape(line.TabMark),left,y,size,labelWidth,style.Rgb)
                            });
                            if (line.Leader is "dot" or "hyphen" or "underscore" or "heavy" or "middleDot")
                            {
                                double edge = left+line.TabWidth-1;
                                double baseline = y+size*(line.Leader is "middleDot" or "hyphen" ? .5 : .9);
                                double length = line.Leader switch { "dot" or "middleDot" => 1,"hyphen" => 3,_ => line.TabWidth };
                                for (double at = left+labelWidth+1; at < edge; at += length+2)
                                {
                                    if (--work < 0) throw new InvalidDataException("Word tab leader limit.");
                                    (leaders ??= []).Add(new(at,baseline,Math.Min(edge,at+length),baseline,style.Rgb,
                                        line.Leader == "heavy" ? 1.5 : .75,false));
                                }
                            }
                            left += line.TabWidth;
                            span -= line.TabWidth;
                        }
                        if (y >= 0 && y+size <= page.Height && text.Length != 0)
                        {
                            var glyphs = face.Shape(text);
                            double width = Math.Min(span,glyphs == null ? face.Measure(text,size) : glyphs.Sum(g=>g.Advance)*size);
                            double x = alignment switch
                            {
                                "center" => left+(span-width)/2,
                                "right" or "end" => left+span-width, _ => left
                            };
                            if (width > 0) words.Add(new(text,new(x,y,x+width,y+size))
                                { Style = style, Glyphs = OfficeLayout.Face.Place(glyphs,x,y,size,width,style.Rgb) });
                        }
                        else if (text.Length != 0) file.Layout.Warn("text-clipped");
                        y += line.Advance;
                    }
                }
            }
        }

        private List<Line> Measure(Band frame,Part item,string prefix = "",bool final = false,bool endnote = false)
        {
            bool dynamicField = false;
            string? Field(string instruction)
            {
                if ((work -= instruction.Length) < 0) throw new InvalidDataException("Word field limit.");
                var tokens = instruction.Split([' ','\t'],StringSplitOptions.RemoveEmptyEntries);
                if (tokens.Length == 0) return null;
                string? style = tokens[0].Equals("PAGE",StringComparison.OrdinalIgnoreCase) ? frame.Format : null;
                for (int k = 1; k+1 < tokens.Length; k++)
                    if (tokens[k] == "\\*") style = tokens[k+1] switch
                    {
                        "ROMAN" => "upperRoman", "roman" => "lowerRoman", "ALPHABETIC" => "upperLetter",
                        "alphabetic" => "lowerLetter", "Arabic" => "decimal", _ => style
                    };
                dynamicField = true;
                return tokens[0].ToUpperInvariant() switch
                {
                    "PAGE" => Label(frame.Number,style),
                    "NUMPAGES" => Label(pages.Count,style),
                    "SECTION" => Label(frame.Section+1,style),
                    "SECTIONPAGES" => Label(totals[frame.Section],style),
                    _ => null
                };
            }

            var lines = new List<Line>();
            bool note = item.Name is "footnote" or "endnote";
            endnote |= item.Name == "endnote";
            double width = (note || final) && !endnote ? frame.ColumnWidth : frame.Right-frame.Left;
            foreach (var p in final ? [item] : item.All("p"))
            {
                dynamicField = false;
                var value = new StringBuilder(prefix);
                var instruction = new StringBuilder();
                bool skip = false;
                void Visit(Part node)
                {
                    if ((work -= 1+node.Value.Length) < 0) throw new InvalidDataException("Word page text limit.");
                    switch (node.Name)
                    {
                        case "pPr": case "rPr": return;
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
                        case "tab" when !skip: value.Append('\t'); break;
                        case "br" when !skip: value.Append('\n'); break;
                    }
                    foreach (var child in node.Children) Visit(child);
                }
                Visit(p);
                if (value.Length == 0) continue;
                var run = (p.All("r").FirstOrDefault(r=>r.Child("t") != null) ?? p.All("r").FirstOrDefault())?.Child("rPr");
                string character = run?.Child("rStyle")?.Attr("val") ?? "";
                string paragraph = p.Child("pPr")?.Child("pStyle")?.Attr("val") ?? "";
                Part? Property(string name) => run?.Child(name) ?? inherited(character,"rPr",name) ?? inherited(paragraph,"rPr",name);
                double size = int.TryParse(Property("sz")?.Attr("val"),out int half) && half is > 0 and <= 400 ? half/2d : 10;
                string font = familyName(Property("rFonts"),"ascii");
                if (font.Length == 0) font = family;
                var face = file.Layout.Resolve(font,Enabled(Property("b")),Enabled(Property("i")));
                string? hex = Property("color")?.Attr("val");
                int rgb = hex?.Length == 6 && int.TryParse(hex,System.Globalization.NumberStyles.HexNumber,
                    System.Globalization.CultureInfo.InvariantCulture,out int ink) ? ink : 0;
                string? align = (p.Child("pPr")?.Child("jc") ?? inherited(paragraph,"pPr","jc"))?.Attr("val");
                var spacing = p.Child("pPr")?.Child("spacing") ?? inherited(paragraph,"pPr","spacing") ?? defaultSpacing;
                double advance = (note || final) && spacing != null
                    ? Math.Max(size,Math.Ceiling(2*noteHeight(spacing,size))/2) : size;
                string? mark = null;
                double stop = tab;
                string? leader = null;
                bool markTab = prefix.Length > 0 && value.Length > prefix.Length && value[prefix.Length] == '\t';
                if (markTab)
                {
                    var tabs = p.Child("pPr")?.Child("tabs") ?? inherited(paragraph,"pPr","tabs");
                    if (tabs != null)
                    {
                        double minimum = face.Measure(prefix.TrimEnd(),size);
                        double nearest = double.PositiveInfinity;
                        foreach (var itemTab in tabs.Children)
                            if (itemTab.Attr("val") is "left" or "start" &&
                                int.TryParse(itemTab.Attr("pos"),out int position) && position/20d > minimum && position/20d < nearest)
                            {
                                stop = nearest = position/20d;
                                leader = itemTab.Attr("leader");
                            }
                    }
                }
                if (markTab && width > stop)
                {
                    mark = prefix.TrimEnd();
                    value.Remove(0,prefix.Length+1);
                }
                var wrapped = face.Wrap(value.ToString().Replace('\t',' '),width-(mark == null ? 0 : stop),size,65536);
                var fields = dynamicField && note ? new FieldSource(p,prefix,wrapped.Count) : null;
                for (int i = 0; i < wrapped.Count; i++)
                    lines.Add(new(wrapped[i],face,new(font,size,rgb),align)
                    {
                        Fields = fields, Index = i, Endnote = endnote, Advance = advance, TabMark = i == 0 ? mark : null,
                        TabWidth = stop, Leader = leader
                    });
                prefix = "";
            }
            return lines;
        }
    }
}
