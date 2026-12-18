using System.Globalization;
using System.Text;

namespace Dnet.Docling;

internal readonly record struct PdfMatrix(double A, double B, double C, double D, double E, double F)
{
    internal static readonly PdfMatrix Identity = new(1, 0, 0, 1, 0, 0);
    internal PdfMatrix Apply(PdfMatrix m) => new(A * m.A + C * m.B, B * m.A + D * m.B, A * m.C + C * m.D, B * m.C + D * m.D,
        A * m.E + C * m.F + E, B * m.E + D * m.F + F);
    internal PdfMatrix Shift(double x, double y) => Apply(new(1, 0, 0, 1, x, y));
}

internal sealed record PdfRun(string Text, double Y, double Size, bool Positioned, DocumentBox Box, List<DocumentWord> Words)
{
    public PdfTag? Tag { get; init; }
    public bool Artifact { get; init; }
    public bool LeadingSpace { get; init; }
    public bool TrailingSpace { get; init; }
    public int Level { get; init; }
    public BlockKind? Role { get; init; }
    public double X => Box.Left;
    public double Width => Box.Right - Box.Left;
}

internal sealed partial class PdfText(PdfMatrix initial, double pageHeight, Func<string, PdfFont> fontFor,
    Action<string, PdfMatrix, PdfText.TextState> draw, Action<PdfSyntax, PdfMatrix, PdfText.TextState> inline,
    List<PdfRun> runs, List<DocumentShape> shapes, PdfText.TextState inherited, PathBudget pathBudget,
    PagePaint painting, Func<string, PdfMatrix, PdfText.TextState, PdfText.TextState> graphicsState,
    Func<object?, PdfColorSpace?> colorSpace, double pageWidth,
    Func<string,bool,PdfMatrix,PdfIntent,int?,PdfGradient?> gradient,
    Func<string?,PdfSyntax.Dict?,(PdfTag? Tag,string? Text)>? mark = null, Func<string,PdfColorSpace?>? patternBase = null)
{
    internal struct TextState()
    {
        public PdfTag? Tag;
        public bool Artifact;
        public PdfFont Font = PdfFont.Default;
        public IReadOnlyList<DocumentPath> Clips = [];
        public int Clip, TextMode, SoftMask;
        public bool AlphaIsShape;
        public double FillAlpha = 1, StrokeAlpha = 1;
        public string Mode = "Normal";
        public int Fill, Stroke;
        public PdfColorSpace? FillSpace = PdfColorSpace.Gray, StrokeSpace = PdfColorSpace.Gray;
        public PdfIntent Intent;
        public PdfGradient? Gradient;
        public bool Pattern;
        public double[]? Dashes;
        public double Phase;
        private (int C,int M,int Y,int K) fillInk, strokeInk;
        public double Pen = 1, MiterLimit = 10;
        public int Cap, Join;
        public double Size = 12, Scale = 1, Leading, CharacterSpace, WordSpace, Rise;

        public void SetColor(bool fill, PdfColorSpace? space, int a, int b = 0, int c = 0, int k = 0)
        {
            int rgb = space?.Pack(a,b,c,k,Intent) ?? 0;
            if (fill)
            {
                FillSpace = space;
                Gradient = null;
                Pattern = false;
                Fill = rgb;
                fillInk = (a,b,c,k);
            }
            else
            {
                StrokeSpace = space;
                Stroke = rgb;
                strokeInk = (a,b,c,k);
            }
        }

        // ri or gs can occur between setting a color and painting with it.
        public void SetIntent(object? name)
        {
            var next = PdfColorSpace.Intent(name,Intent);
            if (Intent == next) return;
            Intent = next;
            if (FillSpace is { Components: 4, Profiled: true })
                Fill = FillSpace.Pack(fillInk.C,fillInk.M,fillInk.Y,fillInk.K,next);
            if (StrokeSpace is { Components: 4, Profiled: true })
                Stroke = StrokeSpace.Pack(strokeInk.C,strokeInk.M,strokeInk.Y,strokeInk.K,next);
        }
    }

    private readonly StringBuilder output = new();
    private readonly List<string> args = [];
    private readonly Stack<(int Level,BlockKind? Role,bool Replace,PdfTag? Tag,bool Artifact,bool Reverse)> tags = [];
    private bool artifact = inherited.Artifact;
    private PdfTag? activeTag = inherited.Tag;
    private BlockKind? role;
    private readonly List<(int Start,int End,string Value)> replacements = [];
    private PdfSyntax.Dict? properties;
    private bool reversed;
    private int heading, replacementStart;
    private string? replacement;
    private readonly Stack<(PdfMatrix Matrix, TextState Text)> saved = [];
    private readonly List<(int Start, int Length, DocumentBox Box, DocumentTextStyle Style, IReadOnlyList<DocumentGlyph> Glyphs,
        DocumentPaint Paint, int Mode, (int Rgb, double Width, double Opacity)? Stroke, DocumentTextTransform? Transform,
        IReadOnlyList<DocumentTextCell> Cells)> positions = [];
    private PdfMatrix? wordCell;
    private List<DocumentTextCell>? verticalCells;
    private DocumentPaint wordPaint;
    private int wordMode;
    private (int Rgb, double Width, double Opacity)? wordStroke;
    private List<(double,double,double,double)>? textClip;
    private bool textClipLimit;
    private List<DocumentGlyph>? glyphs;
    private bool missingOutline;
    private DocumentTextStyle wordStyle = new("", 12, 0);
    private static readonly DocumentBox Unpositioned = new(0, 0, 0, 0);
    private PdfMatrix matrix = initial, line = PdfMatrix.Identity, transform, start;
    private TextState state = inherited;
    private bool inText, positioned;
    private double cursor, startSize, left, top, right, bottom;
    private int wordStart = -1;
    private int length;
    internal string?[]? Tokens { get; init; }
    internal bool DisplayOnly { get; init; }

    private void EndWord()
    {
        if (wordStart < 0) return;
        var placement = wordCell is { } m ? new DocumentTextTransform(m.A,m.B,m.C,m.D,m.E,m.F) : null;
        wordCell = null;
        if (DisplayOnly && !missingOutline && glyphs is { Count: >0 })
        {
            // Outlines already include the final position and colour. Only
            // fallback words need the source string, font and cell metadata.
            painting.DisplayWords!.Add(new("",Unpositioned)
                { Glyphs=glyphs.ToArray(), Paint=wordPaint, RenderingMode=wordMode, Stroke=wordStroke });
        }
        else if (DisplayOnly)
        {
            painting.DisplayWords!.Add(new(output.ToString(wordStart,output.Length-wordStart),new(left,top,right,bottom))
                { Style=wordStyle, Paint=wordPaint, RenderingMode=wordMode, Stroke=wordStroke, TextTransform=placement,
                  VerticalCells=verticalCells ?? (IReadOnlyList<DocumentTextCell>)Array.Empty<DocumentTextCell>() });
        }
        else positions.Add((wordStart, output.Length - wordStart, new(left, top, right, bottom), wordStyle,
            !missingOutline && glyphs is { Count: >0 } ? Array.AsReadOnly(glyphs.ToArray()) : Array.Empty<DocumentGlyph>(), wordPaint, wordMode, wordStroke, placement,
            verticalCells?.AsReadOnly() ?? (IReadOnlyList<DocumentTextCell>)Array.Empty<DocumentTextCell>()));
        verticalCells = null;
        glyphs?.Clear();
        missingOutline = false;
        wordStart = -1;
    }

    public void Finish()
    {
        if (output.Length == 0) return;
        EndWord();
        if (DisplayOnly)
        {
            if (++painting.DisplayRuns>100000 || (length+=output.Length)>16*1024*1024)
                throw new InvalidDataException("Too much PDF text.");
            output.Clear();
            if (replacement!=null) { replacement=""; replacementStart=0; }
            replacements.Clear();
            return;
        }
        string raw = output.ToString();
        if (replacement != null)
        {
            replacements.Add((replacementStart,raw.Length,replacement));
            replacement = "";
            replacementStart = 0;
        }
        string text = raw.Trim();
        if (replacements.Count != 0)
        {
            var logical = new StringBuilder();
            int from = 0;
            foreach (var span in replacements)
            {
                logical.Append(raw,from,span.Start-from).Append(span.Value);
                from = span.End;
            }
            text = logical.Append(raw,from,raw.Length-from).ToString().Trim();
            replacements.Clear();
        }
        else if (reversed && text.Length > 1)
        {
            // The producer flagged a visual-order run. Reverse logical text only.
            // Keep each Unicode scalar intact and keep the original ink sequence.
            var logical = new StringBuilder(text.Length);
            for (int i = text.Length-1; i >= 0; i--)
            {
                if (i > 0 && char.IsSurrogatePair(text,i-1)) logical.Append(text,--i,2);
                else logical.Append(text[i]);
            }
            text = logical.ToString();
        }
        output.Clear();
        if (text.Length == 0 && positions.Count == 0) return;
        if (runs.Count >= 100000 || (length += text.Length) > 16 * 1024 * 1024) throw new InvalidDataException("Too much PDF text.");
        if (!positioned)
        {
            runs.Add(new(text, 0, 0, false, Unpositioned, []) { Tag = activeTag, Artifact = artifact, Level = heading, Role = role });
            return;
        }
        double height = Math.Max(1, Math.Sqrt(start.C * start.C + start.D * start.D) * startSize);
        if (!double.IsFinite(height)) throw new InvalidDataException("PDF transform overflow.");
        var words = new List<DocumentWord>(positions.Count);
        foreach (var (offset, count, box, style, outlines, paint, mode, stroke, placement, cells) in positions)
            words.Add(new(raw.Substring(offset, count), box)
                { Style = style, Glyphs = outlines, Paint = paint, RenderingMode = mode, Stroke = stroke, TextTransform = placement, VerticalCells = cells });
        // /ActualText can replace only whitespace. Keep the logical run in
        // reading order without inventing a word or painting the replacement.
        DocumentBox bounds;
        if (positions.Count == 0)
        {
            double y = pageHeight - start.F;
            if (!double.IsFinite(start.E) || !double.IsFinite(y)) throw new InvalidDataException("PDF transform overflow.");
            bounds = new(start.E, y, start.E, y);
        }
        else bounds = new(positions.Min(w => w.Box.Left), positions.Min(w => w.Box.Top),
            positions.Max(w => w.Box.Right), positions.Max(w => w.Box.Bottom));
        positions.Clear();
        runs.Add(new(text, start.F, height, positioned, bounds, words) { Tag = activeTag, Artifact = artifact, Level = heading, Role = role,
            LeadingSpace = char.IsWhiteSpace(raw[0]), TrailingSpace = char.IsWhiteSpace(raw[^1]) });
    }

    public void Append(string stream, int[]? contentEnds = null)
    {
        var input = new PdfSyntax(stream) { ContentEnds = contentEnds, Tokens=Tokens };
        string op;
        while ((op = input.Next()) != "")
        {
            if (op == "<<") { properties = (PdfSyntax.Dict)input.Value(op); continue; }
            if (op == "BI") { Finish(); inline(input, matrix, state with { Tag = activeTag, Artifact = artifact }); args.Clear(); continue; }
            if (op[0] is '/' or '(' or '+' or '-' or '.' or >= '0' and <= '9')
            {
                if (args.Count >= 100000) throw new InvalidDataException("Too many PDF operands.");
                args.Add(op);
                continue;
            }
            if (op is "[" or "]") continue;
            switch (op)
            {
                case "BMC" or "BDC":
                    if (tags.Count >= 128) throw new InvalidDataException("Too many PDF tags.");
                    var info = op == "BDC" ? mark?.Invoke(args.Count > 1 ? args[1] : null,properties) : null;
                    string? actual = info?.Text ?? properties?.Get("/ActualText") as string;
                    bool replace = op == "BDC" && replacement == null && actual != null;
                    tags.Push((heading,role,replace,activeTag,artifact,reversed));
                    if (args.FirstOrDefault() == "/ReversedChars" && !reversed)
                    {
                        Finish();
                        reversed = true;
                    }
                    if (!artifact && args.FirstOrDefault() == "/Artifact")
                    {
                        Finish();
                        artifact = true;
                    }
                    if (info?.Tag is { } nextTag)
                    {
                        Finish();
                        activeTag = nextTag;
                    }
                    string? name = args.FirstOrDefault();
                    if (name is ['/', 'H', >= '1' and <= '6'] or "/H" or "/Title")
                    {
                        Finish();
                        heading = name.Length == 3 ? name[2]-'0' : 1;
                        role = null;
                    }
                    else if (name is "/Caption" or "/Code" or "/Formula" or "/Note" or "/LI")
                    {
                        Finish();
                        heading = 0;
                        role = name switch
                        {
                            "/Caption" => BlockKind.Caption, "/Code" => BlockKind.Code, "/Formula" => BlockKind.Formula,
                            "/Note" => BlockKind.Footnote, _ => BlockKind.ListItem
                        };
                    }
                    if (replace)
                    {
                        replacement = PdfReader.FieldText(actual) ?? "";
                        replacementStart = output.Length;
                    }
                    break;
                case "EMC" when tags.Count > 0:
                    var tag = tags.Pop();
                    if (tag.Replace)
                    {
                        if (output.Length > replacementStart) replacements.Add((replacementStart,output.Length,replacement!));
                        replacement = null;
                    }
                    if (reversed != tag.Reverse) Finish();
                    reversed = tag.Reverse;
                    if (heading != tag.Level || role != tag.Role || activeTag != tag.Tag || artifact != tag.Artifact) Finish();
                    artifact = tag.Artifact;
                    activeTag = tag.Tag;
                    role = tag.Role;
                    heading = tag.Level;
                    break;
                case "q":
                    if (saved.Count > 128) throw new InvalidDataException("Graphics nesting limit.");
                    saved.Push((matrix, state)); break;
                case "Q" when saved.Count > 0: EndWord(); (matrix, state) = saved.Pop(); break;
                case "cm" when args.Count >= 6: matrix = matrix.Apply(Matrix()); break;
                case "Do" when args.Count > 0: Finish(); draw(args[^1], matrix, state with { Tag = activeTag, Artifact = artifact }); break;
                case "gs" when args.Count > 0: EndWord(); state = graphicsState(args[^1], matrix, state); break;
                case "Tr" when args.Count > 0:
                    EndWord();
                    int mode = (int)Number(args[^1]);
                    if (mode is >= 0 and <= 7) state.TextMode = mode;
                    break;
                case "BT": Finish(); inText = true; positioned = false; line = PdfMatrix.Identity; cursor = 0; break;
                case "ET":
                    Finish();
                    // Combine every text-showing operation, including earlier
                    // lines, before intersecting with the existing clip once.
                    if (textClip != null)
                    {
                        painting.Intersect(ref state,new DocumentPath(textClipLimit ? [] : textClip.AsReadOnly(),false));
                        textClip = null;
                        textClipLimit = false;
                    }
                    inText = false;
                    break;
                case "Tf" when args.Count >= 2:
                    state.Font = fontFor(args[^2]); state.Size = Math.Abs(Number(args[^1])); break;
                case "TL" when args.Count > 0: state.Leading = Number(args[^1]); break;
                case "Tc" when args.Count > 0: state.CharacterSpace = Number(args[^1]); break;
                case "Tw" when args.Count > 0: state.WordSpace = Number(args[^1]); break;
                case "Tz" when args.Count > 0: state.Scale = Number(args[^1]) / 100; break;
                case "Ts" when args.Count > 0: state.Rise = Number(args[^1]); break;
                case "Tm" when args.Count >= 6:
                    Move(Matrix()); break;
                case "Td":
                case "TD":
                    if (args.Count >= 2)
                    {
                        double dy = Number(args[^1]);
                        if (op == "TD") state.Leading = -dy;
                        Move(line.Shift(Number(args[^2]), dy));
                    }
                    break;
                case "T*": NextLine(); break;
                case "'":
                case "\"":
                case "Tj":
                    if (op == "\"" && args.Count >= 3)
                    {
                        state.WordSpace = Number(args[^3]);
                        state.CharacterSpace = Number(args[^2]);
                    }
                    if (op != "Tj") NextLine();
                    if (inText && args.Count > 0) Show(args[^1]);
                    break;
                case "TJ" when inText:
                    foreach (var item in args)
                    {
                        if (item.StartsWith('(')) Show(item);
                        else
                        {
                            double adjustment = Number(item);
                            cursor -= adjustment * .001 * state.Size * (state.Font.Vertical ? 1 : state.Scale);
                            if (adjustment <= -200 && output.Length > 0 && !char.IsWhiteSpace(output[^1]))
                            {
                                EndWord();
                                output.Append(' ');
                            }
                        }
                    }
                    break;
            }
            Paint(op);
            properties = null;
            args.Clear();
        }
    }

    private PdfMatrix Matrix() => new(Number(args[^6]), Number(args[^5]), Number(args[^4]), Number(args[^3]), Number(args[^2]), Number(args[^1]));

    private void Move(PdfMatrix transform)
    {
        if (output.Length > 0)
        {
            double gap = transform.E - (line.E + line.A * cursor);
            if (!positioned || Math.Abs(transform.F - line.F) > .1 || transform.E < line.E ||
                gap > Math.Abs(line.A * state.Scale) * startSize * 1.5) Finish();
        }
        line = transform;
        cursor = 0;
        positioned = true;
    }

    private void NextLine()
    {
        Finish();
        line = line.Shift(0, -state.Leading);
        cursor = 0;
    }

    private void Show(string token)
    {
        if (!token.StartsWith('(')) throw new InvalidDataException("Expected PDF text.");
        transform = matrix.Apply(line).Shift(0, state.Rise);
        state.Font.Decode(token, Glyph);
    }

    private void Glyph(ReadOnlySpan<char> value, double advance, bool wordSpace, int code) =>
        Glyph(value,advance,wordSpace,code,null,0);

    private void Glyph(ReadOnlySpan<char> value,double advance,bool wordSpace,int code,PdfTrueType? face,int shaped)
    {
        // A single code may produce multiple Unicode characters. Advance only
        // once, using the original code, before expanding any ligature.
        double x = cursor;
        double width = advance * state.Size * state.Scale;
        double spacing = state.CharacterSpace + (wordSpace ? state.WordSpace : 0);
        double y = 0;
        if (state.Font.Vertical)
        {
            var metric = state.Font.VerticalMetrics(code);
            x = -metric.X*state.Size*state.Scale;
            y = cursor-metric.Y*state.Size;
            cursor += metric.Advance*state.Size+spacing;
        }
        else cursor += width + spacing*state.Scale;
        if (!double.IsFinite(cursor)) throw new InvalidDataException("PDF advance overflow.");
        if (output.Length == 0)
        {
            start = transform;
            startSize = state.Size;
        }
        bool placed = false;
        foreach (char c in value)
        {
            if (positioned && char.IsWhiteSpace(c)) EndWord();
            else if (positioned)
            {
                if (wordStart < 0)
                {
                    wordStart = output.Length;
                    // Type 3 glyph procedures control their own paint operations.
                    wordMode = state.Font.Outlines is PdfType3 ? 0 : state.TextMode;
                    wordPaint = painting.Next(state, wordMode is 1 or 5);
                    if (wordMode is 3 or 7) wordPaint = wordPaint with { Opacity = 0 };
                    wordStroke = null;
                    if (wordMode is 1 or 2 or 5 or 6)
                    {
                        double pen = state.Pen * Math.Sqrt(matrix.A*matrix.A + matrix.B*matrix.B);
                        if (double.IsFinite(pen)) wordStroke = (state.Stroke,pen,state.StrokeAlpha);
                    }
                    int color = wordMode is 1 or 5 ? state.Stroke : state.Fill;
                    double size = Math.Sqrt(transform.C * transform.C + transform.D * transform.D) * state.Size;
                    if (wordStyle.Size != size || wordStyle.Font != state.Font.Name || wordStyle.Rgb != color)
                        wordStyle = new(state.Font.Name, size, color);
                    left = top = double.PositiveInfinity;
                    right = bottom = double.NegativeInfinity;
                }
                if (!placed) IncludeGlyph(x, y, width, value);
                if (!placed && (!missingOutline || wordMode >= 4))
                {
                    if (wordMode >= 4) textClip ??= [];
                    var outline = (face ?? state.Font.Outlines as PdfTrueType) is { } tt
                        ? tt.PlaceGlyph(shaped,code,value,transform.Shift(x,y),pageHeight,state.Size,state.Scale,wordStyle.Rgb,advance)
                        : state.Font.Outlines?.Place(code,value,transform.Shift(x,y),pageHeight,state.Size,state.Scale,wordStyle.Rgb);
                    if (outline is { } glyph)
                    {
                        if (!missingOutline) (glyphs ??= []).Add(glyph);
                        if (wordMode >= 4 && !textClipLimit) glyph.Trace(ClipEdge);
                    }
                    else missingOutline = true;
                    placed = true;
                }
            }
            if (c is >= '\uFB00' and <= '\uFB06')
                output.Append(c switch { '\uFB00' => "ff", '\uFB01' => "fi", '\uFB02' => "fl", '\uFB03' => "ffi", '\uFB04' => "ffl", _ => "st" });
            else output.Append(c);
        }
        if (output.Length > 16 * 1024 * 1024) throw new InvalidDataException("Too much PDF text.");
    }

    private void ClipEdge(double x1, double y1, double x2, double y2)
    {
        if (pathBudget.Edges <= 0 || textClip!.Count >= MaxShapes) { textClipLimit = true; return; }
        pathBudget.Edges--;
        textClip.Add((x1,y1,x2,y2));
    }

    private void IncludeGlyph(double x, double y, double width, ReadOnlySpan<char> value)
    {
        // Project both axes of the glyph cell. Ascent and descent are estimates.
        var m = y == 0 ? transform : transform.Shift(0,y);
        double dx = m.A * width, dy = m.B * width, upX = m.C * state.Size, upY = m.D * state.Size;
        double ox = m.E + m.A * x - upX * .15, oy = pageHeight - m.F - m.B * x + upY * .15;
        if (!double.IsFinite(ox + oy + dx + dy + upX + upY)) throw new InvalidDataException("PDF transform overflow.");
        // A bounding rectangle alone loses the direction of the baseline.
        // Retain the first and last top corners, including TJ adjustments.
        if (state.Font.Vertical)
        {
            if ((verticalCells ??= []).Count >= 65536) throw new InvalidDataException("Too many vertical cells.");
            verticalCells.Add(new(value.ToString(),new(dx,-dy,-upX,upY,ox+upX,oy-upY)));
        }
        else if ((m.B != 0 || m.C != 0 || m.A*state.Scale < 0 || m.D < 0))
        {
            double u = ox+upX, v = oy-upY;
            var cell = wordCell ?? new PdfMatrix(0,0,-upX,upY,u,v);
            wordCell = cell with { A = u+dx-cell.E, B = v-dy-cell.F };
        }
        left = Math.Min(left, ox + Math.Min(0, dx) + Math.Min(0, upX));
        right = Math.Max(right, ox + Math.Max(0, dx) + Math.Max(0, upX));
        top = Math.Min(top, oy - Math.Max(0, dy) - Math.Max(0, upY));
        bottom = Math.Max(bottom, oy - Math.Min(0, dy) - Math.Min(0, upY));
    }

    internal static double Number(string? token) =>
        double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) && double.IsFinite(value) ? value : 0;
}
