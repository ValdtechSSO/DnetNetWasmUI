using System.Text;

namespace Dnet.Docling;

internal static partial class WordReader
{
    // Geometry belongs to a physical page, including all its columns. Commit
    // references only when the line or indivisible table group fits.
    private sealed class PageText(Package file,Part[] sections,Dictionary<string,string> links,
        Dictionary<string,Part> parts,string family,Func<string,string,string,Part?> inherited,
        Func<Part?,string,string> familyName,Part body,Part settings)
    {
        private sealed record Line(string Text,OfficeLayout.Face Face,DocumentTextStyle Style,string? Align)
        {
            public FieldSource? Fields { get; init; }
            public int Index { get; init; }
        }
        private sealed record FieldSource(Part Paragraph,string Prefix,int Count);

        private sealed class Band(int section,int number,string? format,double left,double right,double top,double bottom)
        {
            public readonly int Section = section, Number = number;
            public readonly string? Format = format;
            public readonly double Left = left, Right = right;
            public double Top = top, Bottom = bottom, BodyEnd = top, Reserved;
            public Part? Header, Footer;
            public double HeaderEdge, FooterEdge;
            public readonly List<Line> Notes = [];
        }

        private readonly bool evenOdd = Enabled(settings.All("evenAndOddHeaders").FirstOrDefault());
        private readonly Dictionary<(string Kind,string Id),string> labels = NumberNotes(body,settings,parts);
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
        private static Dictionary<(string,string),string> NumberNotes(Part body,Part settings,Dictionary<string,Part> parts)
        {
            var result = new Dictionary<(string,string),string>();
            foreach (string kind in new[] { "footnote","endnote" })
            {
                if (!parts.TryGetValue("word/"+kind+"s.xml",out var tree)) continue;
                var automatic = tree.All(kind).Where(n=>n.All(kind+"Ref").Any()).Select(n=>n.Attr("id")).ToHashSet();
                if (automatic.Count == 0) continue;
                var props = settings.All(kind+"Pr").FirstOrDefault();
                int number = int.TryParse(props?.Child("numStart")?.Attr("val"),out int start) && start is > 0 and <= 1000000 ? start : 1;
                string? style = props?.Child("numFmt")?.Attr("val") ?? (kind == "endnote" ? "lowerRoman" : "decimal");
                foreach (var reference in body.All(kind+"Reference"))
                {
                    string id = reference.Attr("id");
                    if (automatic.Remove(id)) result[(reference.Name,id)] = Label(number++,style);
                }
            }
            return result;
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
            return (frame.Top,frame.Bottom-frame.Reserved);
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
            if (frame.Header != null)
                frame.Top = Math.Max(frame.Top,frame.HeaderEdge+Measure(frame,frame.Header).Sum(l=>l.Style.Size));
            if (frame.Footer != null)
                frame.Bottom = Math.Min(frame.Bottom,frame.FooterEdge-Measure(frame,frame.Footer).Sum(l=>l.Style.Size));
            frame.BodyEnd = frame.Top;
            Fill(frame);
        }

        // A note may extend across any number of pages. Reserve complete lines
        // before allowing body content onto a continuation page.
        private void Fill(Band frame)
        {
            while (pending.TryPeek(out var line))
            {
                if (frame.BodyEnd+frame.Reserved+line.Style.Size > frame.Bottom+.0001) break;
                frame.Notes.Add(pending.Dequeue());
                frame.Reserved += line.Style.Size;
            }
        }

        public bool Accept(int number,double end,List<Part>? references)
        {
            var frame = pages[number-1];
            double body = Math.Max(frame.BodyEnd,end);
            double available = frame.Bottom-frame.Reserved-body;
            if (frame.Reserved > 0 && available < -.0001) return false;
            if (frame.BodyEnd > frame.Top && pending.TryPeek(out var next) &&
                next.Style.Size <= frame.Bottom-frame.Top) return false;
            if (references != null && definitions.Count != 0)
            {
                var added = new HashSet<(string Kind,string Id)>();
                var endnotes = new List<(string Id,Part Item)>();
                var lines = new List<Line>();
                foreach (var reference in references)
                {
                    var key = (Kind:reference.Name,Id:reference.Attr("id"));
                    if (!definitions.TryGetValue(key,out var item) || !added.Add(key)) continue;
                    if (key.Kind == "footnoteReference") lines.AddRange(Measure(frame,item,Mark(reference)+" "));
                    else endnotes.Add((Mark(reference),item));
                }
                if (lines.Count > 0 && lines.Sum(l=>l.Style.Size) > available+.0001 && (frame.BodyEnd > frame.Top || frame.Reserved > 0))
                    return false;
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
            foreach (var (id,item) in endings)
                foreach (var line in Measure(last,item,id+" ")) pending.Enqueue(line);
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
                        line.Style.Size > empty.Bottom-empty.Top+.0001)) pending.Dequeue();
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
                        resolved = Measure(frame,fields.Paragraph,fields.Prefix,true);
                    }
                    if (resolved!.Count != fields.Count) file.Layout.Warn("text-clipped");
                    if (line.Index < resolved.Count) frame.Notes[j] = resolved[line.Index];
                    else frame.Notes[j] = line with { Text = "" };
                }
                Place(frame.Notes,frame.Bottom-frame.Reserved);
                if (words.Count != 0) file.Pages[i] = page with { ArtifactWords = words.AsReadOnly() };

                void Place(List<Line> lines,double y)
                {
                    foreach (var (text,face,style,alignment) in lines)
                    {
                        double size = style.Size;
                        if (y >= 0 && y+size <= page.Height && text.Length != 0)
                        {
                            var glyphs = face.Shape(text);
                            double width = Math.Min(frame.Right-frame.Left,glyphs == null ? face.Measure(text,size) : glyphs.Sum(g=>g.Advance)*size);
                            double x = alignment switch
                            {
                                "center" => (frame.Left+frame.Right-width)/2,
                                "right" or "end" => frame.Right-width, _ => frame.Left
                            };
                            if (width > 0) words.Add(new(text,new(x,y,x+width,y+size))
                                { Style = style, Glyphs = OfficeLayout.Face.Place(glyphs,x,y,size,width,style.Rgb) });
                        }
                        else if (text.Length != 0) file.Layout.Warn("text-clipped");
                        y += size;
                    }
                }
            }
        }

        private List<Line> Measure(Band frame,Part item,string prefix = "",bool final = false)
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
                var wrapped = face.Wrap(value.ToString(),frame.Right-frame.Left,size,65536);
                var fields = dynamicField && note ? new FieldSource(p,prefix,wrapped.Count) : null;
                for (int i = 0; i < wrapped.Count; i++)
                    lines.Add(new(wrapped[i],face,new(font,size,rgb),align) { Fields = fields, Index = i });
                prefix = "";
            }
            return lines;
        }
    }
}
