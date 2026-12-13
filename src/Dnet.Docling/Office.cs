using System.Globalization;

namespace Dnet.Docling;

internal static class Office
{
    internal static void Sheets(Package file)
    {
        const string main = "xl/workbook.xml";
        var rel = file.Relations(main);
        string[] strings = file.Optional("xl/sharedStrings.xml").All("si").Select(n => n.Text()).ToArray();

        long remaining = 16_000_000;
        var book = file.Xml(main);
        bool epoch1904 = book.All("workbookPr").FirstOrDefault()?.Attr("date1904") is "1" or "true";
        var styles = file.Optional("xl/styles.xml");
        var preview = new SheetPreview(styles);
        var custom = new Dictionary<string,string>();
        foreach (var format in styles.All("numFmt"))
        {
            string code = format.Attr("formatCode");
            if (code.Length is > 0 and <= 48 && code.All(c => "0#,.%".Contains(c)) && code.Contains('0'))
                custom[format.Attr("numFmtId")] = code;
            else if (code.Length is > 0 and <= 48 && code.All(c => "yYdDmMhHsS/: -[]".Contains(c)))
                custom[format.Attr("numFmtId")] = code.ToLowerInvariant();
        }
        var formats = styles.All("cellXfs").FirstOrDefault()?.All("xf")
            .Select(x => x.Attr("numFmtId")).ToArray() ?? [];
        var sheets = book.All("sheet").Select((descriptor,i) =>
        {
            string path = rel.GetValueOrDefault(descriptor.Attr("id")) ?? $"xl/worksheets/sheet{i+1}.xml";
            return (Name: descriptor.Attr("name"), Path: path, Xml: file.Xml(path));
        }).ToList();
        var formulas = new Dictionary<string,SheetFormula>(StringComparer.OrdinalIgnoreCase);
        var names = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name,_,xml) in sheets)
            if (!formulas.TryAdd(name,new SheetFormula(xml,formulas,names))) throw new InvalidDataException("Duplicate worksheet name.");
        foreach (var definition in book.All("definedName"))
        {
            string key = definition.Attr("name"), scope = definition.Attr("localSheetId");
            if (key.Length is 0 or > 255) continue;
            var target = names;
            if (scope.Length != 0)
            {
                if (!int.TryParse(scope,out int index) || (uint)index >= sheets.Count) continue;
                target = formulas[sheets[index].Name].LocalNames;
            }
            string expression = definition.Text().Trim();
            if (expression.Length is > 0 and <= 4096) target.TryAdd(key,expression);
            else if (key.Equals("_xlnm.Print_Area",StringComparison.OrdinalIgnoreCase)) target.TryAdd(key,"");
        }
        foreach (var (name,path,xml) in sheets)
        {
            file.Blocks.Add(new(BlockKind.Heading, name, 1) { Source = path, SheetHeading = true });
            var rows = new List<IReadOnlyList<string>>();
            var formula = formulas[name];
            var merges = xml.All("mergeCell").Select(m => SheetFormula.Merge(m.Attr("ref"))).ToList();
            var widths = new Dictionary<int,int>();
            foreach (var ((col,row),_) in formula.Cells) widths[row] = Math.Max(widths.GetValueOrDefault(row),col);
            int last = widths.Keys.DefaultIfEmpty().Max(), columns = widths.Values.DefaultIfEmpty().Max();
            long mergedArea = 0;
            foreach (var span in merges)
            {
                last = Math.Max(last,span.Row+span.Height);
                columns = Math.Max(columns,span.Column+span.Width);
                if ((mergedArea += (long)span.Height*span.Width) > 250000) throw new InvalidDataException("Too many merged cells.");
                for (int r = span.Row+1; r <= span.Row+span.Height; r++)
                    widths[r] = Math.Max(widths.GetValueOrDefault(r),span.Column+span.Width);
            }
            if ((long)columns*last > 250000) throw new InvalidDataException("Sheet too large.");
            var grid = new string[last][];
            for (int r = 0; r < last; r++)
            {
                grid[r] = new string[widths.GetValueOrDefault(r+1,1)];
                Array.Fill(grid[r],"");
                rows.Add(Array.AsReadOnly(grid[r]));
            }
            foreach (var ((col,row),cell) in formula.Cells)
            {
                string value = cell.Child("v")?.Text() ?? "";
                if (cell.Attr("t") == "s")
                {
                    if (!int.TryParse(value, out int index) || index < 0 || index >= strings.Length)
                        throw new InvalidDataException("Unknown shared string.");
                    value = strings[index];
                }
                else if (cell.Child("is") is { } inline) value = inline.Text();
                else if (cell.Attr("t") == "b")
                {
                    if (value.Length == 0 && cell.Child("f") is { } boolean)
                        value = formula.Value(cell) is double flag ? flag == 0 ? "FALSE" : "TRUE" : "="+boolean.Text();
                    else value = value is "1" or "true" ? "TRUE" : "FALSE";
                }
                else
                {
                    if (value.Length == 0 && cell.Child("f") is { } expression)
                        value = formula.Value(cell)?.ToString("G15",CultureInfo.InvariantCulture)
                            ?? "="+expression.Text();
                    if (cell.Attr("t") is "" or "n" && int.TryParse(cell.Attr("s"), out int style) && (uint)style < formats.Length)
                        value = FormatNumber(value, formats[style], epoch1904, custom.GetValueOrDefault(formats[style]));
                }
                if (value.StartsWith('=') && cell.Child("f") != null && cell.Child("v")?.Text() is null or "")
                    file.Layout.Warn("sheet-formula");
                if ((remaining -= value.Length) < 0) throw new InvalidDataException("Expanded text limit.");
                grid[row-1][col-1] = value;
            }
            var canvases = new List<(Part Canvas,string Path)>();
            var anchors = new List<Part>();
            if (xml.All("drawing").Any())
            {
                var links = file.Relations(path);
                foreach (var drawing in xml.All("drawing"))
                    if (links.TryGetValue(drawing.Attr("id"),out var part) && file.Has(part))
                    {
                        var canvas = file.Xml(part);
                        canvases.Add((canvas,part));
                        foreach (var anchor in canvas.All("twoCellAnchor").Concat(canvas.All("oneCellAnchor")))
                        {
                            if (!anchor.All("chart").Any()) continue;
                            if (anchors.Count >= 4096) throw new InvalidDataException("Too many chart anchors.");
                            anchors.Add(anchor);
                        }
                    }
            }
            int? sheetPage = null;
            var placements = new List<SheetPreview.ChartPlacement>();
            if (rows.Count > 0)
            {
                var table = DocumentTable.FromWord(rows,merges) with { Source = name };
                file.Blocks.Add(preview.Layout(file,table,xml,formula,grid,columns,merges,anchors,placements));
                sheetPage = file.Blocks[^1].PageNumber;
            }
            var layers = new Dictionary<int,List<DocumentShape>>();
            var frames = new Dictionary<Part,List<ChartFrame>>();
            foreach (var (reference,number,box,visible,clip) in placements)
            {
                if (!layers.TryGetValue(number,out var layer)) layers[number] = layer = file.Pages[number-1].Shapes.ToList();
                if (!frames.TryGetValue(reference,out var parts)) frames[reference] = parts = [];
                parts.Add(new(number,box,layer,visible,clip));
            }
            foreach (var (canvas,part) in canvases) Charts(file,canvas,file.Relations(part),sheetPage,frames);
            foreach (var (number,layer) in layers)
                file.Pages[number-1] = file.Pages[number-1] with { Shapes = layer.AsReadOnly() };
        }
    }

    private static string FormatNumber(string value, string id, bool epoch1904, string? custom)
    {
        var culture = CultureInfo.InvariantCulture;
        if (!double.TryParse(value, NumberStyles.Float, culture, out double n) || !double.IsFinite(n)) return value;
        if (custom?.Contains('0') == true) return n.ToString(custom,culture);
        if (n is >= 0 and < 2957000)
        {
            if (id == "46" || custom == "[h]:mm:ss")
            {
                long seconds = (long)Math.Round(n*86400,MidpointRounding.AwayFromZero);
                return string.Create(culture,$"{seconds/3600}:{seconds/60%60:D2}:{seconds%60:D2}");
            }
            if (id is "18" or "19" or "45" or "47")
                return DateTime.MinValue.AddDays(n%1).ToString(id switch
                    { "18" => "h:mm tt", "19" => "h:mm:ss tt", "45" => "mm:ss", _ => "mmss.f" },culture);
            if (custom != null && !custom.Contains('[') && !custom.Contains(']') &&
                custom.Length > 1 && (custom.Contains('d') || custom.Contains('y') || custom.Contains(':')))
            {
                if (!epoch1904 && (int)n == 60) return "1900-02-29"+(custom.Contains(':') ? Time() : "");
                var instant = new DateTime(epoch1904 ? 1904 : 1900,1,1).AddDays(epoch1904 ? n : n-(n < 60 ? 1 : 2));
                int timeStart = custom.IndexOf('h');
                if (timeStart < 0) timeStart = custom.Contains(':') ? 0 : custom.Length;
                string pattern = custom[..timeStart].Replace('m','M')+custom[timeStart..].Replace('h','H');
                return instant.ToString(pattern,culture);
            }
        }
        if (id is "14" or "15" or "16" or "17" or "22" && n is >= 0 and < 2957000)
        {
            if (!epoch1904 && (int)n == 60) return "1900-02-29" + (id == "22" ? Time() : "");
            var date = new DateTime(epoch1904 ? 1904 : 1900, 1, 1).AddDays(epoch1904 ? n : n - (n < 60 ? 1 : 2));
            return date.ToString(id == "22" ? "yyyy-MM-dd HH:mm" : "yyyy-MM-dd", culture);
        }
        string Time() => " " + DateTime.MinValue.AddDays(n % 1).ToString("HH:mm", culture);
        return id switch
        {
            "1" => n.ToString("0", culture), "2" => n.ToString("0.00", culture),
            "3" => n.ToString("#,##0", culture), "4" => n.ToString("#,##0.00", culture),
            "9" => n.ToString("0%", culture), "10" => n.ToString("0.00%", culture),
            "20" or "21" when n >= 0 => DateTime.MinValue.AddDays(n % 1).ToString(id == "20" ? "HH:mm" : "HH:mm:ss", culture),
            _ => value
        };
    }

    internal static void Slides(Package file)
    {
        const string main = "ppt/presentation.xml";
        var rel = file.Relations(main);
        var document = file.Xml(main);
        var size = document.All("sldSz").FirstOrDefault();
        var templates = new Dictionary<string,Dictionary<string,Part>>();
        var masters = new Dictionary<string,string>();
        var artwork = new Dictionary<string,Part>();
        var decorations = new Dictionary<Part,List<(Part Style,PdfMatrix Frame)>>();
        int artworkBudget = 50000, pathBudget = 300000;
        var themes = new Dictionary<string,Dictionary<string,int>>();
        var typefaces = new Dictionary<string,(string? Major,string? Minor)>();
        int page = 0;
        // Section extensions repeat slide ids without presentation relationships.
        var presentation = document.Child("presentation") ?? document;
        var slideIds = presentation.Child("sldIdLst") ?? presentation;
        foreach (var id in slideIds.Children.Where(item=>item.Name == "sldId"))
        {
            string path = rel.GetValueOrDefault(id.Attr("r:id")) ?? $"ppt/slides/slide{page + 1}.xml";
            var slide = file.Xml(path);
            if (slide.All("timing").Any()) file.Layout.Warn("slide-animation");
            var media = file.Relations(path);
            string layoutPath = TemplatePath(media,"ppt/slideLayouts/");
            var layout = Template(layoutPath,false);
            string masterPath = masters.GetValueOrDefault(layoutPath) ?? "";
            var master = Template(masterPath,true);
            var layoutArt = artwork.GetValueOrDefault(layoutPath);
            var masterArt = artwork.GetValueOrDefault(masterPath);
            var textStyles = masterArt?.All("txStyles").FirstOrDefault();
            var colorMap = slide.All("overrideClrMapping").FirstOrDefault() ??
                (slide.All("masterClrMapping").Any() ? null : layoutArt?.All("overrideClrMapping").FirstOrDefault()) ??
                masterArt?.All("clrMap").FirstOrDefault();
            if (!themes.TryGetValue(masterPath,out var colors))
            {
                themes[masterPath] = colors = [];
                string theme = masterPath.Length == 0 ? "" : TemplatePath(file.Relations(masterPath),"ppt/theme/");
                if (theme.Length > 0)
                {
                    var design = file.Xml(theme);
                    if (design.All("clrScheme").FirstOrDefault() is { } scheme)
                        foreach (var slot in scheme.Children)
                            if (Color(slot) is int value) colors[slot.Name] = value;
                    var fonts = design.All("fontScheme").FirstOrDefault();
                    typefaces[masterPath] = (fonts?.Child("majorFont")?.Child("latin")?.Attr("typeface"),
                        fonts?.Child("minorFont")?.Child("latin")?.Attr("typeface"));
                }
            }
            int? Color(Part? fill)
            {
                string? hex = fill?.Child("srgbClr")?.Attr("val") ?? fill?.Child("sysClr")?.Attr("lastClr");
                if (hex?.Length == 6 && int.TryParse(hex,NumberStyles.HexNumber,CultureInfo.InvariantCulture,out int rgb)) return rgb;
                string? key = fill?.Child("schemeClr")?.Attr("val");
                if (key == null) return null;
                key = colorMap?.Attr(key) is { Length: > 0 } mapped ? mapped : key switch
                {
                    "tx1" => "dk1", "tx2" => "dk2", "bg1" => "lt1", "bg2" => "lt2", _ => key
                };
                if (!colors.TryGetValue(key,out rgb)) return null;
                foreach (var effect in fill!.Child("schemeClr")!.Children)
                {
                    if (effect.Name is not ("shade" or "tint") || !int.TryParse(effect.Attr("val"),out int amount) ||
                        amount is < 0 or > 100000) continue;
                    double fraction = amount/100000d;
                    int Mix(int c) => (int)Math.Round((c&255)*fraction+(effect.Name == "tint" ? 255*(1-fraction) : 0));
                    rgb = Mix(rgb>>16)<<16 | Mix(rgb>>8)<<8 | Mix(rgb);
                }
                return rgb;
            }
            page++;
            file.Pages.Add(new(page, Points(size, "cx"), Points(size, "cy")));
            var shapes = new List<DocumentShape>();
            var backgroundStyle = slide.All("bgPr").FirstOrDefault() ?? layoutArt?.All("bgPr").FirstOrDefault() ??
                masterArt?.All("bgPr").FirstOrDefault();
            if (Color(backgroundStyle?.Child("solidFill")) is int background)
                shapes.Add(new(0,0,file.Pages[^1].Width,file.Pages[^1].Height,background,0,true));
            if (slide.Child("sld")?.Attr("showMasterSp") is not ("0" or "false") &&
                layoutArt?.Child("sldLayout")?.Attr("showMasterSp") is not ("0" or "false")) DrawTemplate(masterArt);
            DrawTemplate(layoutArt);

            void DrawTemplate(Part? template)
            {
                if (template == null || artworkBudget <= 0) return;
                if (!decorations.TryGetValue(template,out var items))
                {
                    items = decorations[template] = [];
                    var parents = SlideGeometry.Groups(template);
                    foreach (var shape in template.All("sp").Concat(template.All("cxnSp")))
                    {
                        if (shape.All("ph").Any() || shape.Child("spPr") is not { } style ||
                            style.Child("xfrm") is not { } transform || transform.Child("off") is not { } off ||
                            transform.Child("ext") is not { } extent) continue;
                        var frame = SlideGeometry.Frame(transform,parents.GetValueOrDefault(shape,PdfMatrix.Identity),off,extent);
                        items.Add((style,frame));
                    }
                }
                foreach (var (style,frame) in items)
                {
                    if (--artworkBudget < 0) return;
                    SlideGeometry.Draw(style,frame,shapes,Color,file.Layout,ref pathBudget);
                }
            }
            var groups = SlideGeometry.Groups(slide);
            foreach (var shape in slide.All("sp").Concat(slide.All("cxnSp")))
            {
                var (title,box,transform) = Placement(shape);
                var (role,inherited,ancestor) = Hierarchy(shape);
                var body = shape.Child("txBody");
                var layoutBody = inherited?.Child("txBody");
                var masterBody = ancestor?.Child("txBody");
                var defaults = textStyles?.Child(title ? "titleStyle" :
                    ancestor != null || inherited != null || role == "body" ? "bodyStyle" : "otherStyle");
                Part?[] bodyStyles = [body?.Child("bodyPr"),layoutBody?.Child("bodyPr"),masterBody?.Child("bodyPr")];
                string? Property(string name) => bodyStyles.Select(b=>b?.Attr(name)).FirstOrDefault(a=>!string.IsNullOrEmpty(a));
                double Inset(string name) => int.TryParse(Property(name),out int value) ? Math.Max(0,value/12700d) : 0;
                string? anchor = Property("anchor");
                if (transform is { } matrix && shape.Child("spPr") is { } styleProps)
                    SlideGeometry.Draw(styleProps,matrix,shapes,Color,file.Layout,ref pathBudget);
                var paragraphs = shape.All("p").ToList();
                var fit = bodyStyles.SelectMany(b=>b?.Children ?? []).FirstOrDefault(c=>c.Name is "spAutoFit" or "noAutofit" or "normAutofit");
                bool normal = fit?.Name == "normAutofit";
                bool grow = fit?.Name == "spAutoFit";
                double fontScale = normal && int.TryParse(fit?.Attr("fontScale"),out int scale) && scale is > 0 and <= 100000 ? scale/100000d : 1;
                double reduction = normal && int.TryParse(fit?.Attr("lnSpcReduction"),out int percent) && percent is >= 0 and <= 20000 ? percent/100000d : 0;
                bool overflow = grow || !normal && Property("vertOverflow") is null or "overflow";
                bool wrap = Property("wrap") != "none";
                double flow = 0;
                foreach (var paragraph in paragraphs)
                {
                    string value = paragraph.Text().Trim();
                    if (value.Length == 0) continue;
                    var text = new DocumentBlock(title ? BlockKind.Heading : BlockKind.Paragraph,value,title ? 1 : 0,page)
                        { Source = path, Box = box };
                    if (box != null && box.Right > box.Left && box.Bottom > box.Top)
                    {
                        var direct = paragraph.Child("pPr");
                        string level = "lvl"+(int.TryParse(direct?.Attr("lvl"),out int n) && n is >= 0 and < 9 ? n+1 : 1)+"pPr";
                        Part?[] cascade = [direct,body?.Child("lstStyle")?.Child(level),layoutBody?.Child("lstStyle")?.Child(level),
                            masterBody?.Child("lstStyle")?.Child(level),defaults?.Child(level)];
                        var runs = cascade.Select(c=>c?.Child("defRPr")).Prepend(paragraph.All("rPr").FirstOrDefault()).ToArray();
                        var sizeText = runs.Select(c=>c?.Attr("sz")).FirstOrDefault(v=>!string.IsNullOrEmpty(v));
                        double font = int.TryParse(sizeText,out int sz) && sz is > 0 and <= 40000
                            ? sz/100d : title ? 32 : 18;
                        font = Math.Max(.1,font*fontScale);
                        double top = box.Top+Inset("tIns"), left = box.Left+Inset("lIns");
                        double row = (box.Bottom-Inset("bIns")-top)/paragraphs.Count;
                        double y = top+flow;
                        flow += row;
                        string? face = runs.Select(c=>c?.Child("latin")?.Attr("typeface")).FirstOrDefault(v=>!string.IsNullOrEmpty(v));
                        var themeFonts = typefaces.GetValueOrDefault(masterPath);
                        face = face switch { "+mj-lt"=>themeFonts.Major ?? face, "+mn-lt"=>themeFonts.Minor ?? face,_=>face };
                        int? ink = runs.Select(c=>Color(c?.Child("solidFill"))).FirstOrDefault(v=>v.HasValue);
                        var style = new DocumentTextStyle(face ?? "",font,ink ?? 0);
                        var metrics = file.Layout.Resolve(style.Font,
                            runs.Select(c=>c?.Attr("b")).FirstOrDefault(v=>!string.IsNullOrEmpty(v)) is "1" or "true",
                            runs.Select(c=>c?.Attr("i")).FirstOrDefault(v=>!string.IsNullOrEmpty(v)) is "1" or "true");
                        double space = box.Right-Inset("rIns")-left;
                        if (space <= 0 || row <= 0)
                        {
                            file.Layout.Warn("text-clipped");
                            file.Blocks.Add(text);
                            continue;
                        }
                        double spacing = normal ? 1.2-reduction : 1;
                        if (normal)
                        {
                            // Stored scales assume the original font metrics. Refit when a
                            // substitute needs more space, keeping the supplied scale as a cap.
                            bool Fits(double size)
                            {
                                int count = (int)Math.Clamp(row/(size*spacing),0,256);
                                return count > 0 && (wrap ? metrics.TryWrap(value,space,size,count,out _)
                                    : metrics.Measure(value,size) <= space);
                            }
                            if (!Fits(font))
                            {
                                double lower = Math.Min(6,font), upper = font;
                                if (Fits(lower))
                                    for (int step=0; step<8; step++)
                                    {
                                        double mid = (lower+upper)/2;
                                        if (Fits(mid)) lower = mid;
                                        else upper = mid;
                                    }
                                else file.Layout.Warn("text-clipped");
                                font = lower;
                                style = style with { Size = font };
                            }
                        }
                        double lineHeight = font*spacing;
                        int capacity = (int)Math.Clamp((overflow ? file.Pages[^1].Height-y : row)/lineHeight,1,256);
                        var lines = wrap ? metrics.Wrap(value,space,font,capacity) : [value];
                        if (overflow)
                        {
                            double height = lines.Count*lineHeight;
                            if (y+height > file.Pages[^1].Height+.01) file.Layout.Warn("text-clipped");
                            flow += Math.Max(0,height-row);
                            row = Math.Max(row,height);
                            if (grow) text = text with { Box = box with { Bottom = Math.Max(box.Bottom,y+row+Inset("bIns")) } };
                        }
                        var align = cascade.Select(c=>c?.Attr("algn")).FirstOrDefault(v=>!string.IsNullOrEmpty(v));
                        double available = row-Math.Min(lineHeight*lines.Count,row);
                        y += Math.Min(Math.Max(0,row-font),(lineHeight-font)/2);
                        y += anchor switch { "ctr" => available/2,"b" => available,_ => 0 };
                        var words = new List<DocumentWord>();
                        foreach (var content in lines)
                        {
                            var shaped = metrics.Shape(content);
                            double width = Math.Min(space,shaped == null ? metrics.Measure(content,font) : shaped.Sum(g=>g.Advance)*font);
                            double free = space-width;
                            double x = left+(align switch { "ctr" => free/2,"r" => free,_ => 0 });
                            var bounds = new DocumentBox(x,y,x+width,y+Math.Min(font,row));
                            if (width > 0) words.Add(new(content,bounds) { Style = style,
                                Glyphs = OfficeLayout.Face.Place(shaped,x,y,font,width,style.Rgb) });
                            y += lineHeight;
                        }
                        text = text with { Words = words.AsReadOnly() };
                    }
                    file.Blocks.Add(text);
                }
            }
            var frames = new Dictionary<Part,List<ChartFrame>>();
            foreach (var frame in slide.All("graphicFrame"))
                if (Placement(frame).Box is { } area)
                    foreach (var reference in frame.All("chart")) frames[reference] = [new(page,area,shapes)];
            Charts(file,slide,media,page,frames);
            if (shapes.Count > 0) file.Pages[^1] = file.Pages[^1] with { Shapes = shapes.AsReadOnly() };
            foreach (var table in slide.All("tbl")) Table(file, table, page, false);
            var placed = new HashSet<Part>();
            foreach (var picture in slide.All("pic"))
            {
                var (_,box,transform) = Placement(picture);
                foreach (var blip in picture.All("blip"))
                {
                    if (!placed.Add(blip)) continue;
                    int before = file.Blocks.Count;
                    file.Image(media.GetValueOrDefault(blip.Attr("embed")), picture.All("cNvPr").FirstOrDefault()?.Attr("descr") ?? "", page);
                    if (before != file.Blocks.Count)
                        file.Blocks[^1] = file.Blocks[^1] with
                        {
                            Box = box, Source = path,
                            ImageTransform = transform is { } m ? (m.A,m.B,m.C,m.D,m.E,m.F) : null
                        };
                }
            }
            foreach (var blip in slide.All("blip")) if (!placed.Contains(blip)) file.Image(media.GetValueOrDefault(blip.Attr("embed")), "", page);
            foreach (string notes in media.Values.Where(v => v.StartsWith("ppt/notesSlides/", StringComparison.Ordinal)))
                foreach (var p in file.Optional(notes).All("p"))
                    if (!string.IsNullOrWhiteSpace(p.Text())) file.Blocks.Add(new(BlockKind.Footnote, p.Text(), PageNumber: page) { Source = notes });

            (string Role,Part? Layout,Part? Master) Hierarchy(Part shape)
            {
                var ph = shape.All("ph").FirstOrDefault();
                var inherited = ph == null ? null : layout.GetValueOrDefault(Index(ph));
                string role = ph?.Attr("type") ?? "";
                if (role.Length == 0) role = inherited?.All("ph").FirstOrDefault()?.Attr("type") ?? "";
                var ancestor = ph == null ? null : master.GetValueOrDefault(MasterRole(role));
                return (role,inherited,ancestor);
            }

            (bool Title,DocumentBox? Box,PdfMatrix? Transform) Placement(Part shape)
            {
                var (role,inherited,ancestor) = Hierarchy(shape);
                var own = shape.All("xfrm").FirstOrDefault() ?? shape;
                var fromLayout = inherited?.All("xfrm").FirstOrDefault();
                var fromMaster = ancestor?.All("xfrm").FirstOrDefault();
                Part? Read(string key) => own.Child(key) ?? fromLayout?.Child(key) ?? fromMaster?.Child(key);
                var off = Read("off");
                var ext = Read("ext");
                bool title = role is "title" or "ctrTitle";
                if (off == null || ext == null) return (title,null,null);
                var frame = SlideGeometry.Frame(own,groups.GetValueOrDefault(shape,PdfMatrix.Identity),off,ext);
                return (title,SlideGeometry.Bounds(frame),frame);
            }
        }

        string TemplatePath(Dictionary<string,string> links,string prefix) =>
            links.Values.FirstOrDefault(p => p.StartsWith(prefix,StringComparison.Ordinal) && file.Has(p)) ?? "";

        static string Index(Part ph) => ph.Attr("idx") is { Length: > 0 } id ? id : "0";
        static string MasterRole(string type) => type switch
        {
            "ctrTitle" => "title", "" or "obj" or "subTitle" or "chart" or "tbl" or "pic" => "body", _ => type
        };

        Dictionary<string,Part> Template(string path,bool master)
        {
            if (templates.TryGetValue(path,out var known)) return known;
            var map = templates[path] = new();
            if (path.Length == 0) return map;
            if (!master) masters[path] = TemplatePath(file.Relations(path),"ppt/slideMasters/");
            var template = artwork[path] = file.Xml(path);
            foreach (var shape in template.All("sp"))
                if (shape.All("ph").FirstOrDefault() is { } ph)
                    map.TryAdd(master ? MasterRole(ph.Attr("type")) : Index(ph),shape);
            return map;
        }

        static double Points(Part? part, string key) => long.TryParse(part?.Attr(key), out long n) ? n / 12700d : 0;
    }

    private sealed record ChartFrame(int Page,DocumentBox Box,List<DocumentShape> Shapes,DocumentBox? Visible = null,int Clip = 0);

    private static void Charts(Package file,Part drawing,Dictionary<string,string> links,int? defaultPage,
        Dictionary<Part,List<ChartFrame>> frames)
    {
        foreach (var reference in drawing.All("chart"))
        {
            if (!links.TryGetValue(reference.Attr("id"),out var part) || !file.Has(part)) continue;
            var chart = file.Xml(part);
            var categories = new SortedDictionary<int,string>();
            var series = new List<Dictionary<int,string>>();
            var header = new List<string> { "" };
            foreach (var item in chart.All("ser"))
            {
                if (series.Count == 128) throw new InvalidDataException("Too many chart series.");
                var data = new Dictionary<int,string>();
                var values = item.Child("val") ?? item.Child("yVal");
                if (values == null) continue;
                foreach (var point in values.All("pt"))
                    if (Index(point,out int i))
                    {
                        data[i] = point.Child("v")?.Text() ?? "";
                        categories.TryAdd(i,(i+1).ToString(CultureInfo.InvariantCulture));
                    }
                if (data.Count == 0) continue;
                if ((item.Child("cat") ?? item.Child("xVal")) is { } labels)
                    foreach (var point in labels.All("pt"))
                        if (Index(point,out int i) && point.Child("v") is { } label) categories[i] = label.Text();
                series.Add(data);
                header.Add(item.Child("tx")?.All("v").FirstOrDefault()?.Text() ?? series.Count.ToString(CultureInfo.InvariantCulture));
            }
            if (series.Count == 0) continue;
            if ((long)(categories.Count+1)*header.Count > 250000) throw new InvalidDataException("Chart size limit.");
            var parts = frames.GetValueOrDefault(reference);
            var frame = parts?.FirstOrDefault();
            int? page = frame?.Page ?? defaultPage;
            var title = chart.All("title").FirstOrDefault();
            if (title != null)
            {
                string text = string.Concat(title.All("t").Select(n => n.Text()));
                if (text.Length > 0) file.Blocks.Add(new(BlockKind.Caption,text,PageNumber:page) { Source = part });
            }
            var rows = new List<IReadOnlyList<string>> { header.AsReadOnly() };
            foreach (var (index,label) in categories)
                rows.Add([label,..series.Select(s => s.GetValueOrDefault(index) ?? "")]);
            var bars = chart.All("barChart").FirstOrDefault();
            bool pie = chart.All("pieChart").Any(), line = chart.All("lineChart").Any();
            bool drawn = false;
            if (parts != null)
            {
                if ((long)parts.Count*rows.Count*header.Count > 250000)
                    throw new InvalidDataException("Chart preview size limit.");
                foreach (var item in parts)
                {
                    var shapes = item.Shapes;
                    int before = shapes.Count;
                    if (pie) Pie(rows,item.Box,shapes);
                    else if (bars != null || line) Plot(rows,item.Box,shapes,bars != null,bars?.Child("barDir")?.Attr("val") == "bar");
                    if (shapes.Count == before) continue;
                    if (item == frame) drawn = true;
                    if (item.Visible is not { } area) continue;
                    shapes.Insert(before,new(area.Left,area.Top,area.Right,area.Bottom,0xffffff,0,true));
                    if (item.Clip != 0)
                        for (int i = before; i < shapes.Count; i++)
                            shapes[i] = shapes[i] with { Paint = new DocumentPaint(int.MaxValue,1,"Normal",item.Clip) };
                }
            }
            file.Blocks.Add(DocumentTable.FromWord(rows) with { PageNumber = page, Source = part,
                Box = frame?.Visible ?? frame?.Box, IsBarChart = bars != null, DrawnChart = drawn });
        }
        static bool Index(Part point,out int i) => int.TryParse(point.Attr("idx"),out i) && i is >= 0 and < 250000;
    }

    private static void Pie(List<IReadOnlyList<string>> rows,DocumentBox box,List<DocumentShape> shapes)
    {
        if (rows.Count > 513 || rows.Count < 2 || shapes.Count+rows.Count > 20000) return;
        double radius = Math.Min(box.Right-box.Left,box.Bottom-box.Top)/2;
        if (!(radius > 0)) return;
        double x = (box.Left+box.Right)/2,y = (box.Top+box.Bottom)/2;
        var values = new double[rows.Count-1];
        for (int i = 0; i < values.Length; i++)
            if (double.TryParse(rows[i+1][1],NumberStyles.Float,CultureInfo.InvariantCulture,out double v) && double.IsFinite(v))
                values[i] = Math.Abs(v);
        double total = values.Sum();
        if (!(total > 0) || !double.IsFinite(total)) return;
        ReadOnlySpan<int> colors = [0x4472c4,0xed7d31,0xa5a5a5,0xffc000,0x5b9bd5,0x70ad47];
        double angle = -Math.PI/2;
        for (int i = 0; i < values.Length; i++)
        {
            if (values[i] == 0) continue;
            double sweep = values[i]/total*Math.Tau;
            int segments = Math.Max(1,(int)Math.Ceiling(96*(values[i]/total)));
            var edges = new List<(double,double,double,double)>(segments+2);
            double a = x,b = y;
            for (int j = 0; j <= segments; j++)
            {
                double theta = angle+sweep*j/segments;
                double nextX = x+radius*Math.Cos(theta), nextY = y+radius*Math.Sin(theta);
                edges.Add((a,b,nextX,nextY));
                (a,b) = (nextX,nextY);
            }
            edges.Add((a,b,x,y));
            shapes.Add(new(x-radius,y-radius,x+radius,y+radius,colors[i%colors.Length],0,true)
                { Path = new(edges.AsReadOnly(),false) });
            angle += sweep;
        }
    }

    private static void Plot(List<IReadOnlyList<string>> rows,DocumentBox box,List<DocumentShape> shapes,bool bars,bool horizontal)
    {
        double width = box.Right-box.Left, height = box.Bottom-box.Top;
        if (width <= 0 || height <= 0 || rows.Count < 2 || shapes.Count+(long)rows.Count*rows[0].Count > 20000) return;
        static double Number(string s) => double.TryParse(s,NumberStyles.Float,CultureInfo.InvariantCulture,out double v) &&
            Math.Abs(v) <= 1e100 ? v : double.NaN;
        double low = 0, high = 0;
        foreach (var row in rows.Skip(1))
            foreach (var item in row.Skip(1))
            {
                double n = Number(item);
                if (n < low) low = n;
                if (n > high) high = n;
            }
        if (high == low) return;
        double Scale(double n) => (n-low)/(high-low);
        double x0 = box.Left+width*Scale(0), y0 = box.Bottom-height*Scale(0);
        shapes.Add(horizontal ? new(x0,box.Top,x0,box.Bottom,0x808080,.75,false)
            : new(box.Left,y0,box.Right,y0,0x808080,.75,false));
        ReadOnlySpan<int> colors = [0x4472c4,0xed7d31,0xa5a5a5,0xffc000,0x5b9bd5,0x70ad47];
        double step = (horizontal ? height : width)/(rows.Count-1);
        double thickness = .8*step/(rows[0].Count-1);
        for (int c = 1; c < rows[0].Count; c++)
        {
            int color = colors[(c-1)%colors.Length];
            (double X,double Y)? last = null;
            for (int r = 1; r < rows.Count; r++)
            {
                double v = Number(rows[r][c]);
                if (!double.IsFinite(v)) { last = null; continue; }
                double pos = step*(r-.9)+thickness*(c-1);
                double x = box.Left+step*(r-.5), y = box.Bottom-height*Scale(v);
                if (!bars)
                {
                    if (last is { } prev) shapes.Add(new(prev.X,prev.Y,x,y,color,1.5,false));
                    last = (x,y);
                }
                else if (horizontal)
                {
                    double end = box.Left+width*Scale(v);
                    shapes.Add(new(Math.Min(x0,end),box.Bottom-pos-thickness,Math.Max(x0,end),box.Bottom-pos,color,0,true));
                }
                else shapes.Add(new(box.Left+pos,Math.Min(y0,y),box.Left+pos+thickness,Math.Max(y0,y),color,0,true));
            }
        }
    }

    internal static void Book(Package file)
    {
        string main = file.Xml("META-INF/container.xml").All("rootfile").FirstOrDefault()?.Attr("full-path")
            ?? throw new InvalidDataException("Missing EPUB manifest.");
        var manifest = file.Xml(main);
        var paths = new Dictionary<string, string>();
        foreach (var item in manifest.All("item")) paths[item.Attr("id")] = Package.Relative(main, item.Attr("href"));
        foreach (var item in manifest.All("itemref"))
        {
            if (!paths.TryGetValue(item.Attr("idref"), out var path)) throw new InvalidDataException("Invalid spine.");
            int start = file.Blocks.Count;
            TextInputs.AppendHtml(TextInputs.Decode(file.Bytes(path)), file.Blocks, file.Images, file.Metadata, file, path);
            for (int i = start; i < file.Blocks.Count; i++) file.Blocks[i] = file.Blocks[i] with { Source = path };
        }
    }

    internal static void OpenDocument(Package file)
    {
        var body = file.Xml("content.xml").All("body").FirstOrDefault() ?? throw new InvalidDataException("No document body.");
        Walk(body, null);
        void Walk(Part part, int? page)
        {
            foreach (var item in part.Children)
            {
                switch (item.Name)
                {
                    case "page":
                        int n = file.Pages.Count + 1;
                        file.Pages.Add(new(n, 0, 0)); Walk(item, n); break;
                    case "table":
                        if (item.Attr("name") is { Length: > 0 } title) file.Blocks.Add(new(BlockKind.Heading, title, 1, page));
                        Table(file, item, page, true); break;
                    case "h":
                        int level = int.TryParse(item.Attr("outline-level"), out int l) ? Math.Clamp(l, 1, 6) : 1;
                        file.Blocks.Add(new(BlockKind.Heading, item.Text(), level, page)); break;
                    case "p":
                        if (!string.IsNullOrWhiteSpace(item.Text())) file.Blocks.Add(new(BlockKind.Paragraph, item.Text(), PageNumber: page));
                        foreach (var image in item.All("image")) file.Image(image.Attr("href"), "", page);
                        break;
                    case "image": file.Image(item.Attr("href"), "", page); break;
                    default: Walk(item, page); break;
                }
            }
        }
    }

    private static void Table(Package file, Part table, int? page, bool odf)
    {
        var rows = new List<IReadOnlyList<string>>();
        int remaining = 250000;
        foreach (var row in table.All(odf ? "table-row" : "tr"))
        {
            var cells = new List<string>();
            foreach (var cell in row.Children.Where(c => c.Name is "tc" or "table-cell" or "covered-table-cell"))
            {
                int repeat = Repeat(cell, "number-columns-repeated");
                if (repeat > remaining - cells.Count) throw new InvalidDataException("Cell limit.");
                string value = cell.Text();
                if (value.Length == 0) value = cell.Attr("value");
                for (int i = 0; i < repeat; i++) cells.Add(value);
            }
            if (cells.Count == 0) continue;
            int copies = Repeat(row, "number-rows-repeated");
            if (copies > remaining / cells.Count) throw new InvalidDataException("Row limit.");
            remaining -= cells.Count * copies;
            var values = cells.AsReadOnly();
            for (int i = 0; i < copies; i++) rows.Add(values);
        }
        if (rows.Count != 0) file.Blocks.Add(DocumentTable.FromWord(rows) with { PageNumber = page });

        static int Repeat(Part item, string attr) => int.TryParse(item.Attr(attr), out int n) ? Math.Max(1, n) : 1;
    }
}
