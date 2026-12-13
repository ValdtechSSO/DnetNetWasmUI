using System.Text;

namespace Dnet.Docling;

internal static partial class WordReader
{
    private sealed record RunStyle(string Family,OfficeLayout.Face Face,double Points,int Color,double Rise,string? Alignment);
    // Word stores the wrap polygon in the anchor's 21600-unit coordinate space.
    // Intersect every edge with the complete line band, including text distances.
    private sealed class WrapContour(DocumentBox image,List<(double X,double Y)> points)
    {
        internal static WrapContour? Read(Part wrap,DocumentBox box)
        {
            if (wrap.Child("wrapPolygon") is not { } polygon || polygon.Children.Count is < 3 or > 2048) return null;
            var vertices = new List<(double,double)>();
            foreach (var p in polygon.Children)
            {
                if (p.Name != (vertices.Count == 0 ? "start" : "lineTo") ||
                    !int.TryParse(p.Attr("x"),out int x) || !int.TryParse(p.Attr("y"),out int y) ||
                    x is < 0 or > 21600 || y is < 0 or > 21600) return null;
                vertices.Add((box.Left+x*(box.Right-box.Left)/21600,box.Top+y*(box.Bottom-box.Top)/21600));
            }
            return new(box,vertices);
        }

        internal DocumentBox Band(DocumentBox box,double top,double bottom,ref int budget)
        {
            if ((budget -= points.Count) < 0) throw new InvalidDataException("Word wrap limit.");
            top -= box.Bottom-image.Bottom;
            bottom += image.Top-box.Top;
            double left = double.PositiveInfinity, right = double.NegativeInfinity;
            void Include(double x) { left = Math.Min(left,x); right = Math.Max(right,x); }
            var prev = points[^1];
            foreach (var point in points)
            {
                var a = point.Y <= prev.Y ? point : prev;
                var b = point.Y <= prev.Y ? prev : point;
                if (a.Y <= bottom && b.Y >= top)
                {
                    if (a.Y == b.Y) { Include(a.X); Include(b.X); }
                    else
                    {
                        double slope = (b.X-a.X)/(b.Y-a.Y);
                        Include(a.X+slope*(Math.Max(a.Y,top)-a.Y));
                        Include(a.X+slope*(Math.Min(b.Y,bottom)-a.Y));
                    }
                }
                prev = point;
            }
            return new(left-(image.Left-box.Left),box.Top,right+(box.Right-image.Right),box.Bottom);
        }
    }

    private sealed record Typeface(DocumentTextStyle Style,OfficeLayout.Face Metrics,double Space,double Rise,double BaseSize,
        PdfTrueType.WordMetrics Line,double Stretch,double Offset);
    private sealed record Run(string Text,Typeface Face,double Width,List<PdfText.FieldGlyph>? Glyphs,Part? Reference);
    private sealed record Token(string Text,int Row,double Width,double Space,List<Run> Runs,List<Part>? References,int Offset);

    // Keep source runs out of Markdown markup. A fragment can contain a
    // generated list label or link, so align text once in logical order.
    private sealed class RunMap
    {
        private readonly List<List<(string Text,Part? Format,Part? Reference)>> fragments = [[]];
        internal void Add(string text,Part? format,Part? reference = null)
        {
            string visible = text.Trim();
            if (visible.Length > 0) fragments[^1].Add((visible,format,reference));
        }
        internal void Break() => fragments.Add([]);
        internal List<(int Start,int End,Part? Format)> Match(string text,int fragment,Queue<(int At,Part Reference)> notes)
        {
            var result = new List<(int,int,Part?)>();
            int at = 0;
            if (fragment >= fragments.Count) return result;
            bool aligned = true;
            foreach (var (value,format,reference) in fragments[fragment])
            {
                if (!aligned && reference == null) continue;
                int start = text.IndexOf(value,at,StringComparison.Ordinal);
                if (start < 0)
                {
                    if (reference != null) break;
                    aligned = false;
                    continue;
                }
                if (reference != null) notes.Enqueue((start,reference));
                at = start+value.Length;
                result.Add((start,at,format));
            }
            return result;
        }
    }

    internal static void Read(Package file)
    {
        const string main = "word/document.xml";
        var styles = new Dictionary<string, Part>();
        var styleSheet = file.Optional("word/styles.xml");
        var defaults = styleSheet.All("docDefaults").FirstOrDefault();
        var defaultRun = defaults?.Child("rPrDefault")?.Child("rPr");
        var defaultSpacing = defaults?.Child("pPrDefault")?.Child("pPr")?.Child("spacing");
        Part? defaultTable = null;
        foreach (var style in styleSheet.All("style"))
        {
            if (style.Attr("type") == "table" && style.Attr("default") is "1" or "true")
                defaultTable = style.Child("tblPr");
            styles[style.Attr("styleId")] = style;
        }
        var numbering = file.Optional("word/numbering.xml");
        var formats = new Dictionary<string, Part>();
        var overrides = new Dictionary<string, Part>();
        var ids = new Dictionary<string, string>();
        foreach (var num in numbering.All("abstractNum"))
            foreach (var level in num.All("lvl"))
                formats[num.Attr("abstractNumId") + "/" + level.Attr("ilvl")] = level;
        foreach (var num in numbering.All("num"))
        {
            string id = num.Attr("numId");
            ids[id] = num.Child("abstractNumId")?.Attr("val") ?? "";
            foreach (var setting in num.All("lvlOverride")) overrides[id + "/" + setting.Attr("ilvl")] = setting;
        }
        var counts = new Dictionary<string, int>();
        var body = file.Xml(main).All("body").FirstOrDefault() ?? throw new InvalidDataException("Missing Word body.");
        Visible(body);
        var rel = file.Relations(main);
        string themePath = rel.Values.FirstOrDefault(path=>path.StartsWith("word/theme/",StringComparison.Ordinal)
            && path.EndsWith(".xml",StringComparison.OrdinalIgnoreCase)) ?? "word/theme/theme1.xml";
        var scheme = file.Optional(themePath).All("fontScheme").FirstOrDefault();
        string FamilyName(Part? fonts,string key,string script = "")
        {
            if (fonts == null) return "";
            string theme = fonts.Attr(key+"Theme");
            if (key == "cs" && theme.Length == 0) theme = fonts.Attr("cstheme");
            var group = theme switch
            {
                "majorHAnsi" or "majorAscii" or "majorEastAsia" or "majorBidi" => scheme?.Child("majorFont"),
                "minorHAnsi" or "minorAscii" or "minorEastAsia" or "minorBidi" => scheme?.Child("minorFont"),
                _ => null
            };
            string slot = key switch { "eastAsia" => "ea", "cs" => "cs", _ => "latin" };
            if (group?.Child(slot)?.Attr("typeface") is { Length: > 0 } family) return family;
            if (group != null && script.Length > 0)
                foreach (var face in group.Children)
                    if (face.Name == "font" && face.Attr("script") == script && face.Attr("typeface") is { Length: > 0 } supplemental)
                        return supplemental;
            return fonts.Attr(key);
        }
        var sections = body.All("sectPr").ToArray();
        int section = 0;
        bool savedPages = body.All("lastRenderedPageBreak").Any();
        int? page = body.All("br").Any(b => b.Attr("type") == "page") || body.All("pageBreakBefore").Any(Enabled) ||
            savedPages || sections.Length > 0 ? 1 : null;
        int? cursorPage = null;
        double cursor = 0;
        int column = 0;
        int Columns() => section < sections.Length && int.TryParse(sections[section].Child("cols")?.Attr("num"),out int n)
            ? Math.Clamp(n,1,45) : 1;

        static double Twips(Part? part,string name,double fallback = 0) =>
            int.TryParse(part?.Attr(name),out int value) && value >= 0 ? value/20d : fallback;

        (double Offset,double Width) Frame(double width)
        {
            var cols = sections[section].Child("cols");
            double gap = Twips(cols,"space",36);
            int count = Columns();
            if (cols?.Attr("equalWidth") is "0" or "false" && cols.Children.Count == count)
            {
                double offset = 0;
                for (int i = 0; i < count; i++)
                {
                    var item = cols.Children[i];
                    double w = Twips(item,"w");
                    if (w <= 0 || offset+w > width+.1) break;
                    if (i == column) return (offset,w);
                    offset += w+Twips(item,"space",gap);
                }
            }
            double pitch = (width+gap)/count;
            return (column*pitch,pitch-gap);
        }

        double? AnchorPosition(Part? position,bool horizontal,double length,double paragraphTop)
        {
            if (position == null) return null;
            string relative = position.Attr("relativeFrom");
            double origin = 0, span = 0;
            if (section < sections.Length)
            {
                var layout = sections[section];
                var margins = layout.Child("pgMar");
                span = Twips(layout.Child("pgSz"),horizontal ? "w" : "h");
                if (relative == "margin" || horizontal && relative == "column")
                {
                    origin = Twips(margins,horizontal ? "left" : "top",72);
                    span -= origin+Twips(margins,horizontal ? "right" : "bottom",72);
                    if (relative == "column")
                    {
                        var frame = Frame(span);
                        origin += frame.Offset;
                        span = frame.Width;
                    }
                }
                else if (horizontal && relative is "leftMargin" or "rightMargin" or "insideMargin" or "outsideMargin")
                {
                    bool right = relative == "rightMargin" || relative == "insideMargin" && page%2 == 0 ||
                        relative == "outsideMargin" && page%2 != 0;
                    double margin = Twips(margins,right ? "right" : "left",72);
                    origin = right ? span-margin : 0;
                    span = margin;
                }
                else if (!horizontal && relative is "topMargin" or "bottomMargin")
                {
                    double margin = Twips(margins,relative == "bottomMargin" ? "bottom" : "top",72);
                    origin = relative == "bottomMargin" ? span-margin : 0;
                    span = margin;
                }
                else if (!horizontal && relative is "paragraph" or "line") { origin = paragraphTop; span = 0; }
                else if (relative != "page") return null;
            }
            else if (relative != "page") return null;
            if (long.TryParse(position.Child("posOffset")?.Text(),out long offset)) return origin+offset/12700d;
            if (span <= 0) return null;
            if (int.TryParse(position.Child(horizontal ? "pctPosHOffset" : "pctPosVOffset")?.Text(),out int percent) &&
                percent is >= -100000 and <= 100000) return origin+span*percent/100000d;
            return position.Child("align")?.Text() switch
            {
                "center" => origin+(span-length)/2, "left" or "top" => origin,
                "inside" => page%2 == 0 ? origin+span-length : origin,
                "outside" => page%2 == 0 ? origin : origin+span-length,
                "right" or "bottom" => origin+span-length, _ => null
            };
        }

        var floats = new List<(DocumentBox Box,string Side,WrapContour? Contour)>();
        int wrapBudget = 2_000_000;
        void Advance(bool forcePage = false)
        {
            if (forcePage || ++column >= Columns())
            {
                floats.Clear();
                column = 0;
                page = (page ?? 1)+1;
                if (page > 10000) throw new InvalidDataException("Too many Word pages.");
            }
            cursorPage = null;
        }
        int tableNumber = 0;
        int wordBudget = 250000;
        var borders = new Dictionary<int,List<DocumentShape>>();
        var pageSections = new List<int>();
        var extraParts = new Dictionary<string,Part>();
        foreach (string path in rel.Values.Where(p => p.StartsWith("word/header",StringComparison.Ordinal) ||
            p.StartsWith("word/footer",StringComparison.Ordinal)).Append("word/footnotes.xml").Append("word/endnotes.xml"))
        {
            if (extraParts.ContainsKey(path) || !file.Has(path)) continue;
            var tree = file.Xml(path);
            Visible(tree);
            extraParts.Add(path,tree);
        }
        var pageText = extraParts.Count == 0 ? null : new PageText(file,sections,rel,extraParts,
            FamilyName(defaultRun?.Child("rFonts"),"ascii"),Inherited,(fonts,key)=>FamilyName(fonts,key),file.Optional("word/settings.xml"),
            defaultSpacing,(spacing,size)=>LineHeight(spacing,size));
        foreach (string path in extraParts.Keys.Where(p=>p.StartsWith("word/header",StringComparison.Ordinal))) Extras(path,BlockKind.Header);
        Walk(body);
        RecordPages();
        foreach (var (number,lines) in borders)
            if (number <= file.Pages.Count) file.Pages[number-1] = file.Pages[number-1] with { Shapes = lines.AsReadOnly() };
        Extras("word/footnotes.xml", BlockKind.Footnote);
        Extras("word/endnotes.xml", BlockKind.Footnote);
        foreach (string path in extraParts.Keys.Where(p=>p.StartsWith("word/footer",StringComparison.Ordinal))) Extras(path,BlockKind.Footer);
        pageText?.Finish(pageSections);

        // Resolve the accepted view before scanning for page breaks,
        // floating pictures or section boundaries in superseded markup.
        static void Visible(Part part)
        {
            if (part.Name == "AlternateContent")
            {
                var branch = part.Child("Choice") ?? part.Child("Fallback");
                part.Children.Clear();
                if (branch != null) part.Children.AddRange(branch.Children);
            }
            part.Children.RemoveAll(c => c.Name is "del" or "moveFrom" or "pPrChange" or "rPrChange" or "sectPrChange" or "tblPrChange"
                || c.Name == "r" && Enabled(c.Child("rPr")?.Child("vanish")));
            foreach (var child in part.Children)
                if (child.Children.Count != 0) Visible(child);
        }

        // Direct formatting wins. Resolve each requested property separately
        // so an explicit off value overrides a style further up the chain.
        Part? Inherited(string id,string group,string property)
        {
            for (int n = 0; id.Length > 0 && n < 32 && styles.TryGetValue(id,out var style); n++)
            {
                if (style.Child(group)?.Child(property) is { } value) return value;
                id = style.Child("basedOn")?.Attr("val") ?? "";
            }
            return null;
        }

        double LineHeight(Part? spacing,double size,double? natural = null,bool measured = false)
        {
            var rule = spacing?.Attr("lineRule") is { Length: > 0 } own ? own : defaultSpacing?.Attr("lineRule");
            double line = Twips(spacing,"line",Twips(defaultSpacing,"line",12));
            // Automatic spacing is in 240ths of the natural line, exact and
            // minimum spacing in twentieths of a point.
            // Approximate the whole-point line grid used for proportional
            // spacing. Keep explicit heights and glyph positions fractional.
            double advance = natural ?? size*1.2;
            if (measured && line != 12 && rule is not ("exact" or "atLeast")) advance = Math.Max(1,Math.Round(advance));
            return rule switch
            {
                "exact" => Math.Max(1,line), "atLeast" => Math.Max(advance,line),
                _ => advance*Math.Clamp(line/12,.1,10)
            };
        }

        void RecordPages()
        {
            if (page == null || section >= sections.Length || sections[section].Child("pgSz") is not { } size ||
                !int.TryParse(size.Attr("w"),out int width) || !int.TryParse(size.Attr("h"),out int height) ||
                width <= 0 || height <= 0) return;
            if (page > 10000) throw new InvalidDataException("Too many Word pages.");
            while (file.Pages.Count < page)
            {
                pageText?.Bounds(file.Pages.Count+1,section);
                pageSections.Add(section);
                file.Pages.Add(new(file.Pages.Count+1,width/20d,height/20d));
            }
        }

        void Extras(string path, BlockKind kind)
        {
            if (!extraParts.TryGetValue(path,out var tree)) return;
            foreach (var p in tree.All("p"))
                if (!string.IsNullOrWhiteSpace(p.Text())) file.Blocks.Add(new(kind, p.Text()) { Source = path });
        }

        // Use the section's text area and explicit paragraph metrics. Saved
        // Word pagination takes precedence over estimated paragraph breaks.
        void Paragraph(DocumentBlock block,Part p,Part? props,RunMap? sourceRuns,int fragmentIndex)
        {
            if (page == null || section >= sections.Length || sections[section].Child("pgSz") is not { } size)
            {
                file.Blocks.Add(block);
                return;
            }
            var margins = sections[section].Child("pgMar");
            double top = Twips(margins,"top",72), bottom = Twips(size,"h")-Twips(margins,"bottom",72);
            double area = Twips(size,"w")-Twips(margins,"left",72)-Twips(margins,"right",72);
            double widthAtStart = Frame(area).Width;
            double left = Twips(margins,"left",72)+Twips(props?.Child("ind"),"left");
            double right = Twips(margins,"left",72)+widthAtStart-Twips(props?.Child("ind"),"right");
            if (bottom <= top || right <= left || wordBudget <= 0) { file.Blocks.Add(block); return; }
            void UpdateBounds()
            {
                if (pageText != null) (top,bottom) = pageText.Bounds(page.Value,section);
                if (cursorPage != page) { cursorPage = page; cursor = top; }
            }
            UpdateBounds();
            var fallback = p.All("r").FirstOrDefault()?.Child("rPr");
            var stylesByScript = new Dictionary<(Part? Format,string Script),RunStyle>();
            var typefaces = new Dictionary<(RunStyle Style,PdfTrueType.WordMetrics Line),Typeface>();
            RunStyle Resolve(Part? format,string script)
            {
                if (stylesByScript.TryGetValue((format,script),out var cached)) return cached;
                string character = format?.Child("rStyle")?.Attr("val") ?? "";
                string paragraphStyle = props?.Child("pStyle")?.Attr("val") ?? "";
                Part? Property(string key) => format?.Child(key) ?? Inherited(character,"rPr",key) ??
                    Inherited(paragraphStyle,"rPr",key) ?? defaultRun?.Child(key);
                string slot = script switch
                {
                    "Hani" or "Jpan" or "Hang" => "eastAsia",
                    "Arab" or "Hebr" or "Thai" or "Deva" => "cs",
                    _ => script
                };
                string supplement = script;
                if (script == "Hani")
                {
                    string language = Property("lang")?.Attr("eastAsia").ToLowerInvariant() ?? "";
                    supplement = language switch
                    {
                        "ja" or "ja-jp" => "Jpan", "ko" or "ko-kr" => "Hang",
                        "zh-tw" or "zh-hk" or "zh-mo" or "zh-hant" => "Hant", _ => "Hans"
                    };
                }
                bool complex = slot == "cs" || Enabled(Property("rtl")) || Enabled(Property("cs"));
                var size = (complex ? Property("szCs") : null) ?? Property("sz");
                double points = int.TryParse(size?.Attr("val"),out int half) && half is > 0 and <= 400
                    ? half/2d : block.HeadingLevel > 0 ? 18 : 11;
                double rise = int.TryParse(Property("position")?.Attr("val"),out int shift) && shift is >= -400 and <= 400
                    ? shift/2d : 0;
                string Family(string key)
                {
                    foreach (var fonts in new[] {format?.Child("rFonts"),Inherited(character,"rPr","rFonts"),
                        Inherited(paragraphStyle,"rPr","rFonts"),defaultRun?.Child("rFonts")})
                        if (FamilyName(fonts,key,supplement) is { Length: > 0 } family) return family;
                    return "";
                }
                string face = Family(complex ? "cs" : slot);
                if (face.Length == 0) face = Family("ascii");
                var metrics = file.Layout.Resolve(face,Enabled((complex ? Property("bCs") : null) ?? Property("b")),
                    Enabled((complex ? Property("iCs") : null) ?? Property("i")));
                string? hex = Property("color")?.Attr("val");
                int rgb = hex?.Length == 6 && int.TryParse(hex,System.Globalization.NumberStyles.HexNumber,
                    System.Globalization.CultureInfo.InvariantCulture,out int ink) ? ink : 0;
                return stylesByScript[(format,script)] = new(face,metrics,points,rgb,rise,Property("vertAlign")?.Attr("val"));
            }
            static string Script(char ch) => ch switch
            {
                >= '\u0590' and <= '\u05ff' or >= '\ufb1d' and <= '\ufb4f' => "Hebr",
                >= '\u0600' and <= '\u08ff' or >= '\ufb50' and <= '\ufdff' or >= '\ufe70' and <= '\ufeff' => "Arab",
                >= '\u0900' and <= '\u097f' => "Deva",
                >= '\u0e00' and <= '\u0e7f' => "Thai",
                >= '\u3040' and <= '\u30ff' => "Jpan",
                >= '\uac00' and <= '\ud7af' => "Hang",
                >= '\u2e80' and <= '\u9fff' or >= '\uf900' and <= '\ufaff' => "Hani",
                > '\u007f' => "hAnsi", _ => "ascii"
            };
            string plain = Inline.Render(block.Text,false);
            var references = new Queue<(int At,Part Reference)>();
            var formats = sourceRuns?.Match(plain,fragmentIndex,references);
            int runIndex = 0;
            Typeface At(int at,bool note = false)
            {
                var format = fallback;
                if (formats != null)
                {
                    while (runIndex < formats.Count && formats[runIndex].End <= at) runIndex++;
                    if (runIndex < formats.Count && formats[runIndex].Start <= at) format = formats[runIndex].Format;
                }
                var style = Resolve(format,Script(plain[at]));
                if (note) style = style with { Alignment = "superscript" };
                int scalar = char.IsSurrogatePair(plain,at) ? char.ConvertToUtf32(plain,at) : plain[at];
                var lineMetrics = style.Face.WordMetrics(scalar);
                if (typefaces.TryGetValue((style,lineMetrics),out var cached)) return cached;
                var script = style.Alignment switch
                {
                    "superscript" => lineMetrics.Super,
                    "subscript" => lineMetrics.Sub,
                    _ => new PdfTrueType.ScriptMetrics(1,1,0,0)
                };
                double size = style.Points*script.Height, stretch = script.Width/script.Height;
                return typefaces[(style,lineMetrics)] = new(new(style.Family,size,style.Color),style.Face,
                    style.Face.Measure(" ",size)*stretch,style.Rise+style.Points*script.Rise,style.Points,
                    lineMetrics,stretch,style.Points*script.Offset);
            }
            var firstFace = plain.Length == 0 ? null : At(0);
            double font = firstFace?.BaseSize ?? 11;
            var spacing = props?.Child("spacing");
            var initial = firstFace?.Line ?? PdfTrueType.WordMetrics.Default;
            double line = LineHeight(spacing,font,font*(initial.Ascent+initial.Descent+initial.Gap),initial != PdfTrueType.WordMetrics.Default);
            double before = Twips(spacing,"before",Twips(defaultSpacing,"before"));
            double after = Twips(spacing,"after",Twips(defaultSpacing,"after",6));
            // Estimate keep/widow constraints, then measure each physical line
            // against its actual column and any overlapping floating anchors.
            var tokens = new List<Token>();
            double x = left+Twips(props?.Child("ind"),"firstLine"), y = 0;
            int row = 0, offset = 0;
            foreach (var paragraph in plain.Split('\n'))
            {
                foreach (var word in paragraph.Split([' ','\t'],StringSplitOptions.RemoveEmptyEntries))
                {
                    offset = plain.IndexOf(word,offset,StringComparison.Ordinal);
                    var current = At(offset);
                    var pieces = OfficeLayout.Face.HasEastAsianText(word) &&
                        current.Metrics.Measure(word,current.Style.Size)*current.Stretch > right-left
                        ? current.Metrics.Wrap(word,(right-left)/current.Stretch,current.Style.Size,wordBudget+1) : [word];
                    int position = offset;
                    for (int i = 0; i < pieces.Count; i++)
                    {
                        string piece = pieces[i];
                        if (piece.Length == 0) continue;
                        var segments = new List<Run>();
                        double advance = 0;
                        List<Part>? notes = null;
                        int limit = position+piece.Length;
                        while (position < limit)
                        {
                            if (--wordBudget < 0) { file.Blocks.Add(block); return; }
                            int start = position;
                            string text;
                            Part? note = null;
                            if (references.TryPeek(out var mark) && mark.At == position &&
                                mark.Reference.Attr("id") is { Length: > 0 } id && position+id.Length+3 <= limit)
                            {
                                (notes ??= []).Add(references.Dequeue().Reference);
                                current = At(position,true);
                                position += id.Length+3;
                                note = mark.Reference;
                                text = pageText?.Mark(note) ?? id;
                                if (text.Length == 0) continue;
                            }
                            else
                            {
                                current = At(position);
                                int stop = references.TryPeek(out mark) ? Math.Min(mark.At,limit) : limit;
                                do
                                {
                                    position += plain[position] < 128 && (position+1 >= limit || plain[position+1] < 128)
                                        ? 1 : System.Globalization.StringInfo.GetNextTextElementLength(plain,position);
                                } while (position < stop && At(position) == current);
                                text = start+piece.Length == limit && position == limit ? piece : plain[start..position];
                            }
                            var shaped = current.Metrics.Shape(text,
                                start > limit-piece.Length && PdfText.JoinsAt(plain,start),
                                position < limit && PdfText.JoinsAt(plain,position));
                            double points = current.Style.Size;
                            double measured = (shaped == null ? current.Metrics.Measure(text,points) : shaped.Sum(g=>g.Advance)*points)*current.Stretch;
                            segments.Add(new(text,current,measured,shaped,note));
                            advance += measured;
                        }
                        double width = Math.Min(right-left,advance);
                        if (i > 0) row++;
                        if (i > 0 || x > left && x+width > right) { x = left; y += line; }
                        while (references.TryPeek(out var reference) && reference.At < limit)
                            (notes ??= []).Add(references.Dequeue().Reference);
                        tokens.Add(new(piece,row,advance,current.Space,segments,notes,limit-piece.Length));
                        x += width+current.Space;
                    }
                    offset += word.Length;
                }
                x = left;
                row++;
                y += line;
            }
            double reserve = Enabled(props?.Child("keepNext")) ? line+after : 0;
            bool keep = Enabled(props?.Child("keepLines")) || reserve > 0;
            bool widow = props?.Child("widowControl") is not { } control || Enabled(control);
            if (!savedPages && cursor > top && (cursor+before+line > bottom ||
                keep && cursor+before+y+reserve > bottom && y <= bottom-top ||
                widow && y > line && cursor+before+2*line > bottom))
            {
                Advance();
                UpdateBounds();
            }
            cursor += before;
            bool rtl = Enabled(props?.Child("bidi"));
            bool mixed = rtl || block.Text.Any(ch => ch is >= '\u0590' and <= '\u08ff' or >= '\ufb1d' and <= '\ufeff');
            string? alignment = props?.Child("jc")?.Attr("val");
            if (tokens.Count == 0) { file.Blocks.Add(block with { PageNumber = page }); return; }
            int next = 0;
            while (next < tokens.Count)
            {
                var frame = Frame(area);
                double startX = left+frame.Offset;
                double edge = Math.Max(startX+1,right+frame.Offset+frame.Width-widthAtStart);
                int start = next;
                var words = new List<DocumentWord>();
                double firstY = cursor;
                int lines = 0;
                while (next < tokens.Count)
                {
                    if (!savedPages && cursor > top && cursor+line > bottom+.0001) break;
                    double low = startX, high = edge, skip = double.PositiveInfinity;
                    foreach (var (bounds,side,contour) in floats)
                    {
                        if (--wrapBudget < 0) throw new InvalidDataException("Word wrap limit.");
                        double band = cursor+Math.Max(line,font);
                        if (bounds.Bottom <= cursor || bounds.Top >= band || bounds.Right <= low || bounds.Left >= high) continue;
                        var box = contour?.Band(bounds,cursor,band,ref wrapBudget) ?? bounds;
                        if (box.Right <= low || box.Left >= high) continue;
                        skip = Math.Min(skip,contour == null ? box.Bottom : Math.Min(box.Bottom,band));
                        if (side == "none") high = low;
                        else if (side == "left" || side != "right" && box.Left-low >= high-box.Right)
                            high = box.Left;
                        else low = box.Right;
                    }
                    if (double.IsFinite(skip) && high-low < Math.Min(edge-startX,tokens[next].Width))
                    {
                        cursor = skip;
                        continue;
                    }
                    if (next == 0 && low+Twips(props?.Child("ind"),"firstLine")+tokens[0].Width <= high)
                        low += Twips(props?.Child("ind"),"firstLine");
                    int end = next+1;
                    double used = Math.Min(high-low,tokens[next].Width);
                    while (end < tokens.Count && tokens[end].Row == tokens[next].Row &&
                        used+tokens[end-1].Space+tokens[end].Width <= high-low)
                    {
                        used += tokens[end-1].Space+tokens[end].Width;
                        end++;
                    }
                    double ascent = 0, descent = 0, leading = 0;
                    bool measuredLine = false;
                    for (int i = next; i < end; i++)
                        foreach (var run in tokens[i].Runs)
                        {
                            var f = run.Face;
                            measuredLine |= f.Line != PdfTrueType.WordMetrics.Default;
                            ascent = Math.Max(ascent,Math.Max(f.BaseSize*f.Line.Ascent,f.Style.Size*f.Line.Ascent+f.Rise));
                            descent = Math.Max(descent,Math.Max(f.BaseSize*f.Line.Descent,f.Style.Size*f.Line.Descent-f.Rise));
                            leading = Math.Max(leading,f.BaseSize*f.Line.Gap);
                        }
                    double natural = ascent+descent+leading;
                    double height = LineHeight(spacing,ascent+descent,natural,measuredLine);
                    // An exact line box puts spare leading above the text.
                    string? rule = spacing?.Attr("lineRule") is { Length: > 0 } own ? own : defaultSpacing?.Attr("lineRule");
                    double inset = rule == "exact" ? Math.Max(0,height-natural) : 0;
                    if (!savedPages && cursor > top && cursor+height > bottom+.0001) break;
                    if (widow && !savedPages && lines >= 2 && end < tokens.Count && cursor+line*2 > bottom+.0001)
                    {
                        double tail = 0;
                        int k = end;
                        while (k < tokens.Count && tokens[k].Row == tokens[end].Row && tail <= edge-startX)
                        {
                            tail += tokens[k].Space+tokens[k].Width;
                            k++;
                        }
                        if (k == tokens.Count && tail-tokens[k-1].Space <= edge-startX) break;
                    }
                    if (pageText != null)
                    {
                        List<Part>? notes = null;
                        for (int i = next; i < end; i++)
                            if (tokens[i].References is { } refs) (notes ??= []).AddRange(refs);
                        if (!pageText.Accept(page.Value,Math.Max(cursor+height,cursor+ascent+descent),notes)) break;
                        bottom = pageText.Bounds(page.Value,section).Bottom;
                    }
                    double free = high-low-used;
                    double shift = alignment switch { "center" => free/2, "right" => free, "end" when !rtl => free,
                        null or "" or "start" or "both" when rtl => free, _ => 0 };
                    bool justify = alignment == "distribute" || alignment == "both" && end < tokens.Count &&
                        tokens[end].Row == tokens[next].Row;
                    double gap = justify && end-next > 1 ? free/(end-next-1) : 0;
                    if (lines++ == 0) firstY = cursor;
                    double px = low+(justify ? 0 : shift);
                    // Reorder the run and space advances together. Formatting
                    // boundaries do not introduce a word boundary in RTL text.
                    double[]? origins = null;
                    int slot = 0;
                    if (mixed)
                    {
                        int count = end-next-1;
                        for (int i = next; i < end; i++) count += tokens[i].Runs.Count;
                        var samples = new char[count];
                        var advances = new double[count];
                        for (int i = next; i < end; i++)
                        {
                            var item = tokens[i];
                            double factor = item.Width > high-low ? (high-low)/item.Width : 1;
                            foreach (var run in item.Runs)
                            {
                                samples[slot] = run.Text.FirstOrDefault(char.IsLetterOrDigit,run.Text[0]);
                                advances[slot++] = run.Width*factor;
                            }
                            if (i+1 == end) break;
                            samples[slot] = ' ';
                            advances[slot++] = item.Space+gap;
                        }
                        origins = new double[count];
                        foreach (int i in PdfText.VisualOrder(new string(samples),Enumerable.Range(0,count).ToArray(),out _,rtl))
                        {
                            origins[i] = px;
                            px += advances[i];
                        }
                        slot = 0;
                    }
                    for (; next < end; next++)
                    {
                        var token = tokens[next];
                        double width = Math.Min(high-low,token.Width);
                        double scale = token.Width > 0 ? width/token.Width : 1;
                        double rx = px;
                        foreach (var segment in token.Runs)
                        {
                            if (origins != null) rx = origins[slot++];
                            var style = segment.Face.Style;
                            var metrics = segment.Face.Line;
                            double ry = cursor+inset+(ascent-style.Size*metrics.Ascent)-segment.Face.Rise;
                            double originX = rx+segment.Face.Offset*scale;
                            double advance = segment.Width*scale;
                            string rendered = segment.Reference == null ? segment.Text : pageText?.Mark(segment.Reference) ?? segment.Text;
                            var glyphs = rendered == segment.Text ? segment.Glyphs : segment.Face.Metrics.Shape(rendered);
                            words.Add(new(rendered,new(originX,ry,originX+advance,ry+style.Size*(metrics.Ascent+metrics.Descent)))
                            {
                                Style = style,
                                Glyphs = OfficeLayout.Face.Place(glyphs,originX,ry,style.Size,advance,style.Rgb,
                                    metrics.Ascent,segment.Face.Stretch)
                            });
                            rx += advance;
                        }
                        if (origins != null) slot++;
                        else px += width+token.Space+gap;
                    }
                    cursor += height;
                    if (next < tokens.Count) cursor += Math.Max(0,tokens[next].Row-tokens[next-1].Row-1)*line;
                }
                if (next > start)
                {
                    string fragment = block.Text;
                    string? separator = null;
                    // Physical pages and columns split the layout, not the source paragraph.
                    if (start != 0 || next != tokens.Count)
                    {
                        int begin = tokens[start].Offset;
                        fragment = plain[begin..(tokens[next-1].Offset+tokens[next-1].Text.Length)];
                        if (start > 0 && block.Kind == BlockKind.Paragraph)
                            separator = plain[(tokens[start-1].Offset+tokens[start-1].Text.Length)..begin];
                    }
                    file.Blocks.Add(block with { Text = fragment, WordSeparator = separator, PageNumber = page, Box = new(startX,firstY,edge,cursor), Words = words.AsReadOnly() });
                }
                if (next == tokens.Count) cursor += after;
                else { Advance(); UpdateBounds(); }
            }
        }

        void Walk(Part container)
        {
            foreach (var p in container.Children)
            {
                if (p.Name == "tbl") { ReadTable(p); continue; }
                if (p.Name != "p") { Walk(p); continue; }
                var props = p.Child("pPr");
                string style = props?.Child("pStyle")?.Attr("val") ?? "";
                if (style.Length > 0 && props != null)
                {
                    foreach (string key in new[] { "jc","bidi","spacing","ind","keepLines","keepNext","widowControl","numPr","pageBreakBefore" })
                        if (props.Child(key) == null && Inherited(style,"pPr",key) is { } property) props.Children.Add(property);
                }
                if (Enabled(props?.Child("pageBreakBefore")) && file.Blocks.Count > 0) Advance(true);
                string name = style.Replace(" ", "").ToLowerInvariant();
                for (int n = 0; n < 32 && styles.TryGetValue(style, out var definition); n++)
                {
                    if (definition.Child("name") is { } display) name = display.Attr("val").Replace(" ", "").ToLowerInvariant();
                    if (name is "caption" or "title" || name.StartsWith("heading", StringComparison.Ordinal)) break;
                    if (int.TryParse(definition.Child("pPr")?.Child("outlineLvl")?.Attr("val"), out int inherited) && inherited is >= 0 and < 6)
                    { name = "heading" + (inherited + 1); break; }
                    if (definition.Child("basedOn") is not { } basis) break;
                    style = basis.Attr("val");
                    name = style.Replace(" ", "").ToLowerInvariant();
                }
                int heading = name == "title" ? 1 : name.Length == 8 && name.StartsWith("heading", StringComparison.Ordinal)
                    && name[7] is >= '1' and <= '9' ? Math.Min(6, name[7] - '0') : 0;
                if (int.TryParse(props?.Child("outlineLvl")?.Attr("val"), out int outline) && outline is >= 0 and < 6) heading = outline + 1;
                var sourceRuns = page == null ? null : new RunMap();
                string value = InlineText(p,sourceRuns).Trim(' ', '\n', '\t');
                var kind = heading > 0 ? BlockKind.Heading : name == "caption" ? BlockKind.Caption : BlockKind.Paragraph;
                if (props?.Child("numPr") is { } numberingProps && heading == 0 && numberingProps.Child("numId")?.Attr("val") != "0")
                {
                    string id = numberingProps.Child("numId")?.Attr("val") ?? "";
                    int depth = int.TryParse(numberingProps.Child("ilvl")?.Attr("val"), out int d) ? Math.Clamp(d, 0, 8) : 0;
                    string key = id + "/" + depth;
                    Part? Level(int n) => overrides.GetValueOrDefault(id + "/" + n)?.Child("lvl")
                        ?? formats.GetValueOrDefault(ids.GetValueOrDefault(id) + "/" + n);
                    int Start(int n) => int.TryParse(overrides.GetValueOrDefault(id + "/" + n)?.Child("startOverride")?.Attr("val")
                        ?? Level(n)?.Child("start")?.Attr("val"), out int initial) && initial is >= 0 and <= 1000000 ? initial : 1;
                    counts[key] = counts.TryGetValue(key, out int previous) ? previous + 1 : Start(depth);
                    for (int j = depth + 1; j <= 8; j++)
                    {
                        if (int.TryParse(Level(j)?.Child("lvlRestart")?.Attr("val"),out int restart) &&
                            (restart == 0 || restart <= j && depth+1 != restart)) continue;
                        counts.Remove(id + "/" + j);
                    }
                    bool legal = Enabled(Level(depth)?.Child("isLgl"));
                    string? format = Level(depth)?.Child("numFmt")?.Attr("val");
                    string marker = format is null or "bullet" ? "-" : format == "none" ? ""
                        : Level(depth)?.Child("lvlText")?.Attr("val") ?? "%" + (depth + 1) + ".";
                    if (marker.Length > 256) throw new InvalidDataException("Word number template too long.");
                    for (int n = 0; n <= depth; n++)
                        marker = marker.Replace("%" + (n + 1), Label(counts.GetValueOrDefault(id + "/" + n, Start(n)), legal ? "decimal" : Level(n)?.Child("numFmt")?.Attr("val")));
                    value = new string(' ', depth * 2) + marker + (marker.Length == 0 ? "" : " ") + value;
                    kind = BlockKind.ListItem;
                }
                var anchors = new Dictionary<Part,(int? Page,DocumentBox Box)>();
                int part = 0, fragmentIndex = 0;
                foreach (string fragment in value.Split(['\f','\v']))
                {
                    if (part > 0) Advance(value[part-1] == '\f');
                    part += fragment.Length+1;
                    if (part > value.Length)
                    {
                        double top = cursorPage == page ? cursor :
                            section < sections.Length ? Twips(sections[section].Child("pgMar"),"top",72) : 0;
                        foreach (var anchor in p.All("anchor"))
                        {
                            var extent = anchor.Child("extent");
                            if (!long.TryParse(extent?.Attr("cx"),out long width) || !long.TryParse(extent?.Attr("cy"),out long height) ||
                                width <= 0 || height <= 0 ||
                                AnchorPosition(anchor.Child("positionH"),true,width/12700d,top) is not double x ||
                                AnchorPosition(anchor.Child("positionV"),false,height/12700d,top) is not double y) continue;
                            var box = new DocumentBox(x,y,x+width/12700d,y+height/12700d);
                            anchors[anchor] = (page,box);
                            var wrap = anchor.Children.FirstOrDefault(c=>c.Name is "wrapSquare" or "wrapTight" or "wrapThrough" or "wrapTopAndBottom");
                            if (wrap == null || page == null) continue;
                            double Distance(string name) => long.TryParse(wrap.Attr(name),out long n) ||
                                long.TryParse(anchor.Attr(name),out n) ? Math.Max(0,n/12700d) : 0;
                            if (floats.Count >= 4096) throw new InvalidDataException("Word floating anchor limit.");
                            WrapContour? contour = null;
                            if (wrap.Name is "wrapTight" or "wrapThrough")
                            {
                                contour = WrapContour.Read(wrap,box);
                                if (contour == null) file.Layout.Warn("word-wrap-contour");
                            }
                            floats.Add((new(x-Distance("distL"),y-Distance("distT"),box.Right+Distance("distR"),box.Bottom+Distance("distB")),
                                wrap.Name == "wrapTopAndBottom" ? "none" : wrap.Attr("wrapText"),contour));
                        }
                    }
                    if (!string.IsNullOrWhiteSpace(fragment))
                        Paragraph(new(kind, kind == BlockKind.ListItem ? fragment.TrimEnd() : fragment.Trim(), heading, page)
                        { Source = main, WordSection = heading > 0 && name != "title" },p,props,sourceRuns,fragmentIndex);
                    fragmentIndex++;
                }
                var placed = new HashSet<Part>();
                foreach (var anchor in p.All("anchor"))
                foreach (var image in anchor.All("blip"))
                {
                    if (!placed.Add(image)) continue;
                    int before = file.Blocks.Count;
                    anchors.TryGetValue(anchor,out var placement);
                    file.Image(rel.GetValueOrDefault(image.Attr("embed")),anchor.Child("docPr")?.Attr("descr") ?? "",placement.Page ?? page);
                    if (before < file.Blocks.Count && placement.Box != null)
                        file.Blocks[^1] = file.Blocks[^1] with { Source = main, Box = placement.Box,
                            Paint = anchor.Attr("behindDoc") is "1" or "true" ? new DocumentPaint(0,1,"Normal",0) : null };
                }
                foreach (var image in p.All("blip"))
                    if (!placed.Contains(image)) file.Image(rel.GetValueOrDefault(image.Attr("embed")), p.All("docPr").FirstOrDefault()?.Attr("descr") ?? "", page);
                if (props?.Child("sectPr") is { } sectionEnd)
                {
                    RecordPages();
                    section++;
                    var next = section < sections.Length ? sections[section].Child("type") : null;
                    string? mode = (next ?? sectionEnd.Child("type"))?.Attr("val");
                    if (mode == "nextColumn") Advance();
                    else if (mode != "continuous") Advance(true);
                    else column = 0;
                    if (mode == "oddPage" && page%2 == 0 || mode == "evenPage" && page%2 == 1) page++;
                }
            }
        }

        string InlineText(Part p,RunMap? runs = null,bool tablePreview = false)
        {
            var value = new StringBuilder();
            foreach (var item in p.Children)
            {
                switch (item.Name)
                {
                    case "hyperlink":
                        string label = InlineText(item,runs,tablePreview);
                        if (item.Attr("anchor") is { Length: > 0 } anchor && item.Attr("id").Length == 0)
                            value.Append('[').Append(label).Append("](#").Append(anchor).Append(')');
                        else if (rel.TryGetValue(item.Attr("id"), out var href))
                            value.Append('[').Append(label).Append("](").Append(href).Append(')');
                        else value.Append(label);
                        break;
                    case "r":
                        var props = item.Child("rPr");
                        string character = props?.Child("rStyle")?.Attr("val") ?? "";
                        bool bold = Enabled(props?.Child("b") ?? Inherited(character,"rPr","b"));
                        bool italic = Enabled(props?.Child("i") ?? Inherited(character,"rPr","i"));
                        string mark = (bold ? "**" : "") + (italic ? "*" : "");
                        foreach (var field in item.Children)
                        {
                            if (field.Name == "t")
                            {
                                string text = field.Text();
                                runs?.Add(text,props);
                                value.Append(mark).Append(text).Append(mark);
                            }
                            if (field.Name == "br" && field.Attr("type") is "page" or "column" ||
                                field.Name == "lastRenderedPageBreak" && (value.Length == 0 || value[^1] != '\f')) runs?.Break();
                            if (field.Name == "noBreakHyphen") value.Append('\u2011');
                            if (field.Name == "softHyphen") value.Append('\u00ad');
                            if (field.Name == "tab") value.Append('\t');
                            if (field.Name is "br" or "cr") value.Append(field.Attr("type") switch { "page" => '\f', "column" => '\v', _ => '\n' });
                            if (field.Name == "lastRenderedPageBreak" && (value.Length == 0 || value[^1] != '\f')) value.Append('\f');
                            if (field.Name is "footnoteReference" or "endnoteReference")
                            {
                                pageText?.Register(field,section);
                                string marker = "[^"+field.Attr("id")+"]";
                                if (tablePreview && pageText != null)
                                {
                                    string noteLabel = pageText.Mark(field);
                                    marker = noteLabel.Length > 0 ? "["+noteLabel+"]" : "";
                                }
                                runs?.Add(marker,props,field);
                                value.Append(marker);
                            }
                        }
                        break;
                    case "oMath": case "oMathPara": value.Append('$').Append(item.Text()).Append('$'); break;
                    case "moveTo": case "fldSimple": case "AlternateContent": case "customXml":
                    case "ins": case "sdt": case "sdtContent": case "smartTag": value.Append(InlineText(item,runs,tablePreview)); break;
                }
            }
            return value.ToString();
        }

        void ReadTable(Part table,(int Table,int Row,int Column)? parent = null)
        {
            int id = tableNumber++;
            var rows = new List<IReadOnlyList<string>>();
            var nested = new List<(Part Table,int Row,int Column)>();
            var merges = new List<(int Row,int Column,int Height,int Width)>();
            var vertical = new Dictionary<int,int>();
            var rowSettings = new List<(double Height,bool Exact)>();
            var rowNotes = new Dictionary<int,List<Part>>();
            var cellBorders = new Dictionary<(int Row,int Column),Part>();
            var cellPreviews = new Dictionary<(int Row,int Column),Part>();
            int count = 0, headers = 0;
            foreach (var tr in table.Children.Where(n => n.Name == "tr"))
            {
                var cells = new List<string>();
                foreach (var tc in tr.Children.Where(n => n.Name == "tc"))
                {
                    var props = tc.Child("tcPr");
                    if (props?.Child("tcBorders") is { } edgesForCell)
                        cellBorders[(rows.Count,cells.Count)] = edgesForCell;
                    int span = int.TryParse(props?.Child("gridSpan")?.Attr("val"), out int s) ? Math.Max(1, s) : 1;
                    if (span > 250000 - count) throw new InvalidDataException("Word cell limit.");
                    count += span;
                    string value = string.Join("\n", tc.Children.Where(n => n.Name == "p").Select(n => InlineText(n).Trim()));
                    if (pageText != null && value.Contains("[^",StringComparison.Ordinal))
                    {
                        bool marked = false;
                        foreach (var paragraph in tc.Children.Where(n=>n.Name == "p"))
                        foreach (var reference in paragraph.All("footnoteReference").Concat(paragraph.All("endnoteReference")))
                        {
                            if (!rowNotes.TryGetValue(rows.Count,out var refs)) rowNotes[rows.Count] = refs = [];
                            refs.Add(reference);
                            marked = true;
                        }
                        if (marked) cellPreviews[(rows.Count,cells.Count)] = tc;
                    }
                    if (props?.Child("vMerge") is { } merge && merge.Attr("val") != "restart" && rows.Count > 0 && rows[^1].Count > cells.Count)
                        value = rows[^1][cells.Count];
                    if (props?.Child("vMerge") is { } vm && vm.Attr("val") != "restart" &&
                        vertical.TryGetValue(cells.Count,out int above) && merges[above].Width == span &&
                        merges[above].Row+merges[above].Height == rows.Count)
                    {
                        var prev = merges[above];
                        merges[above] = (prev.Row,prev.Column,prev.Height+1,prev.Width);
                    }
                    else if (span > 1 || props?.Child("vMerge")?.Attr("val") == "restart")
                    {
                        if (props?.Child("vMerge") != null) vertical[cells.Count] = merges.Count;
                        merges.Add((rows.Count,cells.Count,1,span));
                    }
                    cells.Add(value);
                    for (int j = 1; j < span; j++) cells.Add("");
                    foreach (var child in tc.Children.Where(n => n.Name == "tbl")) nested.Add((child,rows.Count,cells.Count-span));
                }
                if (cells.Count > 0)
                {
                    if (rows.Count == headers && Enabled(tr.Child("trPr")?.Child("tblHeader"))) headers++;
                    var height = tr.Child("trPr")?.Child("trHeight");
                    double points = Twips(height,"val");
                    rowSettings.Add((points,points > 0 && height?.Attr("hRule") == "exact"));
                    rows.Add(cells.AsReadOnly());
                }
            }
            if (rows.Count > 0)
            {
                var block = DocumentTable.FromWord(rows,merges) with { WordTable = (id,0), ContainingCell = parent, Source = main, PageNumber = page };
                if (page != null && section < sections.Length && sections[section].Child("pgSz") is { } size &&
                    count <= wordBudget && int.TryParse(size.Attr("w"),out int twips))
                {
                    var margins = sections[section].Child("pgMar");
                    double Margin(string key) => int.TryParse(margins?.Attr(key),out int n) ? Math.Max(0,n/20d) : 72;
                    double area = twips/20d-Margin("left")-Margin("right");
                    double top = Margin("top");
                    double bottom = !savedPages && int.TryParse(size.Attr("h"),out int height) ? height/20d-Margin("bottom") : top;
                    void UpdateTableBounds()
                    {
                        if (pageText != null) (top,bottom) = pageText.Bounds(page.Value,section);
                        if (cursorPage != page) { cursorPage = page; cursor = top; }
                    }
                    UpdateTableBounds();
                    if (Frame(area).Width > 0)
                    {
                        int columns = rows.Max(r => r.Count);
                        var widths = table.Child("tblGrid")?.All("gridCol")
                            .Select(col => int.TryParse(col.Attr("w"),out int w) && w > 0 ? (double)w : 0).ToArray();
                        var edges = new double[columns+1];
                        bool fixedGrid = widths?.Length == columns && widths.All(w => w > 0);
                        for (int i = 0; i < columns; i++) edges[i+1] = edges[i]+(fixedGrid ? widths![i] : 1);
                        var properties = table.Child("tblPr");
                        string tableStyle = properties?.Child("tblStyle")?.Attr("val") ?? "";
                        Part? Setting(string name) => properties?.Child(name) ?? Inherited(tableStyle,"tblPr",name) ?? defaultTable?.Child(name);
                        var padding = Setting("tblCellMar");
                        double padLeft = Twips(padding?.Child("left") ?? padding?.Child("start"),"w",2);
                        double padRight = Twips(padding?.Child("right") ?? padding?.Child("end"),"w",2);
                        var border = Setting("tblBorders");
                        bool drawGrid = border != null || cellBorders.Count > 0;
                        static Part? Edge(Part? borders,string side) => borders?.Child(side) ??
                            (side == "left" ? borders?.Child("start") : side == "right" ? borders?.Child("end") : null);
                        double cellSize = int.TryParse(defaultRun?.Child("sz")?.Attr("val"),out int half) && half is > 0 and <= 400 ? half/2d : 10;
                        string family = FamilyName(defaultRun?.Child("rFonts"),"ascii");
                        var face = file.Layout.Resolve(family);
                        var cellMetrics = face.WordMetrics(' ');
                        bool measuredCell = cellMetrics != PdfTrueType.WordMetrics.Default;
                        double natural = cellSize*(cellMetrics.Ascent+cellMetrics.Descent+cellMetrics.Gap);
                        double leading = LineHeight(defaultSpacing,cellSize,natural,measuredCell);
                        double rowHeight = defaultSpacing == null ? Math.Max(16,leading) : Math.Max(cellSize,leading)+
                            Twips(defaultSpacing,"before")+Twips(defaultSpacing,"after");
                        double inset = defaultSpacing == null ? 2 : Twips(defaultSpacing,"before")+
                            (measuredCell ? 0 : Math.Max(0,leading-natural)/2);
                        var heights = new double[rows.Count];
                        var wrapped = new Dictionary<(int Row,int Column),List<string>>();
                        // Measure only the next indivisible group. A column change
                        // can alter the available width and its line breaks.
                        double Measure(int start,int end,double unit)
                        {
                            for (int i = start; i < end; i++)
                            {
                                var setting = rowSettings[i];
                                heights[i] = setting.Exact ? setting.Height : Math.Max(setting.Height,rowHeight);
                            }
                            for (int i = start; i < end; i++)
                            for (int j = 0; j < rows[i].Count; j++)
                            {
                                var cell = block.CellSpan(i,j);
                                if (cell.Row != i || cell.Column != j) continue;
                                double usable = (edges[j+cell.Width]-edges[j])*unit-padLeft-padRight;
                                if (usable <= 0 || rows[i][j].Length == 0) continue;
                                string preview = cellPreviews.TryGetValue((i,j),out var source)
                                    ? string.Join("\n",source.Children.Where(n=>n.Name=="p").Select(n=>InlineText(n,tablePreview:true).Trim()))
                                    : rows[i][j];
                                string value = Inline.Render(preview,false);
                                var text = face.Wrap(value,usable,cellSize,256);
                                wrapped[(i,j)] = text;
                                double extra = rowHeight+Math.Max(0,text.Count-1)*leading;
                                int grow = -1;
                                for (int k = i; k < i+cell.Height; k++)
                                {
                                    extra -= heights[k];
                                    if (!rowSettings[k].Exact) grow = k;
                                }
                                if (extra > 0 && grow >= 0) heights[grow] += extra;
                            }
                            double sum = 0;
                            for (int i = start; i < end; i++) sum += heights[i];
                            return sum;
                        }
                        var join = new bool[rows.Count+1];
                        foreach (var span in merges)
                            for (int j = 1; j < span.Height; j++) join[span.Row+j] = true;
                        if (headers >= rows.Count || join[headers]) headers = 0;
                        // Keep the header with at least one body group.
                        if (headers > 0) join[headers] = true;
                        int first = 0;
                        long budget = 16*1024*1024;
                        wordBudget -= count;
                        while (first < rows.Count)
                        {
                            var frame = Frame(area);
                            double unit = frame.Width/edges[^1];
                            int repeated = first == 0 ? 0 : headers;
                            double available = !savedPages && bottom > top ? bottom-cursor : double.PositiveInfinity;
                            double used = repeated == 0 ? 0 : Measure(0,repeated,unit);
                            int stop = first;
                            while (stop < rows.Count)
                            {
                                int next = Math.Max(stop+1,headers+1);
                                while (join[next]) next++;
                                List<Part>? notes = null;
                                for (int r = stop; r < next; r++)
                                    if (rowNotes.TryGetValue(r,out var refs)) (notes ??= []).AddRange(refs);
                                pageText?.Prepare(page.Value,notes);
                                double needed = Measure(stop,next,unit);
                                if (used+needed > available+.0001)
                                {
                                    if (stop > first || cursor > top) break;
                                    if (repeated > 0 && needed <= available)
                                    {
                                        used = 0;
                                        repeated = 0;
                                    }
                                    else file.Layout.Warn("word-row-overflow");
                                }
                                if (pageText != null)
                                {
                                    if (!pageText.Accept(page.Value,cursor+used+needed,notes)) break;
                                    if (!savedPages) available = pageText.Bounds(page.Value,section).Bottom-cursor;
                                }
                                stop = next;
                                used += needed;
                            }
                            if (stop == first)
                            {
                                Advance();
                                UpdateTableBounds();
                                continue;
                            }
                            var part = block;
                            if (first != 0 || stop != rows.Count)
                            {
                                var slice = rows.GetRange(0,repeated);
                                slice.AddRange(rows.GetRange(first,stop-first));
                                var spans = new List<(int,int,int,int)>();
                                for (int r = 0; r < slice.Count; r++)
                                for (int c = 0; c < slice[r].Count; c++)
                                {
                                    int original = r < repeated ? r : r+first-repeated;
                                    var cell = block.CellSpan(original,c);
                                    if (cell.Row == original && cell.Column == c && (cell.Width > 1 || cell.Height > 1))
                                        spans.Add((r,c,cell.Height,cell.Width));
                                }
                                part = DocumentTable.FromWord(slice,spans) with
                                    { WordTable = (id,repeated), ContainingCell = parent, Source = main };
                            }
                            if ((budget -= part.Text.Length) < 0) throw new InvalidDataException("Expanded Word header limit.");
                            double left = Margin("left")+frame.Offset;
                            var offsets = new double[part.Rows.Count+1];
                            offsets[0] = cursor;
                            for (int r = 0; r < part.Rows.Count; r++)
                                offsets[r+1] = offsets[r]+heights[r < repeated ? r : first+r-repeated];
                            if (!borders.TryGetValue(page.Value,out var lines)) borders[page.Value] = lines = [];
                            var words = new List<DocumentWord>();
                            for (int r = 0; r < part.Rows.Count; r++)
                            for (int c = 0; c < part.Rows[r].Count; c++)
                            {
                                var span = part.CellSpan(r,c);
                                if (span.Row != r || span.Column != c) continue;
                                double x = left+edges[c]*unit, y = offsets[r], end = left+edges[c+span.Width]*unit, lower = offsets[r+span.Height];
                                int row = r < repeated ? r : first+r-repeated;
                                if (drawGrid && lines.Count < 20000)
                                {
                                    var cell = cellBorders.GetValueOrDefault((row,c));
                                    void Draw(Part? edge,double x1,double y1,double x2,double y2)
                                    {
                                        if (edge == null || edge.Attr("val") is "none" or "nil" or "") return;
                                        int ink = edge.Attr("color") is { Length: 6 } hex &&
                                            int.TryParse(hex,System.Globalization.NumberStyles.HexNumber,
                                                System.Globalization.CultureInfo.InvariantCulture,out int rgb) ? rgb : 0x888888;
                                        double thickness = int.TryParse(edge.Attr("sz"),out int sz) && sz is >= 2 and <= 96 ? sz/8d : .5;
                                        lines.Add(new(x1,y1,x2,y2,ink,thickness,false));
                                    }
                                    Part? Adjacent(int dr,int dc,string side)
                                    {
                                        if (dr < 0 || dc < 0 || dc >= part.Rows[dr].Count) return null;
                                        var adjacent = part.CellSpan(dr,dc);
                                        int source = adjacent.Row < repeated ? adjacent.Row : first+adjacent.Row-repeated;
                                        return Edge(cellBorders.GetValueOrDefault((source,adjacent.Column)),side);
                                    }
                                    Draw(Edge(cell,"top") ?? Adjacent(r-1,c,"bottom") ?? Edge(border,r==0 ? "top" : "insideH"),x,y,end,y);
                                    Draw(Edge(cell,"left") ?? Adjacent(r,c-1,"right") ?? Edge(border,c==0 ? "left" : "insideV"),x,y,x,lower);
                                    if (c+span.Width == columns) Draw(Edge(cell,"right") ?? Edge(border,"right"),end,y,end,lower);
                                    if (r+span.Height == part.Rows.Count) Draw(Edge(cell,"bottom") ?? Edge(border,"bottom"),x,lower,end,lower);
                                    Draw(Edge(cell,"tl2br"),x,y,end,lower);
                                    Draw(Edge(cell,"tr2bl"),x,lower,end,y);
                                }
                                if (end-x <= padLeft+padRight || !wrapped.TryGetValue((row,c),out var text)) continue;
                                double at = y+Math.Min(inset,Math.Max(0,lower-y-cellSize));
                                foreach (string value in text)
                                {
                                    if (at+cellSize > lower+.0001) { file.Layout.Warn("text-clipped"); break; }
                                    if (value.Length > 0)
                                    {
                                        var shaped = face.Shape(value);
                                        double width = Math.Min(end-x-padLeft-padRight,shaped == null
                                            ? face.Measure(value,cellSize) : shaped.Sum(g=>g.Advance)*cellSize);
                                        words.Add(new(value,new(x+padLeft,at,x+padLeft+width,at+cellSize))
                                        {
                                            Style = new(family,cellSize,0),
                                            Glyphs = OfficeLayout.Face.Place(shaped,x+padLeft,at,cellSize,width,0,cellMetrics.Ascent)
                                        });
                                    }
                                    at += leading;
                                }
                            }
                            part = part with { PageNumber = page, Box = new(left,cursor,left+frame.Width,offsets[^1]), Words = words.AsReadOnly() };
                            first = stop;
                            if (first == rows.Count) { block = part; cursor = offsets[^1]+6; }
                            else
                            {
                                file.Blocks.Add(part);
                                Advance();
                                UpdateTableBounds();
                            }
                        }
                    }
                }
                file.Blocks.Add(block);
            }
            foreach (var child in nested) ReadTable(child.Table,(id,child.Row,child.Column));
        }

        static bool Enabled(Part? part) => part != null && part.Attr("val") is not ("0" or "false" or "off");
    }

    private static string Label(int number, string? format)
    {
        string text = "";
        if (format is "upperLetter" or "lowerLetter" && number > 0)
        {
            while (number > 0) { number--; text = (char)('A' + number % 26) + text; number /= 26; }
        }
        else if (format is "upperRoman" or "lowerRoman" && number is > 0 and <= 3999)
        {
            foreach (var (amount, symbol) in new (int, string)[] { (1000,"M"),(900,"CM"),(500,"D"),(400,"CD"),
                (100,"C"),(90,"XC"),(50,"L"),(40,"XL"),(10,"X"),(9,"IX"),(5,"V"),(4,"IV"),(1,"I") })
                while (number >= amount) { text += symbol; number -= amount; }
        }
        else return number.ToString(format == "decimalZero" ? "D2" : "D", System.Globalization.CultureInfo.InvariantCulture);
        return format is "lowerLetter" or "lowerRoman" ? text.ToLowerInvariant() : text;
    }
}
