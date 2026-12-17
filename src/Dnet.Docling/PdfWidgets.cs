using static Dnet.Docling.PdfSyntax;

namespace Dnet.Docling;

internal sealed partial class PdfReader
{
    // Use field values as data only. The default appearance may set the
    // font and text color, but no other operators are executed here.
    internal static (string Font,double Size,int Ink) WidgetStyle(string? appearance)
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
    internal readonly record struct FieldGlyph(string Text,int Code,PdfTrueType? Face,int Id,double Advance,int Components = 1,double OffsetX = 0,double OffsetY = 0);

    private static double Measure(List<FieldGlyph> line) => line.Sum(g => g.Advance);

    private List<FieldGlyph> ShapeLine(string line,bool comb) =>
        ShapeLine(line,comb,state.Font.Outlines,state.Font.GlyphWidth);

    internal static List<FieldGlyph> ShapeLine(string line,bool comb,IPdfOutlines? font,Func<int,double> widthOf,
        bool joinsPrevious = false,bool joinsNext = false)
    {
        var starts = System.Globalization.StringInfo.ParseCombiningCharacters(line);
        var result = new List<FieldGlyph>(starts.Length);
        var order = VisualOrder(line,starts,out var levels);
        foreach (int i in order)
        {
            int from = starts[i], end = i+1 == starts.Length ? line.Length : starts[i+1];
            int code = char.ConvertToUtf32(line,from);
            if (code is 0x200c or 0x200d or 0x200e or 0x200f or 0x061c) continue;
            if (end > from+1 && line[end-1] == 0x200c) end--;
            bool mirrored = levels != null && (levels[i]&1) != 0 && code is '(' or ')' or '[' or ']' or '{' or '}' or '<' or '>';
            if (mirrored) code = code switch
            {
                '(' => ')', ')' => '(', '[' => ']', ']' => '[', '{' => '}', '}' => '{', '<' => '>', _ => '<'
            };
            var face = PdfSubstitution.FieldFace(font,code);
            int id = face?.FieldId(code) ?? 0;
            if (face != null && !comb && Arabic(code) is var (form,joins) && form != 0)
            {
                bool before = i == 0 ? joinsPrevious : line[from-1] != 0x200c && Arabic(line[starts[i-1]]).Joins;
                bool after = joins && (i+1 == starts.Length ? joinsNext : line[starts[i+1]-1] != 0x200c && Arabic(line[starts[i+1]]).Form != 0);
                int variant = (before ? 1 : 0)+(after ? 2 : 0);
                id = face.Contextual(id,variant switch { 1 => "fina",2 => "init",3 => "medi",_ => "isol" },code == 0x640 ? code : form+variant);
            }
            int components = 1;
            string text = mirrored ? ((char)code).ToString() : line[from..end];
            if (face != null && !comb && text.Length == 1 && result.Count > 0 && result[^1].Face == face)
            {
                var previous = result[^1];
                if (code == 0x644 && i+1 < starts.Length && line[starts[i+1]-1] != 0x200c && previous.Code is 0x622 or 0x623 or 0x625 or 0x627)
                {
                    int lig = previous.Code switch { 0x622 => 0xfef5, 0x623 => 0xfef7, 0x625 => 0xfef9, _ => 0xfefb };
                    if (i == 0 ? joinsPrevious : line[from-1] != 0x200c && Arabic(line[starts[i-1]]).Joins) lig++;
                    if (face.FieldId(lig) is > 0 and var joined)
                    {
                        text += previous.Text;
                        components = 2;
                        id = joined;
                        result.RemoveAt(result.Count-1);
                    }
                }
            }
            double fallback = widthOf(code);
            double advance = face?.FieldAdvance(id,fallback) ?? fallback;
            // A simple pre-base matra is drawn to the left of its consonant.
            // Keep the text in logical order for selection and extraction.
            if (!comb && face != null && id > 0 && text.Length == 2 &&
                text[1] is '\u093f' or '\u09bf' or '\u0a3f' or '\u0abf' or '\u0b3f' or '\u0bc6' or '\u0bc7' or '\u0bc8' or '\u0d46' or '\u0d47' or '\u0d48' &&
                face.FieldId(text[1]) is > 0 and var matra)
            {
                double width = face.FieldAdvance(matra,fallback);
                result.Add(new(text[..1],code,face,id,advance,OffsetX:width));
                result.Add(new(text[1..],text[1],face,matra,width,OffsetX:-advance));
            }
            else result.Add(new(text,code,face,id,advance,components));
        }
        if (!comb)
        {
            for (int i = 0; i < result.Count;)
            {
                var run = result[i].Face;
                int end = i+1;
                while (end < result.Count && result[end].Face == run) end++;
                if (run != null && run.HasAlternates)
                {
                    int[] ids = new int[end-i];
                    for (int j = i; j < end; j++) ids[j-i] = result[j].Id;
                    for (int j = i; j < end; j++)
                    {
                        int id = run.Alternate(ids,j-i);
                        if (id == ids[j-i]) continue;
                        ids[j-i] = id;
                        result[j] = result[j] with { Id = id, Advance = run.FieldAdvance(id,result[j].Advance) };
                    }
                }
                i = end;
            }
            JoinLigatures(result);
        }
        if (!comb)
            for (int i = 1; i < result.Count; i++)
            {
                var left = result[i-1];
                if (left.Face == null || left.Face != result[i].Face) continue;
                var (first,second) = left.Face.Kerning(left.Id,result[i].Id);
                result[i-1] = Adjust(left,first);
                result[i] = Adjust(result[i],second);
            }
        return result;

        static FieldGlyph Adjust(FieldGlyph glyph,PdfTrueType.Adjustment delta)
        {
            if (Math.Abs(delta.Advance) > glyph.Advance || Math.Abs(delta.X) > 2 || Math.Abs(delta.Y) > 2) return glyph;
            return glyph with { Advance = glyph.Advance+delta.Advance, OffsetX = glyph.OffsetX+delta.X, OffsetY = glyph.OffsetY+delta.Y };
        }
    }

    // Match the longest contiguous GSUB sequence within a single font.
    // The final component may carry marks, which keep their own GPOS anchors.
    private static void JoinLigatures(List<FieldGlyph> glyphs)
    {
        Span<char> sequence = stackalloc char[8];
        int write = 0;
        for (int i = 0; i < glyphs.Count; i++)
        {
            var first = glyphs[i];
            int best = 0, length = 0;
            if (first.Face != null && first.Text.Length == 1 && char.IsLetter(first.Text[0]) && Arabic(first.Code).Form == 0)
            {
                sequence[0] = first.Text[0];
                for (int j = 1; j < sequence.Length && i+j < glyphs.Count; j++)
                {
                    var next = glyphs[i+j];
                    if (next.Face != first.Face || !char.IsLetter(next.Text[0]) || Arabic(next.Code).Form != 0 ||
                        next.Text.Length > 1 && char.GetUnicodeCategory(next.Text,1) != System.Globalization.UnicodeCategory.NonSpacingMark) break;
                    sequence[j] = next.Text[0];
                    int id = first.Face.FieldLigature(sequence[..(j+1)]);
                    if (id > 0) { best = id; length = j+1; }
                    if (next.Text.Length > 1) break;
                }
            }
            if (length > 0)
            {
                i += length-1;
                string text = string.Concat(sequence[..(length-1)],glyphs[i].Text);
                first = first with { Text = text, Id = best, Components = length,
                    Advance = first.Face!.FieldAdvance(best,first.Advance) };
            }
            glyphs[write++] = first;
        }
        glyphs.RemoveRange(write,glyphs.Count-write);
    }

    // A color or font change can split an Arabic word into separate
    // shaping runs. A combining mark does not break the joining context.
    internal static bool JoinsAt(string text,int boundary)
    {
        if (boundary <= 0 || boundary >= text.Length || Arabic(text[boundary]).Form == 0) return false;
        int previous = boundary-1;
        while (previous >= 0 && char.GetUnicodeCategory(text[previous]) == System.Globalization.UnicodeCategory.NonSpacingMark)
            previous--;
        return previous >= 0 && Arabic(text[previous]).Joins;
    }

    // Arabic Presentation Forms-B in isolated, final, initial and medial order.
    // Prefer the font's GSUB forms when present.
    private static (int Form,bool Joins) Arabic(int code) => code switch
    {
        0x622 => (0xfe81,false), 0x623 => (0xfe83,false), 0x624 => (0xfe85,false),
        0x625 => (0xfe87,false), 0x626 => (0xfe89,true), 0x627 => (0xfe8d,false),
        0x628 => (0xfe8f,true), 0x629 => (0xfe93,false),
        >= 0x62a and <= 0x62e => (0xfe95+4*(code-0x62a),true),
        >= 0x62f and <= 0x632 => (0xfea9+2*(code-0x62f),false),
        >= 0x633 and <= 0x63a => (0xfeb1+4*(code-0x633),true),
        >= 0x641 and <= 0x647 => (0xfed1+4*(code-0x641),true),
        0x648 => (0xfeed,false), 0x649 => (0xfeef,false), 0x64a => (0xfef1,true),
        0x640 => (0x640,true), 0x671 => (0xfb50,false), 0x679 => (0xfb66,true),
        0x688 => (0xfb88,false), 0x691 => (0xfb8c,false), 0x6ba => (0xfb9e,false),
        0x6be => (0xfbaa,true), 0x6c1 => (0xfba6,true), 0x6d2 => (0xfbae,false),
        0x67e => (0xfb56,true), 0x686 => (0xfb7a,true), 0x698 => (0xfb8a,false),
        0x6a9 => (0xfb8e,true), 0x6af => (0xfb92,true), 0x6cc => (0xfbfc,true),
        _ => default
    };

    // Wrap in logical order at grapheme boundaries, then reorder each line.
    internal static string[] WrapField(string[] lines,double width,IPdfOutlines? outlines,Func<int,double> widthOf)
    {
        var result = new List<string>();
        foreach (var line in lines)
        {
            int from = 0, space = -1;
            double used = 0, throughSpace = 0;
            foreach (int at in System.Globalization.StringInfo.ParseCombiningCharacters(line))
            {
                int code = char.ConvertToUtf32(line,at);
                var face = PdfSubstitution.FieldFace(outlines,code);
                double fallback = widthOf(code);
                double advance = face?.FieldAdvance(face.FieldId(code),fallback) ?? fallback;
                if (code is ' ' or '\t')
                {
                    space = at;
                    throughSpace = used+advance;
                }
                else if (at > from && used+advance > width)
                {
                    if (space > from)
                    {
                        result.Add(line[from..space]);
                        from = space+1;
                        used -= throughSpace;
                    }
                    if (at > from && used+advance > width)
                    {
                        result.Add(line[from..at]);
                        from = at;
                        used = 0;
                    }
                }
                used += advance;
            }
            result.Add(line[from..]);
        }
        return result.ToArray();
    }

    // Names, numbers and short labels in generated form appearances.
    internal static int[] VisualOrder(string line,int[] starts,out int[]? levels,bool rtl = false)
    {
        static int Direction(char ch) => ch is '\u200f' or '\u061c' ? -1 : ch == '\u200e' ? 1 : char.IsDigit(ch) ? 2 : !char.IsLetter(ch) ? 0 :
            ch is >= '\u0590' and <= '\u08ff' or >= '\ufb1d' and <= '\ufdff' or >= '\ufe70' and <= '\ufeff' ? -1 : 1;
        levels = null;
        if (!rtl && !line.Any(ch => Direction(ch) == -1)) return Enumerable.Range(0,starts.Length).ToArray();
        int basis = rtl ? -1 : line.Select(Direction).First(d => d is -1 or 1);
        levels = new int[starts.Length];
        int strong = basis;
        for (int i = 0; i < starts.Length; i++)
        {
            int dir = Direction(line[starts[i]]);
            if (dir is -1 or 1) strong = dir;
            levels[i] = dir == 0 ? -1 : dir == -1 ? 1 : basis < 0 || dir == 2 && strong < 0 ? 2 : 0;
        }
        // Resolve European terminators before collecting adjacent spaces.
        for (int i = 0; i < levels.Length; i++)
            if ((line[starts[i]] == '%' || char.GetUnicodeCategory(line[starts[i]]) == System.Globalization.UnicodeCategory.CurrencySymbol) &&
                (i > 0 && levels[i-1] == 2 && char.IsDigit(line[starts[i-1]]) ||
                 i+1 < levels.Length && levels[i+1] == 2 && char.IsDigit(line[starts[i+1]]))) levels[i] = 2;
        for (int i = 0; i < levels.Length;)
        {
            if (levels[i] >= 0) { i++; continue; }
            int j = i;
            while (j < levels.Length && levels[j] < 0) j++;
            int outer = basis < 0 ? 1 : 0;
            int before = i == 0 ? outer : levels[i-1], after = j == levels.Length ? outer : levels[j];
            bool numeric = before == 2 && after == 2 && j == i+1 && line[starts[i]] is '.' or ',' or ':' or '+' or '-' or '/' or '\u066b' or '\u066c' &&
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
        return order;
    }

    internal static (double X,double Y) PlaceMark(FieldGlyph basis,int previous,int id,double dx,double dy)
    {
        if (id == 0 || basis.Face == null) return (0,0);
        if (previous != 0 && basis.Face.MarkOffset(previous,id,true) is { } stacked)
            return (dx+stacked.X,dy+stacked.Y);
        return basis.Face.MarkOffset(basis.Id,id,false,basis.Components > 1 ? basis.Components-1 : -1) ?? (0,0);
    }

    internal void DrawField(string label,DocumentBox box,double size,int align,bool multiline,int cells)
    {
        double width = box.Right-box.Left, height = box.Bottom-box.Top;
        var lines = multiline ? label.Replace("\r\n","\n").Replace('\r','\n').Split('\n') :
            [label.Replace('\r',' ').Replace('\n',' ')];
        var shaped = lines.Select(line => ShapeLine(line,cells > 0)).ToArray();
        if (size == 0)
        {
            double length = cells == 0 ? shaped.Max(Measure) : cells;
            size = Math.Min(height/(1+1.2*(lines.Length-1)),width/Math.Max(.01,length));
        }
        if (!(size > 0 && double.IsFinite(size))) return;
        if (multiline && shaped.Any(line => Measure(line) > width/size))
            shaped = WrapField(lines,width/size,state.Font.Outlines,state.Font.GlyphWidth).Select(line=>ShapeLine(line,false)).ToArray();
        state.Size = size;
        positioned = true;
        double y = box.Top+(multiline ? 0 : (height-size)/2)+size*.85;
        foreach (var lineText in shaped)
        {
            if (y-size*.85 >= box.Bottom) break;
            double extra = width-Measure(lineText)*size;
            double x = box.Left+(cells == 0 ? align == 2 ? extra : align == 1 ? extra/2 : 0 : 0);
            transform = PdfMatrix.Identity.Shift(x,pageHeight-y);
            cursor = 0;
            int index = 0;
            foreach (var ch in lineText)
            {
                double advance = ch.Advance;
                if (cells > 0)
                {
                    if (index >= cells) break;
                    EndWord();
                    cursor = width*(index++ + .5)/cells-advance*size/2;
                }
                var origin = transform;
                if (ch.OffsetX != 0 || ch.OffsetY != 0)
                    transform = origin.Shift(ch.OffsetX*size*state.Scale,ch.OffsetY*size);
                int first = char.IsSurrogatePair(ch.Text,0) ? 2 : ch.Components;
                if (ch.Face != null && ch.Text.Length > first &&
                    char.GetUnicodeCategory(ch.Text,first) == System.Globalization.UnicodeCategory.NonSpacingMark)
                {
                    double at = cursor;
                    Glyph(ch.Text.AsSpan(0,first),advance,false,ch.Code,ch.Face,ch.Id);
                    double next = cursor, dx = 0, dy = 0;
                    int previous = 0;
                    var baseline = transform;
                    foreach (var mark in ch.Text.AsSpan(first).EnumerateRunes())
                    {
                        int id = ch.Face.FieldId(mark.Value);
                        (dx,dy) = PlaceMark(ch,previous,id,dx,dy);
                        cursor = at+dx*state.Size*state.Scale;
                        transform = baseline.Shift(0,dy*state.Size);
                        if (id == 0) Glyph(mark.ToString(),0,false,mark.Value);
                        else Glyph(mark.ToString(),0,false,mark.Value,ch.Face,id);
                        previous = id;
                    }
                    transform = baseline;
                    cursor = next;
                }
                else Glyph(ch.Text,advance,ch.Code == ' ',ch.Code,ch.Face,ch.Id);
                transform = origin;
            }
            Finish();
            y += 1.2*size;
        }
    }
}
