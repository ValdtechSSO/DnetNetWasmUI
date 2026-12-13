using static Dnet.Docling.PdfSyntax;

namespace Dnet.Docling;

internal sealed partial class PdfReader
{
    // Use field values as data only. The default appearance may set the
    // font and text color, but no other operators are executed here.
    private static (string Font,double Size,int Ink) WidgetStyle(string? appearance)
    {
        string font = "/Helv";
        double size = 0;
        int ink = 0;
        if (appearance is not { Length: > 0 and <= 4096 }) return (font,size,ink);
        var input = new PdfSyntax(appearance);
        var operands = new List<object>(4);
        try
        {
            while (input.Next() is { Length: > 0 } token)
            {
                if (token[0] is '/' or '+' or '-' or '.' or >= '0' and <= '9')
                {
                    if (operands.Count == 4) break;
                    operands.Add(token);
                    continue;
                }
                if (token == "Tf" && operands is [string name,string n] && name.StartsWith('/'))
                    (font,size) = (name,Math.Clamp(PdfText.Number(n),0,4096));
                if (operands.Count == (token switch { "g" => 1,"rg" => 3,"k" => 4,_ => -1 }))
                    ink = AnnotationColor(operands) ?? ink;
                operands.Clear();
            }
        }
        catch (InvalidDataException) { }
        return (font,size,ink);
    }

    // Bound repeated indirect strings before decoding UTF-16 or allocating substrings.
    private string? WidgetText(object? item)
    {
        if (item is not string { Length: <= 8195 } s || (widgetBudget -= s.Length) < 0) return null;
        return FieldText(s) is { Length: <= 4096 } label ? label : null;
    }

    private void PaintWidget(Dict widget,DocumentBox rect,double unit,
        Func<string,object?> field,string? type,object? value,string? selected,PdfText.TextState state,
        PagePaint painting,List<DocumentShape> shapes,Func<PdfText.TextState,PdfText> writer)
    {
        var (left,top,right,bottom) = rect;
        double w = right-left, h = bottom-top;
        if (w <= 0 || h <= 0) return;
        int.TryParse(field("/Ff") as string,out int flags);
        var mk = Optional(widget.Get("/MK")) as Dict;
        var bs = Optional(widget.Get("/BS")) as Dict;
        var border = Optional(widget.Get("/Border")) as List<object>;
        var weight = Optional(bs?.Get("/W")) ?? (border is { Count: >= 3 } ? border[2] : null);
        int? edge = AnnotationColor(Optional(mk?.Get("/BC")));
        double pen = Math.Clamp(unit*PdfText.Number(weight as string ?? "1"),0,Math.Min(w,h)/2);
        if (edge == null && weight == null) pen = 0;
        if (AnnotationColor(Optional(mk?.Get("/BG"))) is int bg)
            shapes.Add(new(left,top,right,bottom,bg,0,true) { Paint = painting.Next(state) });
        void Stroke(double x,double y,double u,double v,double width,int rgb) =>
            shapes.Add(new(x,y,u,v,rgb,width,false) { Paint = painting.Next(state,true) });
        if (pen > 0)
        {
            int color = edge ?? 0;
            double offset = pen/2;
            Stroke(left,bottom-offset,right,bottom-offset,pen,color);
            if (bs?.Get("/S") is not "/U")
            {
                Stroke(left,top+offset,right,top+offset,pen,color);
                Stroke(left+offset,top,left+offset,bottom,pen,color);
                Stroke(right-offset,top,right-offset,bottom,pen,color);
            }
        }
        if (type == "/Btn" && (flags&65536) == 0)
        {
            if (selected is null or "/Off") return;
            if ((flags&32768) != 0)
            {
                var segments = new List<(double,double,double,double)>();
                double cx = (left+right)/2, cy = (top+bottom)/2, radius = .28*Math.Min(w,h);
                double x = cx+radius, y = cy;
                for (int i = 1; i <= 32; i++)
                {
                    double u = cx+radius*Math.Cos(i*Math.PI/16), v = cy+radius*Math.Sin(i*Math.PI/16);
                    segments.Add((x,y,u,v));
                    x = u; y = v;
                }
                shapes.Add(new(left,top,right,bottom,0,0,true)
                    { Path = new(segments.AsReadOnly(),false),Paint = painting.Next(state) });
            }
            else
            {
                double sw = Math.Min(w,h)*.1;
                Stroke(left+w*.15,top+h*.5,left+w*.4,top+h*.78,sw,0);
                Stroke(left+w*.4,top+h*.78,left+w*.85,top+h*.2,sw,0);
            }
            return;
        }
        if (type is not ("/Tx" or "/Btn" or "/Ch") || widgetBudget <= 0) return;
        string? label = WidgetText(type == "/Btn" ? Optional(mk?.Get("/CA")) : value);
        var options = type == "/Ch" ? field("/Opt") as List<object> : null;
        bool list = options != null && (flags&131072) == 0;
        if (!list && options is { } choices)
        {
            foreach (var item in choices)
            {
                if (--widgetBudget < 0) return;
                if (Optional(item) is List<object> pair && pair is [var export,var display] &&
                    label != null && WidgetText(Optional(export)) == label) { label = WidgetText(Optional(display)); break; }
            }
        }
        if (!list && string.IsNullOrEmpty(label)) return;
        var appearance = field("/DA") ?? Optional(acroForm?.Get("/DA"));
        var (key,size,ink) = WidgetStyle(WidgetText(appearance));
        var dr = field("/DR") as Dict ?? Optional(acroForm?.Get("/DR")) as Dict;
        var fonts = Optional(dr?.Get("/Font")) as Dict;
        if (Optional(fonts?.Get(key)) is Dict) state.Font = GetFont(fonts,key);
        else
        {
            var name = key switch { "/Helv" => "/Helvetica", "/Cour" => "/Courier", "/TiRo" => "/Times-Roman", _ => key };
            state.Font = new PdfFont(new Dict { ["/BaseFont"] = name },null,Resolve,null,cmaps)
                { Outlines = substitutes?.Resolve(name[1..],null) };
        }
        double padding = Math.Min(Math.Min(w,h)/4,Math.Max(2*unit,pen));
        left += padding; right -= padding; top += padding; bottom -= padding;
        painting.Intersect(ref state,new DocumentPath([(left,top,right,top),(right,top,right,bottom),
            (right,bottom,left,bottom),(left,bottom,left,top)],false));
        state.Fill = ink;
        bool multiline = type == "/Tx" && (flags&4096) != 0;
        int cells = 0;
        if (type == "/Tx" && (flags&16777216) != 0 && !multiline &&
            int.TryParse(field("/MaxLen") as string,out int max) && max is > 0 and <= 4096) cells = max;
        int align = (field("/Q") ?? Optional(acroForm?.Get("/Q"))) switch
            { "1" => 1, "2" => 2, _ => type == "/Btn" ? 1 : 0 };
        if (list)
        {
            // List boxes show a window onto the options. /I disambiguates
            // duplicate export values when multiple rows can be selected.
            var indices = new HashSet<int>();
            if (field("/I") is List<object> ids)
                foreach (var id in ids.Take(4096))
                {
                    if (--widgetBudget < 0) return;
                    if (int.TryParse(Optional(id) as string,out int index)) indices.Add(index);
                }
            var values = new HashSet<string>();
            if (label != null) values.Add(label);
            if (value is List<object> selectedValues)
                foreach (var entry in selectedValues.Take(4096))
                {
                    if (--widgetBudget < 0) return;
                    if (WidgetText(Optional(entry)) is { } v) values.Add(v);
                }
            int.TryParse(field("/TI") as string,out int first);
            double fontSize = (size > 0 ? size : 12)*unit;
            double row = 1.2*fontSize;
            for (int i = Math.Max(first,0); i < options!.Count && top < bottom; i++, top += row)
            {
                if (--widgetBudget < 0) return;
                var entry = Optional(options[i]);
                string? export, display;
                if (entry is List<object> pair && pair is [var code,var text])
                    (export,display) = (WidgetText(Optional(code)),WidgetText(Optional(text)));
                else export = display = WidgetText(entry);
                if (display == null) continue;
                if (indices.Count > 0 ? indices.Contains(i) : export != null && values.Contains(export))
                    shapes.Add(new(left,top,right,top+row,0xb4d5fe,0,true) { Paint = painting.Next(state) });
                if (display.Length != 0) writer(state).DrawField(display,new(left,top,right,top+row),fontSize,align,false,0);
            }
            return;
        }
        writer(state).DrawField(label!,new(left,top,right,bottom),size*unit,align,multiline,cells);
    }
}

internal sealed partial class PdfText
{
    // Break at whitespace when possible, and at whole Unicode scalars
    // when a single word is wider than the field.
    private string[] WrapField(string[] lines,double width)
    {
        var result = new List<string>();
        foreach (var lineText in lines)
        {
            int from = 0, at = 0, space = -1;
            double used = 0, throughSpace = 0;
            foreach (var ch in lineText.EnumerateRunes())
            {
                double advance = state.Font.GlyphWidth(ch.Value);
                if (ch.Value is ' ' or '\t')
                {
                    space = at;
                    throughSpace = used+advance;
                }
                else if (at > from && used+advance > width)
                {
                    if (space > from)
                    {
                        result.Add(lineText[from..space]);
                        from = space+1;
                        used -= throughSpace;
                    }
                    if (at > from && used+advance > width)
                    {
                        result.Add(lineText[from..at]);
                        from = at;
                        used = 0;
                    }
                }
                used += advance;
                at += ch.Utf16SequenceLength;
            }
            result.Add(lineText[from..]);
        }
        return result.ToArray();
    }

    // Widget values arrive in logical order. Reorder simple strong runs
    // after wrapping. Already positioned PDF text never passes through here.
    private static string VisualFieldLine(string line)
    {
        static int Direction(char ch) => char.IsDigit(ch) ? 2 : !char.IsLetter(ch) ? 0 :
            ch is >= '\u0590' and <= '\u08ff' or >= '\ufb1d' and <= '\ufdff' or >= '\ufe70' and <= '\ufeff' ? -1 : 1;
        if (!line.Any(ch => Direction(ch) == -1)) return line;
        int basis = line.Select(Direction).First(d => d is -1 or 1);
        var starts = System.Globalization.StringInfo.ParseCombiningCharacters(line);
        var levels = new int[starts.Length];
        int strong = basis;
        for (int i = 0; i < starts.Length; i++)
        {
            int dir = Direction(line[starts[i]]);
            if (dir is -1 or 1) strong = dir;
            levels[i] = dir == 0 ? -1 : dir == -1 ? 1 : basis < 0 || dir == 2 && strong < 0 ? 2 : 0;
        }
        for (int i = 0; i < levels.Length;)
        {
            if (levels[i] >= 0) { i++; continue; }
            int j = i;
            while (j < levels.Length && levels[j] < 0) j++;
            int outer = basis < 0 ? 1 : 0;
            int before = i == 0 ? outer : levels[i-1], after = j == levels.Length ? outer : levels[j];
            bool numeric = before == 2 && after == 2 && j == i+1 && line[starts[i]] is '.' or ',' &&
                char.IsDigit(line[starts[i-1]]) && char.IsDigit(line[starts[j]]);
            Array.Fill(levels,before == after && (before != 2 || numeric) ? before : outer,i,j-i);
            i = j;
        }
        var order = Enumerable.Range(0,starts.Length).ToArray();
        for (int level = 2; level >= 1; level--)
            for (int i = 0; i < levels.Length;)
            {
                if (levels[i] < level) { i++; continue; }
                int j = i+1;
                while (j < levels.Length && levels[j] >= level) j++;
                Array.Reverse(order,i,j-i);
                i = j;
            }
        var result = new System.Text.StringBuilder(line.Length);
        foreach (int i in order)
            result.Append(line,starts[i],(i+1 == starts.Length ? line.Length : starts[i+1])-starts[i]);
        return result.ToString();
    }

    internal void DrawField(string label,DocumentBox box,double size,int align,bool multiline,int cells)
    {
        double width = box.Right-box.Left, height = box.Bottom-box.Top;
        var lines = multiline ? label.Replace("\r\n","\n").Replace('\r','\n').Split('\n') :
            [label.Replace('\r',' ').Replace('\n',' ')];
        double Measure(string line)
        {
            double length = 0;
            foreach (var ch in line.EnumerateRunes()) length += state.Font.GlyphWidth(ch.Value);
            return length;
        }
        if (size == 0)
        {
            double length = cells == 0 ? lines.Max(Measure) : cells;
            size = Math.Min(height/(1+1.2*(lines.Length-1)),width/Math.Max(.01,length));
        }
        if (!(size > 0 && double.IsFinite(size))) return;
        if (multiline) lines = WrapField(lines,width/size);
        state.Size = size;
        positioned = true;
        double y = box.Top+(multiline ? 0 : (height-size)/2)+size*.85;
        foreach (var lineText in lines)
        {
            if (y-size*.85 >= box.Bottom) break;
            double extra = width-Measure(lineText)*size;
            double x = box.Left+(cells == 0 ? align == 2 ? extra : align == 1 ? extra/2 : 0 : 0);
            transform = PdfMatrix.Identity.Shift(x,pageHeight-y);
            cursor = 0;
            int index = 0;
            foreach (var ch in VisualFieldLine(lineText).EnumerateRunes())
            {
                double advance = state.Font.GlyphWidth(ch.Value);
                if (cells > 0)
                {
                    if (index >= cells) break;
                    EndWord();
                    cursor = width*(index++ + .5)/cells-advance*size/2;
                }
                Glyph(ch.ToString(),advance,ch.Value == ' ',ch.Value);
            }
            Finish();
            y += 1.2*size;
        }
    }
}
