using System.Text;
using System.Text.Json;

namespace Dnet.Docling;

internal static class DoclingJson
{
    private static JsonElement Required(this JsonElement item, string key) =>
        item.TryGetProperty(key, out var property) ? property : throw new InvalidDataException("Missing Docling JSON property " + key);

    internal static string Write(DoclingDocument doc, bool extensions)
    {
        using var buffer = new MemoryStream();
        WriteTo(doc,buffer,extensions);
        return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
    }

    private static void Checkpoint(Utf8JsonWriter w)
    {
        if (w.BytesCommitted + w.BytesPending > 64 * 1024 * 1024) throw new InvalidOperationException("JSON size limit.");
        if (w.BytesPending >= 64 * 1024) w.Flush();
    }

    internal static void WriteTo(DoclingDocument doc,Stream destination,bool extensions)
    {
        using var w = new Utf8JsonWriter(destination);
        var names = new string[doc.Blocks.Count];
        var children = new Dictionary<int, List<int>>();
        int texts = 0, tables = 0, pictures = 0;
        for (int i = 0; i < doc.Blocks.Count; i++)
        {
            var b = doc.Blocks[i];
            names[i] = b.Kind switch
            {
                BlockKind.Table => "#/tables/" + tables++,
                BlockKind.Picture => "#/pictures/" + pictures++,
                _ => "#/texts/" + texts++
            };
            int parent = b.ParentIndex ?? -1;
            if (!children.TryGetValue(parent, out var list)) children[parent] = list = [];
            list.Add(i);
        }
        w.WriteStartObject();
        w.WriteString("schema_name", "DoclingDocument");
        w.WriteString("version", "1.12.0");
        w.WriteString("name", doc.Name);
        if (extensions)
        {
            w.WriteStartObject("dnet");
            if (doc.MarkdownInput) w.WriteBoolean("markdown_input",true);
            w.WriteStartObject("metadata");
            foreach (var pair in doc.Metadata) w.WriteString(pair.Key, pair.Value);
            w.WriteEndObject();
            if (doc.Structure.Count > 0)
            {
                w.WriteStartArray("structure");
                foreach (var node in doc.Structure)
                {
                    w.WriteStartObject();
                    w.WriteString("role",node.Role);
                    if (node.Parent != null) w.WriteNumber("parent",node.Parent.Index);
                    if (node.Title != null) w.WriteString("title",node.Title);
                    if (node.Language != null) w.WriteString("lang",node.Language);
                    if (node.AlternativeText != null) w.WriteString("alt",node.AlternativeText);
                    w.WriteEndObject();
                }
                w.WriteEndArray();
            }
            if (doc.Bookmarks.Count > 0)
            {
                w.WriteStartArray("bookmarks");
                foreach (var bookmark in doc.Bookmarks)
                {
                    w.WriteStartObject();
                    w.WriteString("title", bookmark.Title);
                    w.WriteNumber("level", bookmark.Level);
                    if (bookmark.PageNumber is int page) w.WriteNumber("page", page);
                    if (bookmark.Left is double left) w.WriteNumber("left", left);
                    if (bookmark.Top is double top) w.WriteNumber("top", top);
                    w.WriteEndObject();
                }
                w.WriteEndArray();
            }
            w.WriteStartArray("images");
            foreach (var image in doc.Images)
            {
                w.WriteStartObject();
                w.WriteString("name", image.Name);
                w.WriteBase64String("data", image.Bytes.Span);
                if (image.JpxAlpha != 0) w.WriteNumber("jpxAlpha",image.JpxAlpha);
                if (image.Interpolate) w.WriteBoolean("interpolate",true);
                if (image.SoftMask != null)
                {
                    w.WriteBase64String("mask", image.SoftMask.Bytes.Span);
                    if (image.SoftMask.Interpolate) w.WriteBoolean("maskInterpolate",true);
                    if (image.MatteRgb is int matte) w.WriteNumber("matteRgb",matte);
                    if (image.InvertMask) w.WriteBoolean("invertMask", true);
                }
                w.WriteEndObject();
                Checkpoint(w);
            }
            w.WriteEndArray();
            w.WriteEndObject();
        }
        Root("body", -1);
        Root("furniture", -2);
        Empty("groups");
        foreach (string key in new[] { "texts", "tables", "pictures" })
        {
            w.WriteStartArray(key);
            string prefix = "#/" + key + "/";
            for (int i = 0; i < names.Length; i++)
            {
                if (!names[i].StartsWith(prefix, StringComparison.Ordinal)) continue;
                var b = doc.Blocks[i];
                w.WriteStartObject();
                w.WriteString("self_ref", names[i]);
                w.WriteStartObject("parent");
                w.WriteString("$ref", b.ParentIndex is int p ? names[p] : "#/body");
                w.WriteEndObject();
                Children(i);
                w.WriteString("content_layer", "body");
                string label = b.Kind switch
                {
                    BlockKind.Table => "table",
                    BlockKind.Picture => "picture",
                    BlockKind.Heading => "section_header",
                    BlockKind.ListItem => "list_item",
                    BlockKind.Code => "code",
                    BlockKind.Formula => "formula",
                    BlockKind.Caption => "caption",
                    BlockKind.Footnote => "footnote",
                    BlockKind.Header => "page_header",
                    BlockKind.Footer => "page_footer",
                    _ => "text"
                };
                w.WriteString("label", label);
                if (extensions)
                {
                    w.WriteStartObject("dnet");
                    if (b.Structure != null) w.WriteNumber("structure",b.Structure.Index);
                    if (b.Source != null) w.WriteString("source", b.Source);
                    if (b.PageNumber != null) w.WriteNumber("page", b.PageNumber.Value);
                    if (b.WordTable is { } fragment)
                    {
                        w.WriteNumber("word_table",fragment.Table);
                        w.WriteNumber("repeated_headers",fragment.RepeatedHeaders);
                    }
                    if (b.ContainingCell is { } cell)
                    {
                        w.WriteStartArray("containing_cell");
                        w.WriteNumberValue(cell.Table);
                        w.WriteNumberValue(cell.Row);
                        w.WriteNumberValue(cell.Column);
                        w.WriteEndArray();
                    }
                    if (b.IsBarChart) w.WriteBoolean("bar_chart",true);
                    if (b.DrawnChart) w.WriteBoolean("drawn_chart",true);
                    if (b.Kind == BlockKind.Quote) w.WriteBoolean("quote", true);
                    if (b.WordSection) w.WriteBoolean("word_section",true);
                    if (b.WordSeparator is string separator) w.WriteString("word_separator",separator);
                    if (b.SheetHeading) w.WriteBoolean("sheet_heading",true);
                    if (b.RawHtml) w.WriteBoolean("raw_html",true);
                    if (b.BlankBefore) w.WriteBoolean("blank_before",true);
                    if (b.Literal) w.WriteBoolean("literal", true);
                    if (b.Paint is { } paint) { w.WritePropertyName("paint"); WritePaint(w, paint); }
                    if (b.Kind == BlockKind.Picture)
                    {
                        w.WriteString("markdown", b.Text);
                        w.WriteString("alt", b.AlternativeText);
                        if (b.ImageIndex != null) w.WriteNumber("image", b.ImageIndex.Value);
                        if (b.ImageTransform is { } transform)
                        {
                            w.WritePropertyName("imageMatrix");
                            WriteMatrix(w,transform);
                        }
                        if (b.ImageClips.Count != 0 && b.Paint is not { Clip: > 0 })
                        {
                            w.WriteStartArray("clips");
                            foreach (var clip in b.ImageClips) WritePath(w, clip);
                            w.WriteEndArray();
                        }
                    }
                    if (b.Kind == BlockKind.Table)
                    {
                        w.WriteString("markdown", b.Text);
                        // Standard Docling grids are rectangular and collapse merged cells.
                        if (b.Rows.Any(row => row.Count != b.Rows[0].Count))
                        {
                            w.WriteStartArray("row_lengths");
                            foreach (var row in b.Rows) w.WriteNumberValue(row.Count);
                            w.WriteEndArray();
                        }
                        if (b.Rows is DocumentTable.SpannedRows merged)
                        {
                            bool started = false;
                            foreach (var ((row,col),anchor) in merged.Map)
                            {
                                if (row == anchor.Row && col == anchor.Column || col >= b.Rows[row].Count ||
                                    b.Rows[row][col].Length == 0) continue;
                                if (!started) w.WriteStartArray("covered_cells");
                                started = true;
                                w.WriteStartArray();
                                w.WriteNumberValue(row);
                                w.WriteNumberValue(col);
                                w.WriteStringValue(b.Rows[row][col]);
                                w.WriteEndArray();
                            }
                            if (started) w.WriteEndArray();
                        }
                    }
                    if (b.Words.Count > 0)
                    {
                        WriteWords(w, "words", b.Words);
                    }
                    w.WriteEndObject();
                }
                w.WriteStartArray("prov");
                if (b.Provenance.Count > 0)
                    foreach (var range in b.Provenance) WriteRange(range.PageNumber, range.Box, range.Start, range.End);
                else if (b.PageNumber is int page && b.Box is { } bounds) WriteRange(page, bounds, 0, b.Text.Length);
                void WriteRange(int number, DocumentBox box, int start, int end)
                {
                    w.WriteStartObject();
                    w.WriteNumber("page_no", number);
                    w.WriteStartObject("bbox");
                    w.WriteNumber("l", box.Left); w.WriteNumber("t", box.Top);
                    w.WriteNumber("r", box.Right); w.WriteNumber("b", box.Bottom);
                    w.WriteString("coord_origin", "TOPLEFT");
                    w.WriteEndObject();
                    w.WriteStartArray("charspan"); w.WriteNumberValue(start); w.WriteNumberValue(end); w.WriteEndArray();
                    w.WriteEndObject();
                }
                w.WriteEndArray();
                if (key == "texts")
                {
                    w.WriteString("text", b.Text); w.WriteString("orig", b.Text);
                    if (b.Kind == BlockKind.Heading) w.WriteNumber("level", b.HeadingLevel);
                    if (b.Kind == BlockKind.ListItem) { w.WriteBoolean("enumerated", false); w.WriteString("marker", ""); }
                }
                else
                {
                    Empty("captions"); Empty("references"); Empty("footnotes");
                    if (key == "tables") WriteTable(w, b);
                    else Empty("annotations");
                }
                w.WriteEndObject();
                Checkpoint(w);
            }
            w.WriteEndArray();
        }
        w.WriteStartObject("pages");
        foreach (var page in doc.Pages)
        {
            w.WriteStartObject(page.Number.ToString(System.Globalization.CultureInfo.InvariantCulture));
            w.WriteNumber("page_no", page.Number); w.WriteStartObject("size");
            w.WriteNumber("width", page.Width); w.WriteNumber("height", page.Height);
            w.WriteEndObject();
            if (extensions && page.Rotation != 0) w.WriteNumber("dnet_rotation", page.Rotation);
            if (extensions && page.Groups.Count != 0)
            {
                w.WriteStartArray("dnet_groups");
                foreach (var group in page.Groups)
                {
                    w.WriteStartArray(); WritePaint(w, group.Paint); w.WriteNumberValue(group.EndOrder);
                    w.WriteBooleanValue(group.Isolated);
                    if (group.Knockout || group.MaskMode != null) w.WriteBooleanValue(group.Knockout);
                    if (group.MaskMode != null)
                    {
                        w.WriteStringValue(group.MaskMode);
                        w.WriteNumberValue(group.BackdropRgb);
                        if (!group.MaskTransfer.IsEmpty) w.WriteBase64StringValue(group.MaskTransfer.Span);
                    }
                    w.WriteEndArray();
                }
                w.WriteEndArray();
            }
            if (extensions && page.MaskWords.Count > 0) WriteWords(w, "dnet_mask_words", page.MaskWords);
            if (extensions && page.ArtifactWords.Count > 0) WriteWords(w, "dnet_artifact_words", page.ArtifactWords);
            if (extensions && page.MaskPictures.Count > 0) WritePlacements("dnet_mask_pictures",page.MaskPictures);
            if (extensions && page.ArtifactPictures.Count > 0) WritePlacements("dnet_artifact_pictures",page.ArtifactPictures);

            void WritePlacements(string name,IReadOnlyList<DocumentBlock> placements)
            {
                w.WriteStartArray(name);
                foreach (var picture in placements)
                {
                    if (picture is not { ImageIndex: int index, Box: { } box, Paint: { } ink }) continue;
                    w.WriteStartArray();
                    w.WriteNumberValue(index); WritePaint(w, ink);
                    w.WriteNumberValue(box.Left); w.WriteNumberValue(box.Top);
                    w.WriteNumberValue(box.Right); w.WriteNumberValue(box.Bottom);
                    if (picture.ImageTransform is { } transform) WriteMatrix(w,transform);
                    w.WriteEndArray();
                }
                w.WriteEndArray();
            }
            if (extensions && page.Clips.Count > 0)
            {
                w.WriteStartArray("dnet_clips");
                foreach (var clip in page.Clips)
                {
                    w.WriteStartArray(); w.WriteNumberValue(clip.Parent);
                    WritePath(w, clip.Path); w.WriteEndArray();
                }
                w.WriteEndArray();
            }
            if (extensions && page.Shapes.Count > 0)
            {
                w.WriteStartArray("dnet_shapes");
                foreach (var s in page.Shapes)
                {
                    w.WriteStartArray();
                    w.WriteNumberValue(s.X1); w.WriteNumberValue(s.Y1); w.WriteNumberValue(s.X2); w.WriteNumberValue(s.Y2);
                    w.WriteNumberValue(s.Rgb); w.WriteNumberValue(s.StrokeWidth); w.WriteBooleanValue(s.Filled);
                    if (s.Path != null) WritePath(w, s.Path);
                    if (s.Paint is { } ink)
                    {
                        if (s.Path == null) w.WriteNullValue();
                        WritePaint(w, ink);
                        s.Gradient?.Write(w);
                        if (s.Stroke is { } pen)
                        {
                            if (s.Gradient == null) w.WriteNullValue();
                            w.WriteStartArray();
                            w.WriteNumberValue(pen.Cap); w.WriteNumberValue(pen.Join); w.WriteNumberValue(pen.MiterLimit);
                            w.WriteNumberValue(pen.A); w.WriteNumberValue(pen.B); w.WriteNumberValue(pen.C); w.WriteNumberValue(pen.D);
                            w.WriteBooleanValue(pen.StartsContour); w.WriteBooleanValue(pen.ClosesContour);
                            w.WriteEndArray();
                        }
                    }
                    w.WriteEndArray();
                    Checkpoint(w);
                }
                w.WriteEndArray();
            }
            w.WriteEndObject();
        }
        w.WriteEndObject(); w.WriteEndObject(); Checkpoint(w); w.Flush();

        void Empty(string name) { w.WriteStartArray(name); w.WriteEndArray(); }
        void Root(string name, int index)
        {
            w.WriteStartObject(name); w.WriteString("self_ref", "#/" + name);
            w.WriteString("content_layer", name); w.WriteString("name", "_root_"); w.WriteString("label", "unspecified");
            Children(index); w.WriteEndObject();
        }
        void Children(int index)
        {
            w.WriteStartArray("children");
            if (children.TryGetValue(index, out var list))
                foreach (var child in list) { w.WriteStartObject(); w.WriteString("$ref", names[child]); w.WriteEndObject(); Checkpoint(w); }
            w.WriteEndArray();
        }
    }

    private static void WriteTable(Utf8JsonWriter w, DocumentBlock block)
    {
        w.WriteStartObject("data");
        w.WriteNumber("num_rows", block.Rows.Count);
        int columns = block.Rows.Max(r => r.Count);
        w.WriteNumber("num_cols", columns);
        w.WriteString("orientation", "rot_0");
        w.WriteStartArray("table_cells");
        for (int r = 0; r < block.Rows.Count; r++)
            for (int c = 0; c < columns; c++) Cell(r, c, false);
        w.WriteEndArray();
        // docling.rs consumes the rectangular grid, while other readers use table_cells.
        w.WriteStartArray("grid");
        for (int r = 0; r < block.Rows.Count; r++)
        {
            w.WriteStartArray();
            for (int c = 0; c < columns; c++) Cell(r, c, true);
            w.WriteEndArray();
        }
        w.WriteEndArray(); w.WriteEndObject();

        void Cell(int r, int c, bool grid)
        {
            var span = block.CellSpan(r,c);
            if (!grid && (span.Row != r || span.Column != c)) return;
            (r,c) = (span.Row,span.Column);
            Checkpoint(w);
            w.WriteStartObject();
            w.WriteNumber("start_row_offset_idx", r); w.WriteNumber("end_row_offset_idx", r + span.Height);
            w.WriteNumber("start_col_offset_idx", c); w.WriteNumber("end_col_offset_idx", c + span.Width);
            w.WriteNumber("row_span", span.Height); w.WriteNumber("col_span", span.Width);
            w.WriteString("text", c < block.Rows[r].Count ? block.Rows[r][c] : "");
            w.WriteBoolean("column_header", r == 0);
            w.WriteBoolean("row_header", false); w.WriteBoolean("row_section", false); w.WriteBoolean("fillable", false);
            w.WriteEndObject();
        }
    }

    internal static DoclingDocument Read(byte[] bytes)
    {
        try
        {
            using var json = JsonDocument.Parse(bytes);
            var root = json.RootElement;
            if (root.Required("schema_name").GetString() != "DoclingDocument") throw new InvalidDataException("Expected Docling JSON.");
            var items = new Dictionary<string, JsonElement>();
            foreach (string name in new[] { "groups", "texts", "pictures", "tables" })
            {
                if (!root.TryGetProperty(name, out var array)) continue;
                int index = 0;
                foreach (var item in array.EnumerateArray()) items["#/" + name + "/" + index++] = item;
            }
            var blocks = new List<DocumentBlock>();
            var pages = new List<DocumentPage>();
            var bookmarks = new List<DocumentBookmark>();
            var structure = new List<DocumentStructureNode>();
            var images = new List<DocumentImage>();
            var metadata = new Dictionary<string, string>();
            if (root.TryGetProperty("dnet", out var extra))
            {
                foreach (var pair in extra.Required("metadata").EnumerateObject())
                    metadata[pair.Name] = pair.Value.GetString() ?? "";
                if (extra.TryGetProperty("structure", out var tree))
                {
                    var depths = new List<int>();
                    foreach (var entry in tree.EnumerateArray())
                    {
                        int parent = entry.TryGetProperty("parent",out var p) ? p.GetInt32() : -1;
                        string? role = entry.Required("role").GetString();
                        if (parent < -1 || parent >= structure.Count || structure.Count >= 100000 ||
                            role is not { Length: > 0 and <= 256 }) throw new InvalidDataException("Invalid structure node.");
                        int depth = parent < 0 ? 1 : depths[parent]+1;
                        if (depth > 64) throw new InvalidDataException("Structure too deep.");
                        depths.Add(depth);
                        string? Label(string key) => entry.TryGetProperty(key,out var value) ? value.GetString() : null;
                        structure.Add(new(structure.Count,parent < 0 ? null : structure[parent],role,
                            Label("title"),Label("lang"),Label("alt")));
                    }
                }
                if (extra.TryGetProperty("bookmarks", out var outline))
                {
                    foreach (var item in outline.EnumerateArray())
                    {
                        int level = item.Required("level").GetInt32();
                        int? page = item.TryGetProperty("page", out var number) ? number.GetInt32() : null;
                        if (level < 1 || page < 1 || bookmarks.Count >= 100000)
                            throw new InvalidDataException("Invalid document outline.");
                        bookmarks.Add(new(item.Required("title").GetString() ?? "", level, page,
                            Offset(item, "left"), Offset(item, "top")));
                    }
                }
                foreach (var picture in extra.Required("images").EnumerateArray())
                {
                    var image = Media.Create(picture.Required("name").GetString() ?? "picture", picture.Required("data").GetBytesFromBase64())
                        ?? throw new InvalidDataException("Invalid image.");
                    if (picture.TryGetProperty("jpxAlpha",out var alpha))
                    {
                        image.JpxAlpha = alpha.GetInt32();
                        if (image.JpxAlpha is not (1 or 2)) throw new InvalidDataException("Invalid JPEG 2000 alpha.");
                    }
                    image.Interpolate = picture.TryGetProperty("interpolate",out var smooth) && smooth.GetBoolean();
                    if (picture.TryGetProperty("mask", out var mask))
                    {
                        image.SoftMask = Media.Create("mask.png", mask.GetBytesFromBase64()) ?? throw new InvalidDataException("Invalid opacity mask.");
                        image.SoftMask.Interpolate = picture.TryGetProperty("maskInterpolate",out var fade) && fade.GetBoolean();
                        if (picture.TryGetProperty("matteRgb",out var matte))
                        {
                            int rgb = matte.GetInt32();
                            if (rgb is < 0 or > 0xffffff) throw new InvalidDataException("Invalid matte color.");
                            image.MatteRgb = rgb;
                        }
                        image.InvertMask = picture.TryGetProperty("invertMask", out var invert) && invert.GetBoolean();
                    }
                    images.Add(image);
                }
            }
            int cellBudget = 500000, edgeBudget = 500000;
            var clipsByPage = new Dictionary<int, IReadOnlyList<DocumentClip>>();
            if (root.TryGetProperty("pages", out var sizes))
                foreach (var entry in sizes.EnumerateObject())
                {
                    var size = entry.Value.Required("size");
                    var page = new DocumentPage(entry.Value.Required("page_no").GetInt32(), Number(size, "width"), Number(size, "height"));
                    if (entry.Value.TryGetProperty("dnet_rotation", out var angle) && angle.GetInt32() is 90 or 180 or 270)
                        page = page with { Rotation = angle.GetInt32() };
                    if (entry.Value.TryGetProperty("dnet_groups", out var groupArray))
                    {
                        var groups = new List<DocumentTransparencyGroup>();
                        var ends = new Stack<int>();
                        int previous = 0;
                        foreach (var g in groupArray.EnumerateArray())
                        {
                            var start = ReadPaint(g[0]);
                            int end = g[1].GetInt32();
                            while (ends.Count > 0 && start.Order > ends.Peek()) ends.Pop();
                            if (start.Order <= previous || end <= start.Order || ends.Count > 0 && end >= ends.Peek() ||
                                ends.Count >= 16 || groups.Count >= 10000) throw new InvalidDataException("Invalid group order.");
                            previous = start.Order;
                            ends.Push(end);
                            var mode = g.GetArrayLength() > 4 ? g[4].GetString() : null;
                            int rgb = g.GetArrayLength() > 5 ? g[5].GetInt32() : 0;
                            if (mode is not (null or "Alpha" or "Luminosity") || rgb is < 0 or > 0xffffff)
                                throw new InvalidDataException("Invalid soft mask.");
                            ReadOnlyMemory<byte> transfer = default;
                            if (g.GetArrayLength() > 6)
                            {
                                if (mode == null || g[6].GetString()?.Length != 344 || !g[6].TryGetBytesFromBase64(out var samples)
                                    || samples.Length != 256) throw new InvalidDataException("Invalid mask transfer table.");
                                transfer = samples;
                            }
                            groups.Add(new(start, end, g[2].GetBoolean())
                            { Knockout = g.GetArrayLength() > 3 && g[3].GetBoolean(), MaskMode = mode, BackdropRgb = rgb, MaskTransfer = transfer });
                        }
                        page = page with { Groups = groups.AsReadOnly() };
                    }
                    if (entry.Value.TryGetProperty("dnet_mask_words", out var maskWords))
                        page = page with { MaskWords = ReadWords(maskWords) };
                    if (entry.Value.TryGetProperty("dnet_artifact_words", out var artifactWords))
                        page = page with { ArtifactWords = ReadWords(artifactWords) };
                    if (entry.Value.TryGetProperty("dnet_mask_pictures", out var maskPictures))
                        page = page with { MaskPictures = ReadPlacements(maskPictures) };
                    if (entry.Value.TryGetProperty("dnet_artifact_pictures", out var artifactPictures))
                        page = page with { ArtifactPictures = ReadPlacements(artifactPictures) };

                    IReadOnlyList<DocumentBlock> ReadPlacements(JsonElement items)
                    {
                        var placements = new List<DocumentBlock>();
                        foreach (var p in items.EnumerateArray())
                        {
                            int index = p[0].GetInt32();
                            if (index < 0 || index >= images.Count) throw new InvalidDataException("Missing page image.");
                            placements.Add(Media.Block(images[index], index, "", page.Number) with
                            {
                                Box = new(p[2].GetDouble(), p[3].GetDouble(), p[4].GetDouble(), p[5].GetDouble()), Paint = ReadPaint(p[1]),
                                ImageTransform = p.GetArrayLength() > 6 ? ReadMatrix(p[6]) : null
                            });
                        }
                        return placements.AsReadOnly();
                    }
                    if (entry.Value.TryGetProperty("dnet_clips", out var clipArray))
                    {
                        var clips = new List<DocumentClip>();
                        foreach (var pair in clipArray.EnumerateArray())
                        {
                            int parent = pair[0].GetInt32();
                            if (parent < 0 || parent > clips.Count || clips.Count >= 50000) throw new InvalidDataException("Invalid clip parent.");
                            clips.Add(new(ReadPath(pair[1], ref edgeBudget), parent));
                        }
                        page = page with { Clips = clips.AsReadOnly() };
                        clipsByPage[page.Number] = page.Clips;
                    }
                    if (entry.Value.TryGetProperty("dnet_shapes", out var paths))
                    {
                        var shapes = new List<DocumentShape>();
                        foreach (var s in paths.EnumerateArray())
                            shapes.Add(new(s[0].GetDouble(), s[1].GetDouble(), s[2].GetDouble(), s[3].GetDouble(),
                                s[4].GetInt32(), s[5].GetDouble(), s[6].GetBoolean())
                                { Path = s.GetArrayLength() > 7 && s[7].ValueKind != JsonValueKind.Null ? ReadPath(s[7], ref edgeBudget) : null,
                                  Paint = s.GetArrayLength() > 8 ? ReadPaint(s[8]) : null,
                                  Gradient = s.GetArrayLength() > 9 && s[9].ValueKind != JsonValueKind.Null ? PdfGradient.Read(s[9],ref edgeBudget) : null,
                                  Stroke = s.GetArrayLength() > 10 ? ReadStroke(s[10]) : null });
                        page = page with { Shapes = shapes.AsReadOnly() };
                    }
                    pages.Add(page);
                }
            var heights = new Dictionary<int, double>();
            foreach (var physical in pages) heights[physical.Number] = physical.Height;
            Visit(root.Required("body"), 0);
            if (root.TryGetProperty("furniture", out var furniture)) Visit(furniture, 0);
            return new DoclingDocument(blocks, pages, images, metadata, bookmarks)
            { Structure = structure.AsReadOnly(),
              MarkdownInput = extra.ValueKind == JsonValueKind.Object && extra.TryGetProperty("markdown_input",out var mdInput) && mdInput.GetBoolean(),
              Name = root.TryGetProperty("name", out var nameValue) ? nameValue.GetString() ?? "" : "" };

            void Visit(JsonElement node, int depth)
            {
                if (depth > 64) throw new InvalidDataException("JSON hierarchy too deep.");
                if (!node.TryGetProperty("children", out var children)) return;
                foreach (var child in children.EnumerateArray())
                {
                    // Python model_dump_json uses the field name. The interchange
                    // serializer and docling.rs use its JSON alias.
                    var id = (child.TryGetProperty("$ref",out var alias) ? alias : child.Required("cref")).GetString();
                    if (id == null || !items.Remove(id, out var item)) throw new InvalidDataException("Invalid document reference.");
                    if (!id.StartsWith("#/groups/", StringComparison.Ordinal))
                    {
                        var block = ReadBlock(item, ref cellBudget);
                        if (item.TryGetProperty("dnet", out var details))
                        {
                            if (block.Kind == BlockKind.Table && details.TryGetProperty("word_table",out var ordinal))
                            {
                                int table = ordinal.GetInt32(), repeat = details.Required("repeated_headers").GetInt32();
                                if (table is < 0 or >= 250000 || repeat < 0 || repeat >= block.Rows.Count)
                                    throw new InvalidDataException("Invalid Word table fragment.");
                                block = block with { WordTable = (table,repeat) };
                            }
                            if (block.Kind == BlockKind.Table && details.TryGetProperty("containing_cell",out var location))
                            {
                                if (location.GetArrayLength() != 3 || location.EnumerateArray().Any(v => v.GetInt32() is < 0 or >= 250000))
                                    throw new InvalidDataException("Invalid containing cell.");
                                block = block with { ContainingCell = (location[0].GetInt32(),location[1].GetInt32(),location[2].GetInt32()) };
                            }
                            if (block.Kind == BlockKind.Table && details.TryGetProperty("bar_chart",out var chart) && chart.GetBoolean())
                                block = block with { IsBarChart = true };
                            if (block.Kind == BlockKind.Table && details.TryGetProperty("drawn_chart",out var drawn) && drawn.GetBoolean())
                                block = block with { DrawnChart = true };
                            if (details.TryGetProperty("structure",out var element))
                            {
                                int index = element.GetInt32();
                                if ((uint)index >= structure.Count) throw new InvalidDataException("Missing structure node.");
                                block = block with { Structure = structure[index] };
                            }
                            if (details.TryGetProperty("source", out var source)) block = block with { Source = source.GetString() };
                            if (details.TryGetProperty("page", out var number)) block = block with { PageNumber = number.GetInt32() };
                            if (details.TryGetProperty("paint", out var paint)) block = block with { Paint = ReadPaint(paint) };
                            if (details.TryGetProperty("quote", out var quote) && quote.GetBoolean()) block = block with { Kind = BlockKind.Quote };
                            if (details.TryGetProperty("word_section",out var section) && section.GetBoolean()) block = block with { WordSection = true };
                            if (block.Kind == BlockKind.Paragraph && details.TryGetProperty("word_separator",out var gap) &&
                                gap.GetString() is string separator && separator.AsSpan().IndexOfAnyExcept(' ','\t','\n') < 0)
                                block = block with { WordSeparator = separator };
                            if (details.TryGetProperty("sheet_heading",out var sheet) && sheet.GetBoolean()) block = block with { SheetHeading = true };
                            if (details.TryGetProperty("raw_html",out var rawHtml) && rawHtml.GetBoolean()) block = block with { RawHtml = true };
                            if (details.TryGetProperty("blank_before",out var blank) && blank.GetBoolean()) block = block with { BlankBefore = true };
                            if (details.TryGetProperty("literal", out var literal) && literal.GetBoolean()) block = block with { Literal = true };
                            if (details.TryGetProperty("markdown", out var md)) block = block with { Text = md.GetString() ?? "" };
                            if (details.TryGetProperty("alt", out var alt)) block = block with { AlternativeText = alt.GetString() ?? "" };
                            if (details.TryGetProperty("image", out var image))
                            {
                                int index = image.GetInt32();
                                if (index < 0 || index >= images.Count) throw new InvalidDataException("Missing image.");
                                block = block with { ImageIndex = index };
                                if (details.TryGetProperty("imageMatrix",out var matrix))
                                    block = block with { ImageTransform = ReadMatrix(matrix) };
                                if (block.Paint is { Clip: > 0 } ink)
                                {
                                    if (!clipsByPage.TryGetValue(block.PageNumber ?? 0, out var regions) || ink.Clip > regions.Count)
                                        throw new InvalidDataException("Missing image clip.");
                                    var chain = new List<DocumentPath>();
                                    for (int clipId = ink.Clip; clipId > 0; clipId = regions[clipId-1].Parent)
                                    {
                                        if (chain.Count >= 32) throw new InvalidDataException("Clip depth limit.");
                                        chain.Add(regions[clipId-1].Path);
                                    }
                                    chain.Reverse();
                                    block = block with { ImageClips = chain.AsReadOnly() };
                                }
                            }
                            if (details.TryGetProperty("clips", out var clips))
                            {
                                if (clips.GetArrayLength() > 32) throw new InvalidDataException("Too many clipping paths.");
                                var paths = new List<DocumentPath>();
                                foreach (var clip in clips.EnumerateArray()) paths.Add(ReadPath(clip, ref edgeBudget));
                                block = block with { ImageClips = paths.AsReadOnly() };
                            }
                            if (details.TryGetProperty("words", out var words))
                            {
                                block = block with { Words = ReadWords(words) };
                            }
                        }
                        if (item.TryGetProperty("prov", out var prov) && prov.GetArrayLength() > 0)
                        {
                            var ranges = new List<DocumentProvenance>();
                            foreach (var part in prov.EnumerateArray())
                            {
                                var box = part.Required("bbox");
                                int page = part.Required("page_no").GetInt32();
                                double top = Number(box, "t"), bottom = Number(box, "b");
                                if (box.TryGetProperty("coord_origin", out var origin) && origin.GetString() == "BOTTOMLEFT")
                                {
                                    double height = heights.GetValueOrDefault(page);
                                    top = height - top; bottom = height - bottom;
                                }
                                int start = 0, end = block.Text.Length;
                                if (part.TryGetProperty("charspan", out var span))
                                {
                                    start = span[0].GetInt32();
                                    end = span[1].GetInt32();
                                    if (start < 0 || end < start) throw new InvalidDataException("Invalid source range.");
                                }
                                ranges.Add(new(page, new(Number(box, "l"), top, Number(box, "r"), bottom), start, end));
                            }
                            block = block with { PageNumber = ranges[0].PageNumber, Box = ranges[0].Box, Provenance = ranges.AsReadOnly() };
                        }
                        blocks.Add(block);
                    }
                    Visit(item, depth + 1);
                }
            }
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or IndexOutOfRangeException)
        {
            throw new InvalidDataException("Malformed Docling JSON.", ex);
        }
    }

    private static void WriteMatrix(Utf8JsonWriter w, (double A,double B,double C,double D,double E,double F) m)
    {
        w.WriteStartArray();
        w.WriteNumberValue(m.A); w.WriteNumberValue(m.B); w.WriteNumberValue(m.C);
        w.WriteNumberValue(m.D); w.WriteNumberValue(m.E); w.WriteNumberValue(m.F);
        w.WriteEndArray();
    }

    private static (double,double,double,double,double,double) ReadMatrix(JsonElement m)
    {
        if (m.GetArrayLength() != 6) throw new InvalidDataException("Invalid image matrix.");
        var result = (m[0].GetDouble(),m[1].GetDouble(),m[2].GetDouble(),m[3].GetDouble(),m[4].GetDouble(),m[5].GetDouble());
        var (a,b,c,d,e,f) = result;
        if (!double.IsFinite(a+b+c+d+e+f)) throw new InvalidDataException("Nonfinite image matrix.");
        return result;
    }

    private static void WriteWords(Utf8JsonWriter w, string name, IReadOnlyList<DocumentWord> words)
    {
        w.WriteStartArray(name);
        foreach (var word in words)
        {
            w.WriteStartArray();
            w.WriteStringValue(word.Text);
            w.WriteNumberValue(word.Box.Left); w.WriteNumberValue(word.Box.Top);
            w.WriteNumberValue(word.Box.Right); w.WriteNumberValue(word.Box.Bottom);
            if (word.Style is { } style)
            {
                w.WriteStringValue(style.Font); w.WriteNumberValue(style.Size); w.WriteNumberValue(style.Rgb);
            }
            if (word.Paint is { } ink)
            {
                if (word.Style == null) { w.WriteNullValue(); w.WriteNullValue(); w.WriteNullValue(); }
                WritePaint(w, ink);
                if (word.RenderingMode != 0 || word.TextTransform != null || word.VerticalCells.Count != 0)
                {
                    w.WriteNumberValue(word.RenderingMode);
                    if (word.Stroke is { } stroke)
                    {
                        w.WriteNumberValue(stroke.Rgb);
                        w.WriteNumberValue(stroke.Width);
                        w.WriteNumberValue(stroke.Opacity);
                    }
                    if (word.VerticalCells.Count > 0)
                    {
                        w.WriteStartObject();
                        w.WriteStartArray("vertical");
                        foreach (var cell in word.VerticalCells)
                        {
                            var m = cell.Transform;
                            w.WriteStartArray();
                            w.WriteStringValue(cell.Text);
                            w.WriteNumberValue(m.A); w.WriteNumberValue(m.B);
                            w.WriteNumberValue(m.C); w.WriteNumberValue(m.D);
                            w.WriteNumberValue(m.E); w.WriteNumberValue(m.F);
                            w.WriteEndArray();
                        }
                        w.WriteEndArray();
                        w.WriteEndObject();
                    }
                    else if (word.TextTransform is { } matrix)
                    {
                        w.WriteStartArray();
                        w.WriteNumberValue(matrix.A); w.WriteNumberValue(matrix.B);
                        w.WriteNumberValue(matrix.C); w.WriteNumberValue(matrix.D);
                        w.WriteNumberValue(matrix.E); w.WriteNumberValue(matrix.F);
                        w.WriteEndArray();
                    }
                }
            }
            w.WriteEndArray();
            Checkpoint(w);
        }
        w.WriteEndArray();
    }

    private static IReadOnlyList<DocumentWord> ReadWords(JsonElement words)
    {
        var positions = new List<DocumentWord>();
        foreach (var word in words.EnumerateArray())
        {
            int mode = word.GetArrayLength() > 9 ? word[9].GetInt32() : 0;
            if (mode is < 0 or > 7) throw new InvalidDataException("Invalid text rendering mode.");
            (int Rgb, double Width, double Opacity)? stroke = null;
            if (word.GetArrayLength() >= 13)
            {
                stroke = (word[10].GetInt32(),word[11].GetDouble(),word[12].GetDouble());
                if (stroke.Value is { Rgb: < 0 or > 0xffffff } or { Width: < 0 } or { Opacity: < 0 or > 1 })
                    throw new InvalidDataException("Invalid text stroke.");
            }
            DocumentTextTransform? placement = null;
            IReadOnlyList<DocumentTextCell> cells = [];
            int extra = stroke.HasValue ? 13 : 10;
            if (word.GetArrayLength() > extra && word[extra].ValueKind == JsonValueKind.Array)
            {
                var m = word[extra];
                if (m.GetArrayLength() != 6) throw new InvalidDataException("Invalid word matrix.");
                for (int i = 0; i < 6; i++)
                    if (!double.IsFinite(m[i].GetDouble())) throw new InvalidDataException("Non-finite word matrix.");
                placement = new(m[0].GetDouble(),m[1].GetDouble(),m[2].GetDouble(),m[3].GetDouble(),m[4].GetDouble(),m[5].GetDouble());
            }
            if (word.GetArrayLength() > extra && word[extra].ValueKind == JsonValueKind.Object &&
                word[extra].TryGetProperty("vertical",out var array))
            {
                if (array.GetArrayLength() > 65536) throw new InvalidDataException("Too many vertical cells.");
                var list = new List<DocumentTextCell>();
                foreach (var m in array.EnumerateArray())
                {
                    if (m.GetArrayLength() != 7 || m[0].GetString() is not { Length: > 0 and <= 64 } code)
                        throw new InvalidDataException("Invalid vertical cell.");
                    for (int i = 1; i <= 6; i++)
                        if (!double.IsFinite(m[i].GetDouble())) throw new InvalidDataException("Invalid vertical matrix.");
                    list.Add(new(code,new(m[1].GetDouble(),m[2].GetDouble(),m[3].GetDouble(),
                        m[4].GetDouble(),m[5].GetDouble(),m[6].GetDouble())));
                }
                cells = list.AsReadOnly();
            }
            positions.Add(new(word[0].GetString() ?? "", new(word[1].GetDouble(), word[2].GetDouble(), word[3].GetDouble(), word[4].GetDouble()))
            { Style = word.GetArrayLength() >= 8 && word[5].ValueKind != JsonValueKind.Null ? new(word[5].GetString() ?? "", word[6].GetDouble(), word[7].GetInt32()) : null,
              Paint = word.GetArrayLength() >= 9 ? ReadPaint(word[8]) : null, RenderingMode = mode, Stroke = stroke, TextTransform = placement, VerticalCells = cells });
        }
        return positions.AsReadOnly();
    }

    private static DocumentStroke ReadStroke(JsonElement s)
    {
        if (s.GetArrayLength() != 9 || s[0].GetInt32() is < 0 or > 2 || s[1].GetInt32() is < 0 or > 2 ||
            s[2].GetDouble() < 1) throw new InvalidDataException("Invalid PDF stroke.");
        for (int i = 2; i <= 6; i++)
            if (!double.IsFinite(s[i].GetDouble())) throw new InvalidDataException("Non-finite PDF stroke.");
        return new(s[0].GetInt32(),s[1].GetInt32(),s[2].GetDouble(),s[3].GetDouble(),s[4].GetDouble(),
            s[5].GetDouble(),s[6].GetDouble(),s[7].GetBoolean(),s[8].GetBoolean());
    }

    private static void WritePaint(Utf8JsonWriter w, DocumentPaint paint)
    {
        w.WriteStartArray();
        w.WriteNumberValue(paint.Order); w.WriteNumberValue(paint.Opacity);
        w.WriteStringValue(paint.BlendMode); w.WriteNumberValue(paint.Clip);
        if (paint.SoftMask != 0 || paint.AlphaIsShape) w.WriteNumberValue(paint.SoftMask);
        if (paint.AlphaIsShape) w.WriteBooleanValue(true);
        w.WriteEndArray();
    }

    private static DocumentPaint ReadPaint(JsonElement value)
    {
        var paint = new DocumentPaint(value[0].GetInt32(), value[1].GetDouble(), value[2].GetString() ?? "Normal", value[3].GetInt32());
        if (value.GetArrayLength() > 4) paint = paint with { SoftMask = value[4].GetInt32() };
        if (value.GetArrayLength() > 5) paint = paint with { AlphaIsShape = value[5].GetBoolean() };
        if (paint.Order < 0 || paint.Clip < 0 || paint.Opacity is < 0 or > 1 || paint.BlendMode.Length > 32 ||
            paint.SoftMask < 0 || paint.SoftMask != 0 && paint.SoftMask >= paint.Order)
            throw new InvalidDataException("Invalid paint state.");
        return paint;
    }

    internal static void WritePath(Utf8JsonWriter w, DocumentPath path)
    {
        w.WriteStartObject();
        w.WriteBoolean("even_odd", path.EvenOdd);
        w.WriteStartArray("edges");
        foreach (var (x1,y1,x2,y2) in path.Segments)
        {
            w.WriteStartArray();
            w.WriteNumberValue(x1); w.WriteNumberValue(y1);
            w.WriteNumberValue(x2); w.WriteNumberValue(y2);
            w.WriteEndArray();
            Checkpoint(w);
        }
        w.WriteEndArray();
        w.WriteEndObject();
    }

    internal static DocumentPath ReadPath(JsonElement item, ref int remaining)
    {
        var edges = item.Required("edges");
        if (edges.GetArrayLength() > 50000 || (remaining -= edges.GetArrayLength()) < 0)
            throw new InvalidDataException("Too many path edges.");
        var list = new List<(double,double,double,double)>();
        foreach (var e in edges.EnumerateArray())
        {
            var edge = (e[0].GetDouble(), e[1].GetDouble(), e[2].GetDouble(), e[3].GetDouble());
            if (!double.IsFinite(edge.Item1 + edge.Item2 + edge.Item3 + edge.Item4)) throw new InvalidDataException("Invalid path.");
            list.Add(edge);
        }
        return new DocumentPath(list.AsReadOnly(), item.Required("even_odd").GetBoolean());
    }

    private static double Number(JsonElement item, string key) =>
        Offset(item, key) ?? throw new InvalidDataException("Missing coordinate.");

    private static double? Offset(JsonElement item, string key)
    {
        if (!item.TryGetProperty(key, out var value)) return null;
        double n = value.GetDouble();
        return double.IsFinite(n) ? n : throw new InvalidDataException("Invalid bookmark coordinate.");
    }

    private static DocumentBlock ReadBlock(JsonElement item, ref int cellBudget)
    {
        string? label = item.Required("label").GetString();
        if (label == "table")
        {
            var data = item.Required("data");
            int nr = data.Required("num_rows").GetInt32(), nc = data.Required("num_cols").GetInt32();
            if (nr < 1 || nc < 1 || (long)nr * nc > 250000 || (cellBudget -= nr * nc) < 0) throw new InvalidDataException("Table dimensions.");
            var rows = new List<IReadOnlyList<string>>();
            var cells = new string[nr][];
            var spans = new List<(int,int,int,int)>();
            for (int i = 0; i < nr; i++) { cells[i] = new string[nc]; Array.Fill(cells[i], ""); rows.Add(cells[i]); }
            if (data.TryGetProperty("table_cells", out var entries))
                foreach (var cell in entries.EnumerateArray())
                {
                    int r = cell.Required("start_row_offset_idx").GetInt32(), c = cell.Required("start_col_offset_idx").GetInt32();
                    int h = cell.TryGetProperty("row_span",out var rs) ? rs.GetInt32() : 1;
                    int w = cell.TryGetProperty("col_span",out var cs) ? cs.GetInt32() : 1;
                    if (r < 0 || c < 0 || h <= 0 || w <= 0 || h > nr-r || w > nc-c)
                        throw new InvalidDataException("Invalid cell bounds.");
                    if (h != 1 || w != 1) spans.Add((r,c,h,w));
                    cells[r][c] = cell.Required("text").GetString() ?? "";
                }
            else
            {
                var grid = data.Required("grid");
                for (int i = 0; i < nr; i++)
                {
                    var row = grid[i];
                    for (int j = 0; j < nc; j++) cells[i][j] = row[j].Required("text").GetString() ?? "";
                }
            }
            if (item.TryGetProperty("dnet",out var extra))
            {
                if (extra.TryGetProperty("covered_cells",out var covered))
                {
                    var merged = new DocumentTable.SpannedRows(rows,nc,spans);
                    if (covered.GetArrayLength() > merged.Map.Count) throw new InvalidDataException("Too many covered cells.");
                    foreach (var cell in covered.EnumerateArray())
                    {
                        if (cell.GetArrayLength() != 3) throw new InvalidDataException("Invalid covered cell.");
                        int r = cell[0].GetInt32(), c = cell[1].GetInt32();
                        if (!merged.Map.Remove((r,c),out var anchor) || (r,c) == (anchor.Row,anchor.Column) ||
                            cells[r][c].Length != 0) throw new InvalidDataException("Invalid covered position.");
                        cells[r][c] = cell[2].GetString() ?? "";
                    }
                }
                if (extra.TryGetProperty("row_lengths",out var lengths))
                {
                    if (lengths.GetArrayLength() != nr) throw new InvalidDataException("Invalid row count.");
                    int maximum = 0, rowIndex = 0;
                    foreach (var length in lengths.EnumerateArray())
                    {
                        int r = rowIndex++;
                        int n = length.GetInt32();
                        if ((uint)n > nc || cells[r].Skip(n).Any(s=>s.Length != 0))
                            throw new InvalidDataException("Invalid row length.");
                        maximum = Math.Max(maximum,n);
                        if (n != nc) rows[r] = cells[r][..n];
                    }
                    if (maximum != nc) throw new InvalidDataException("Invalid column count.");
                }
            }
            return DocumentTable.FromWord(rows,spans);
        }
        var kind = label switch
        {
            "title" or "section_header" => BlockKind.Heading,
            "list_item" or "checkbox_selected" or "checkbox_unselected" => BlockKind.ListItem,
            "code" => BlockKind.Code,
            "caption" => BlockKind.Caption,
            "footnote" => BlockKind.Footnote,
            "formula" => BlockKind.Formula,
            "picture" => BlockKind.Picture,
            "page_header" => BlockKind.Header,
            "page_footer" => BlockKind.Footer,
            _ => BlockKind.Paragraph
        };
        string? value = item.TryGetProperty("text",out var text) ? text.GetString() : null;
        if (value == null && item.TryGetProperty("orig",out var original)) value = original.GetString();
        if (label is "checkbox_selected" or "checkbox_unselected")
            value = (label == "checkbox_selected" ? "- [x] " : "- [ ] ")+value;
        else if (label == "list_item" && item.TryGetProperty("marker",out var marker) &&
            marker.GetString() is { Length: > 0 and <= 64 } prefix && value?.StartsWith(prefix+" ",StringComparison.Ordinal) != true)
            value = prefix+" "+value;
        return new(kind, value ?? (kind == BlockKind.Picture ? "<!-- image -->" : ""),
            kind == BlockKind.Heading ? Math.Clamp(item.TryGetProperty("level", out var level) ? level.GetInt32() : 1, 1, 6) : 0);
    }
}
