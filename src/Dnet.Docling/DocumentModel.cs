using System.Text;

namespace Dnet.Docling;

/// <summary>Page dimensions in source units. PDF coordinates are in points.</summary>
public sealed record DocumentPage(int Number, double Width, double Height)
{
    /// <summary>Clockwise display rotation in degrees. Source rectangles stay in unrotated page coordinates.</summary>
    public int Rotation { get; internal init; }
    /// <summary>Simple painted paths in page coordinates, in paint order.</summary>
    public IReadOnlyList<DocumentShape> Shapes { get; internal init; } = [];
    /// <summary>Clipping paths in definition order. Clip indices start at one, with zero for the whole page.</summary>
    public IReadOnlyList<DocumentClip> Clips { get; internal init; } = [];
    /// <summary>Transparency groups ordered by their first painting operation.</summary>
    public IReadOnlyList<DocumentTransparencyGroup> Groups { get; internal init; } = [];
    /// <summary>Positioned display text outside the reading order, including PDF artifacts and Excel continuation pages.</summary>
    public IReadOnlyList<DocumentWord> ArtifactWords { get; internal init; } = [];
    /// <summary>PDF artifact image placements retained for display outside the reading order.</summary>
    public IReadOnlyList<DocumentBlock> ArtifactPictures { get; internal init; } = [];
    /// <summary>Text painted inside soft masks, excluded from reading order and chunks.</summary>
    public IReadOnlyList<DocumentWord> MaskWords { get; internal init; } = [];
    /// <summary>Picture placements inside soft masks, excluded from reading order and chunks.</summary>
    public IReadOnlyList<DocumentBlock> MaskPictures { get; internal init; } = [];
}

/// <summary>Composites the marks between Paint.Order and EndOrder as one PDF form.
/// Isolated groups start with a transparent backdrop.</summary>
public sealed record DocumentTransparencyGroup(DocumentPaint Paint, int EndOrder, bool Isolated)
{
    /// <summary>Each object replaces earlier objects in its footprint, even at partial opacity.</summary>
    public bool Knockout { get; internal init; }
    /// <summary>Alpha or Luminosity for groups that define a soft mask. Null for visible groups.</summary>
    public string? MaskMode { get; internal init; }
    /// <summary>RGB backdrop used for luminosity outside the mask's marks.</summary>
    public int BackdropRgb { get; internal init; }
    /// <summary>Maps the 256 possible alpha or luminosity samples to opacity. Empty uses the identity mapping.</summary>
    public ReadOnlyMemory<byte> MaskTransfer { get; internal init; }
}

/// <summary>One PDF path intersected with its parent clipping region.</summary>
public sealed record DocumentClip(DocumentPath Path, int Parent);

/// <summary>Source painting sequence, opacity from zero to one, PDF blend mode and one-based page clip index.</summary>
public readonly record struct DocumentPaint(int Order, double Opacity, string BlendMode, int Clip)
{
    /// <summary>Opening order of the applicable soft mask group on this page. Zero for no mask.</summary>
    public int SoftMask { get; internal init; }
    /// <summary>PDF AIS. Constant alpha and the soft mask modify geometric coverage in knockout groups.</summary>
    public bool AlphaIsShape { get; internal init; }
}

/// <summary>A closed set of directed edges in unrotated page coordinates. Uses nonzero winding unless EvenOdd is set.</summary>
public sealed record DocumentPath(IReadOnlyList<(double X1, double Y1, double X2, double Y2)> Segments, bool EvenOdd);

/// <summary>PDF stroke geometry in page coordinates. Cap is 0 for butt, 1 for round, 2 for projecting square.
/// Join is 0 for miter, 1 for round, 2 for bevel. The vectors (A,B) and (C,D) are the transformed
/// pen radii. Zero radii denote a device hairline. StartsContour and ClosesContour mark subpath boundaries.</summary>
public sealed record DocumentStroke(int Cap,int Join,double MiterLimit,double A,double B,double C,double D,
    bool StartsContour,bool ClosesContour);

/// <summary>A fill or stroked segment, with packed RGB color and stroke width in points.</summary>
public sealed record DocumentShape(double X1, double Y1, double X2, double Y2, int Rgb, double StrokeWidth, bool Filled)
{
    /// <summary>Original PDF pen and contour boundaries, when available. Segments with the same paint order form one stroke.</summary>
    public DocumentStroke? Stroke { get; internal init; }
    internal PdfGradient? Gradient { get; init; }
    /// <summary>Whether this shape has an axial or radial color ramp.</summary>
    public bool HasGradient => Gradient != null;
    /// <summary>Samples the paint at a page coordinate before clipping. Null means outside the gradient.</summary>
    public int? ColorAt(double x, double y) => Gradient == null ? Rgb : Gradient.Sample(x,y);
    /// <summary>For nonrectangular fills the four coordinates bound this flattened path.</summary>
    public DocumentPath? Path { get; internal init; }
    /// <summary>Original PDF compositing state.</summary>
    public DocumentPaint? Paint { get; internal init; }
}

/// <summary>Font name, effective size in points and packed foreground RGB value at the start of a word.</summary>
public sealed record DocumentTextStyle(string Font, double Size, int Rgb);

/// <summary>One adjustable TrueType or CFF2 axis, in the font's design units. Font uses the same name as DocumentTextStyle.</summary>
public sealed record DocumentFontAxis(string Font, string Tag, double Minimum, double DefaultValue, double Maximum);

/// <summary>One outline entry in reading order. Levels and physical pages start at one.
/// A null page indicates an unresolved or external destination. Optional offsets
/// are relative to the top left of the visible, unrotated page.</summary>
public sealed record DocumentBookmark(string Title, int Level, int? PageNumber, double? Left = null, double? Top = null);

/// <summary>Estimated rectangle relative to the top left of a source page.</summary>
public sealed record DocumentBox(double Left, double Top, double Right, double Bottom);

/// <summary>One source rectangle with its page and half-open character range in Docling JSON.</summary>
public sealed record DocumentProvenance(int PageNumber, DocumentBox Box, int Start, int End);

/// <summary>Oriented PDF word cell for fallback rendering. The top left is (E,F), the baseline direction
/// spans (A,B) and the downward direction spans (C,D), in unrotated page coordinates.</summary>
public sealed record DocumentTextTransform(double A,double B,double C,double D,double E,double F);

/// <summary>One vertical PDF character code with its own horizontal and vertical axes.</summary>
public sealed record DocumentTextCell(string Text, DocumentTextTransform Transform);

/// <summary>One word with an estimated page rectangle.</summary>
public sealed record DocumentWord(string Text, DocumentBox Box)
{
    /// <summary>Optional orientation for rotated, reflected or sheared horizontal PDF writing. Box remains axis-aligned.</summary>
    public DocumentTextTransform? TextTransform { get; internal init; }
    /// <summary>Per-code placements for vertical writing, including custom W2 origins and spacing.</summary>
    public IReadOnlyList<DocumentTextCell> VerticalCells { get; internal init; } = [];
    /// <summary>Source typography when available.</summary>
    public DocumentTextStyle? Style { get; internal init; }
    /// <summary>Positioned TrueType or CFF outlines from the original PDF. Empty when a word needs fallback rendering.
    /// Font programs and outlines are omitted from JSON exports.</summary>
    public IReadOnlyList<DocumentGlyph> Glyphs { get; internal init; } = [];
    /// <summary>PDF text rendering mode from 0 to 7. Bit 2 adds the glyphs to the clip at the end of the text object.</summary>
    public int RenderingMode { get; internal init; }
    /// <summary>Stroke color, width in page units and opacity for outlined PDF text.</summary>
    public (int Rgb, double Width, double Opacity)? Stroke { get; internal init; }
    /// <summary>Original PDF compositing state for the word.</summary>
    public DocumentPaint? Paint { get; internal init; }
}

/// <summary>An embedded, locally available image. No external URL is fetched.</summary>
public sealed class DocumentImage
{
    internal DocumentImage(string name, string mediaType, byte[] bytes) =>
        (Name, MediaType, Bytes) = (name, mediaType, bytes);

    /// <summary>Original resource name, without a directory.</summary>
    public string Name { get; }
    /// <summary>Image MIME type.</summary>
    public string MediaType { get; }
    /// <summary>Encoded resource data.</summary>
    public ReadOnlyMemory<byte> Bytes { get; }
    internal int JpxAlpha { get; set; }

    /// <summary>Decodes supported JP2 or J2C resources to PNG. Returns null for other formats or unsupported streams.</summary>
    public DocumentImage? DecodeJpeg2000() =>
        MediaType is "image/jp2" or "image/j2c" ? Jpeg2000.Png(Bytes,JpxAlpha) : null;

    /// <summary>Optional grayscale opacity mask for the PDF image.</summary>
    public DocumentImage? SoftMask { get; internal set; }
    /// <summary>Whether the grayscale opacity samples are inverted.</summary>
    public bool InvertMask { get; internal set; }
    /// <summary>Optional packed RGB background preblended into PDF image samples. Remove this matte using the soft mask before compositing.</summary>
    public int? MatteRgb { get; internal set; }
    /// <summary>Whether the PDF requests interpolation between image samples.</summary>
    public bool Interpolate { get; internal set; }
    /// <summary>Returns a self-contained data URL.</summary>
    public string ToDataUrl() => "data:" + MediaType + ";base64," + Convert.ToBase64String(Bytes.Span);
}

public sealed partial record DocumentBlock
{
    // Keep the six matrix coefficients off ordinary text blocks. Placements
    // are immutable so record copies can share them across edits.
    private sealed record ImagePlacement((double A, double B, double C, double D, double E, double F)? Transform,
        IReadOnlyList<DocumentPath> Clips);
    private static readonly ImagePlacement Unplaced = new(null, []);
    private readonly ImagePlacement placement = Unplaced;

    /// <summary>Original source ranges imported from a Docling JSON prov array, in order.</summary>
    public IReadOnlyList<DocumentProvenance> Provenance { get; internal init; } = [];
    internal bool RawHtml { get; init; }
    internal bool BlankBefore { get; set; }
    internal bool Literal { get; init; }
    /// <summary>True for tables containing cached series from an Office bar or column chart.</summary>
    public bool IsBarChart { get; internal init; }
    // The series table remains extractable, but its page already paints the chart.
    internal bool DrawnChart { get; init; }
    /// <summary>Positioned text from PDF and Office pages. Office advances and line wrapping are approximate.</summary>
    public IReadOnlyList<DocumentWord> Words { get; internal init; } = [];
    /// <summary>Source structure element of this block, if identified. Inline spans share their enclosing block.</summary>
    public DocumentStructureNode? Structure { get; internal init; }
    /// <summary>Zero-based index of the enclosing heading, if any.</summary>
    public int? ParentIndex { get; internal set; }
    /// <summary>Position in page coordinates when provided by the reader.</summary>
    public DocumentBox? Box { get; internal init; }
    /// <summary>Source part, sheet or named section.</summary>
    public string? Source { get; internal init; }
    /// <summary>Zero-based embedded resource index, when available.</summary>
    public int? ImageIndex { get; internal init; }
    /// <summary>Maps normalized image coordinates u,v from the top left to page coordinates
    /// (A*u+C*v+E, B*u+D*v+F). Null uses the bounding box.</summary>
    public (double A, double B, double C, double D, double E, double F)? ImageTransform
    {
        get => placement.Transform;
        internal init => placement = placement with { Transform = value };
    }
    /// <summary>PDF clipping paths intersected for this image placement. The extracted resource stays intact.</summary>
    public IReadOnlyList<DocumentPath> ImageClips
    {
        get => placement.Clips;
        internal init
        {
            if (value.Count != 0 || placement.Clips.Count != 0) placement = placement with { Clips = value };
        }
    }
    /// <summary>Original PDF compositing state for an image or corrected text.</summary>
    public DocumentPaint? Paint { get; internal init; }
    /// <summary>Accessible description of the image.</summary>
    public string AlternativeText { get; internal init; } = "";

    /// <summary>Returns the zero-based anchor and dimensions of a table cell, including covered positions.</summary>
    public (int Row,int Column,int Height,int Width) CellSpan(int row,int column)
    {
        if ((uint)row >= Rows.Count || column < 0) throw new ArgumentOutOfRangeException();
        return Rows is DocumentTable.SpannedRows merged && merged.Map.TryGetValue((row,column),out var cell)
            ? cell : (row,column,1,1);
    }

    /// <summary>Exports a table as delimited text, quoting delimiters, newlines and double quotes.</summary>
    public string ToCsv(char delimiter = ',') => Csv(delimiter,false);

    internal string ToSpreadsheetCsv() => Csv(',',true);

    private static bool NeedsTextPrefix(string value)
    {
        foreach (char c in value)
        {
            if (c is '\t' or '\r' or '\n') return true;
            if (char.IsWhiteSpace(c) || char.IsControl(c) ||
                char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format) continue;
            if (c is '+' or '-')
            {
                // Keep simple signed numbers numeric. Do not evaluate expressions.
                const System.Globalization.NumberStyles style = System.Globalization.NumberStyles.AllowLeadingSign
                    | System.Globalization.NumberStyles.AllowDecimalPoint;
                return !decimal.TryParse(value.AsSpan().Trim(),style,System.Globalization.CultureInfo.InvariantCulture,out _);
            }
            return c is '=' or '@' or '＝' or '＋' or '－' or '＠';
        }
        return false;
    }

    private string Csv(char delimiter,bool spreadsheet)
    {
        if (Kind != BlockKind.Table) throw new InvalidOperationException("CSV requires a table.");
        if (delimiter is '"' or '\r' or '\n') throw new ArgumentOutOfRangeException(nameof(delimiter));
        var result = new StringBuilder();
        for (int r = 0; r < Rows.Count; r++)
        {
            if (r != 0) result.Append("\r\n");
            for (int c = 0; c < Rows[r].Count; c++)
            {
                if (c != 0) result.Append(delimiter);
                string value = Rows[r][c];
                bool prefix = spreadsheet && NeedsTextPrefix(value);
                if (prefix || value.Contains(delimiter) || value.AsSpan().IndexOfAny('"', '\r', '\n') >= 0
                    || spreadsheet && value.AsSpan().IndexOfAny(';','\t') >= 0)
                {
                    result.Append('"');
                    if (prefix) result.Append('\'');
                    result.Append(value.Replace("\"", "\"\"")).Append('"');
                }
                else result.Append(value);
            }
        }
        return result.ToString();
    }

    internal string Plain(MarkdownInline? markdown = null)
    {
        if (Literal) return Text;
        if (Kind == BlockKind.Picture) return AlternativeText;
        if (Kind == BlockKind.Code)
        {
            if (markdown != null) return MarkdownReader.Code(Text).Body;
            int start = Text.IndexOf('\n'), end = Text.LastIndexOf('\n');
            return start >= 0 && end > start ? Text[(start + 1)..end] : Text;
        }
        if (Kind != BlockKind.Table) return markdown?.Render(Text,false) ?? Inline.Render(Text, false);
        var text = new StringBuilder();
        foreach (var row in Rows)
        {
            if (text.Length != 0) text.Append('\n');
            text.AppendJoin('\t', markdown == null ? row : row.Select(cell => markdown.Render(cell,false)));
        }
        return text.ToString();
    }
}

public sealed partial class DoclingDocument
{
    /// <summary>Source file name.</summary>
    public string Name { get; internal set; } = "";
    /// <summary>Source elements of a tagged PDF in depth-first order. Empty for untagged documents.</summary>
    public IReadOnlyList<DocumentStructureNode> Structure { get; internal init; } = [];
    /// <summary>Number of incremental updates applied while reading this PDF snapshot.</summary>
    public int PdfUpdateCount { get; internal init; }
    /// <summary>Editable fields of the input PDF. Excludes password, read-only and signature fields.</summary>
    public IReadOnlyList<PdfFormField> PdfFields { get; internal init; } = [];
    /// <summary>Physical pages where available.</summary>
    public IReadOnlyList<DocumentPage> Pages { get; }
    /// <summary>Variation axes discovered in embedded OpenType fonts. Excluded from JSON along with glyph outlines.</summary>
    public IReadOnlyList<DocumentFontAxis> FontAxes { get; internal init; } = [];
    /// <summary>Source bookmarks in outline order, including entries without a local destination.</summary>
    public IReadOnlyList<DocumentBookmark> Bookmarks { get; }
    /// <summary>Embedded resources in extraction order.</summary>
    public IReadOnlyList<DocumentImage> Images { get; }
    /// <summary>Reader-provided metadata such as author, title and subject.</summary>
    public IReadOnlyDictionary<string, string> Metadata { get; }

    /// <summary>Detected preview substitutions, resource limits or unsupported features.
    /// An empty list does not imply full format conformance. Values survive extended JSON export.</summary>
    public IReadOnlyList<string> CompatibilityWarnings => Metadata
        .Where(pair=>pair.Value == "true" && pair.Key.StartsWith("compatibility.",StringComparison.Ordinal))
        .Select(pair=>pair.Key["compatibility.".Length..]).Order(StringComparer.Ordinal).ToArray();

    /// <summary>Exports the supported DoclingDocument JSON structure without reflection.</summary>
    public string ToJson() => DoclingJson.Write(this, false);

    /// <summary>Optionally retains Dnet metadata, bookmarks, image bytes, source labels and word boxes in a dnet extension.</summary>
    public string ToJson(bool includeExtensions) => DoclingJson.Write(this, includeExtensions);

    /// <summary>Writes Docling JSON as UTF-8 in batches and leaves the stream open. Discard partial output on failure.</summary>
    public void WriteJson(Stream destination,bool includeExtensions = false) =>
        DoclingJson.WriteTo(this,destination,includeExtensions);

    /// <summary>Exports readable text with tab-separated table cells.</summary>
    public string ToPlainText()
    {
        var text = new StringBuilder();
        var markdown = MarkdownInput ? new MarkdownInline(Blocks) : null;
        BlockKind? previous = null;
        foreach (var block in Blocks)
        {
            if (markdown?.Definition(block) == true) continue;
            if (text.Length > 0) text.Append(block.SeparatorAfter(previous));
            text.Append(block.Plain(markdown));
            previous = block.Kind;
        }
        return text.ToString();
    }

    /// <summary>Writes an HTML article. Literal markup is escaped and only local images can be embedded.</summary>
    public string ToHtml(bool embedImages = false)
    {
        var html = new StringBuilder("<article>");
        WriteHtml(html,embedImages,0,null,false);
        return html.Append("</article>").ToString();
    }

    /// <summary>Exports a Markdown input as a GFM HTML fragment. Only use with trusted sources.
    /// Preserves raw HTML, event attributes and image URLs. GFM tag filtering does not sanitize the result.
    /// Use ToHtml for untrusted documents.</summary>
    /// <param name="filterTags">Apply GFM's disallowed raw HTML extension.</param>
    /// <param name="extendedAutolinks">Recognize bare URLs and email addresses.</param>
    public string ToTrustedGfmHtml(bool filterTags = true,bool extendedAutolinks = true)
    {
        if (!MarkdownInput) throw new InvalidOperationException("GFM export requires Markdown input.");
        var html = new StringBuilder();
        WriteHtml(html,false,0,null,false,true,filterTags,extendedAutolinks);
        return html.ToString();
    }

    /// <summary>Exports trusted Markdown with cmark-gfm conventions for code, emphasis,
    /// tasks and autolinks. Raw HTML and arbitrary destinations require trusted input.</summary>
    public string ToTrustedCmarkGfmHtml()
    {
        if (!MarkdownInput) throw new InvalidOperationException("GFM export requires Markdown input.");
        var html = new StringBuilder();
        WriteHtml(html,false,0,null,false,true,cmark:true);
        return html.ToString();
    }

    internal void WriteHtml(StringBuilder html,bool embedImages,int depth,MarkdownInline? parent,bool tight,bool trusted = false,
        bool filterTags = true,bool extendedAutolinks = true,bool cmark = false)
    {
        bool list = false;
        filterTags = parent?.FilterTags ?? filterTags;
        extendedAutolinks = parent?.ExtendedAutolinks ?? extendedAutolinks;
        var markdown = MarkdownInput ? new MarkdownHtml(html,Blocks,parent,trusted,filterTags,extendedAutolinks,parent?.Cmark ?? cmark) : null;
        for (int index = 0; index < Blocks.Count; index++)
        {
            var b = Blocks[index];
            if (html.Length > 32 * 1024 * 1024) throw new InvalidOperationException("HTML output limit.");
            if (markdown != null)
            {
                if (b.RawHtml)
                {
                    if (trusted)
                    {
                        if (index > 0 && html.Length > 0 && html[^1] != '\n') html.Append('\n');
                        html.Append(filterTags ? MarkdownTags.Filter(b.Text) : b.Text).Append('\n');
                    }
                    else html.Append("<p>").Append(Inline.Encode(b.Text)).Append("</p>");
                    continue;
                }
                if (trusted && b.Kind == BlockKind.Picture)
                {
                    if (!tight) html.Append("<p>");
                    html.Append(markdown.InlineText.Render(b.Text,true));
                    if (!tight) html.Append("</p>");
                    continue;
                }
                if (b.Kind is BlockKind.ListItem or BlockKind.Quote && depth >= 32)
                {
                    html.Append(Inline.Encode(b.Text));
                    continue;
                }
                if (b.Kind == BlockKind.ListItem) { markdown.List(ref index,embedImages,depth); continue; }
                if (markdown.InlineText.Definition(b)) continue;
                if (b.Kind == BlockKind.Code) { markdown.Code(b.Text); continue; }
                if (b.Kind == BlockKind.Paragraph && MarkdownReader.Rule(b.Text)) { html.Append("<hr>"); continue; }
                if (b.Kind == BlockKind.Quote) { markdown.Quote(b.Text,embedImages,depth); continue; }
                if (tight && b.Kind == BlockKind.Paragraph)
                {
                    if (index != 0 && html.Length > 0 && html[^1] == '>') html.Append('\n');
                    html.Append(b.Literal ? Inline.Encode(b.Text) : markdown.InlineText.Render(b.Text,true));
                    if (index+1 < Blocks.Count) html.Append('\n');
                    continue;
                }
            }
            if (list && b.Kind != BlockKind.ListItem) { html.Append("</ul>"); list = false; }
            if (b.Kind == BlockKind.Table)
            {
                string[] alignment = markdown == null ? [] : MarkdownHtml.Alignment(b.Text);
                html.Append(markdown == null ? "<table>" : "<table><thead>");
                for (int r = 0; r < b.Rows.Count; r++)
                {
                    if (markdown != null && r == 1) html.Append("</thead><tbody>");
                    html.Append("<tr>");
                    string cell = r == 0 ? "th" : "td";
                    for (int c = 0; c < b.Rows[r].Count; c++)
                    {
                        var span = b.CellSpan(r,c);
                        if (span.Row != r || span.Column != c) continue;
                        html.Append('<').Append(cell);
                        if (c < alignment.Length && alignment[c].Length != 0)
                            html.Append(" align=\"").Append(alignment[c]).Append('"');
                        if (span.Height > 1) html.Append(" rowspan=\"").Append(span.Height).Append('"');
                        if (span.Width > 1) html.Append(" colspan=\"").Append(span.Width).Append('"');
                        html.Append('>').Append(markdown?.InlineText.Render(b.Rows[r][c],true) ?? Inline.Encode(b.Rows[r][c]).Replace("\n", "<br>"))
                            .Append("</").Append(cell).Append('>');
                    }
                    html.Append("</tr>");
                }
                if (markdown != null) html.Append(b.Rows.Count == 1 ? "</thead>" : "</tbody>");
                html.Append("</table>");
                continue;
            }
            if (b.Kind == BlockKind.Picture)
            {
                string alt = Inline.Encode(b.AlternativeText);
                html.Append("<figure>");
                if (embedImages && b.ImageIndex is int resource)
                    html.Append("<img alt=\"").Append(alt).Append("\" src=\"").Append(Images[resource].ToDataUrl()).Append("\">");
                else html.Append(alt);
                html.Append("</figure>");
                continue;
            }
            if (b.Kind == BlockKind.ListItem && !list) { html.Append("<ul>"); list = true; }
            string tag = b.Kind switch
            {
                BlockKind.Heading => "h" + b.HeadingLevel,
                BlockKind.Quote => "blockquote",
                BlockKind.Header => "header",
                BlockKind.Footer => "footer",
                BlockKind.Footnote => "aside",
                BlockKind.Code => "pre",
                BlockKind.ListItem => "li",
                _ => "p"
            };
            string content = b.Kind == BlockKind.Code ? Inline.Encode(b.Plain()) :
                b.Literal ? Inline.Encode(b.Text).Replace("\n", "<br>") : markdown?.InlineText.Render(b.Text,true) ?? Inline.Render(b.Text, true);
            if (b.Kind == BlockKind.ListItem && !b.Literal)
            {
                var item = b.Text.TrimStart();
                int marker = item.IndexOf(' ');
                if (marker > 0 && marker <= 10 && item.Length >= marker+4 && item[marker+1] == '[' &&
                    item[marker+2] is 'x' or 'X' or ' ' && item[marker+3] == ']' &&
                    (item.Length == marker+4 || char.IsWhiteSpace(item[marker+4])))
                {
                    content = "<input type=\"checkbox\" disabled"+(item[marker+2] == ' ' ? "" : " checked")+"> "+
                        Inline.Render(item[(marker+4)..].TrimStart(),true);
                }
            }
            html.Append('<').Append(tag).Append('>').Append(content).Append("</").Append(tag).Append('>');
        }
        if (list) html.Append("</ul>");
    }
}
