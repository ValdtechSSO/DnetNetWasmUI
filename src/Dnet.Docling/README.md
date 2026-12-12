# Dnet.Docling

Convert documents and prepare retrieval chunks locally on .NET 10 and NetWasm AOT. The converter uses the .NET base class library. It makes no network requests and requires no Python runtime, OCR, ML models or native document parser. The optional browser sample adds separate tools for image conversion, PDF display and reference comparisons.

## Convert and export

Reference `src/Dnet.Docling/Dnet.Docling.csproj`. Pass the original bytes and file name. The extension selects the reader.

```csharp
using Dnet.Docling;

var doc = DocumentConverter.Convert(bytes, "informe.docx");
string markdown = doc.ToMarkdown(embedImages: true);
string html = doc.ToHtml();
string text = doc.ToPlainText();
string json = doc.ToJson();
string archive = doc.ToJson(includeExtensions: true);
foreach (var table in doc.Blocks.Where(b => b.Kind == BlockKind.Table))
    Console.WriteLine(table.ToCsv());

var chunks = doc.Chunk(new ChunkOptions { MaxUnits = 200, Overlap = 20 });
foreach (var chunk in chunks)
    Console.WriteLine($"{chunk.Id} {string.Join(" / ", chunk.Headings)} {chunk.PageNumber}\n{chunk.Text}");
```

Blocks are ordered. `ParentIndex`, `ImageIndex` and chunk block indices start at zero. Physical page numbers start at one. Where available, `Source` identifies the package part, sheet or section. PDF rectangles are estimated from the top left of the unrotated visible page. The reader intersects the inherited or local `CropBox` with the `MediaBox` and uses that origin for text, words and pictures. Apply display rotation when drawing these rectangles on a rotated page. Pictures refer to `Images` by index. Only embedded raster resources are decoded. External links remain references.

For positioned PDF text the reader measures each character code before expanding Unicode ligatures. Simple fonts use `FirstChar` and `Widths`. Composite fonts with `Identity-H` use the descendant font's `W` and `DW`. Word bounds account for spacing, horizontal scaling, text rise, kerning adjustments and rotation. The reader estimates vertical extents and falls back to half the font size when it has no usable horizontal metrics.

PDF outlines are available in `document.Bookmarks` in depth-first order. Each entry has a title and a one-based nesting level. Direct destinations, local `GoTo` actions and named destinations resolve to physical page numbers. Optional `Left` and `Top` offsets use the same coordinates as text boxes. Entries with external actions or unresolved targets have a null `PageNumber`. The reader never runs actions. The older `bookmark.N` metadata keys remain available. Extended JSON preserves the typed entries in `dnet.bookmarks`.

The JSON reader and writer cover a subset of the DoclingDocument 1.12 structure. They handle reference trees, headings, ordinary text, tables, picture placeholders, pages and the first provenance rectangle. The writer emits both `table_cells` and `grid`. Use the extended export for local round trips with metadata, source labels, embedded images, word boxes and original table markup. The additional `dnet` keys are specific to this library. Arbitrary groups, annotations and upstream extensions may be lost.

## Readers

| Input | Supported content | Practical limits |
| --- | --- | --- |
| TXT, CSV, TSV | UTF-8 and BOM detection, multiline quoted fields, doubled quotes, empty cells | CSV uses a comma. TSV uses a tab. No locale inference. |
| HTML, XHTML | Text, headings, lists, emphasis, links, tables, preformatted text and images | Lightweight tag reader. CSS, scripts and external resources are ignored. |
| Markdown | ATX and Setext headings, quotes, list markers and indentation, links, inline styles, fenced code, footnotes, formulas, pictures and pipe tables | A subset of CommonMark and GFM. Standalone tables require a separator row with at least three dashes per column. |
| DOCX | Styles and inheritance, outline levels, runs and links, decimal and bullet lists, notes, headers, footers, explicit page breaks, pictures and tables | Merged cells are expanded and nested tables follow their parent. Automatic page layout and advanced numbering are unavailable. |
| XLSX | Workbook order, shared and inline strings, sparse columns, booleans and cached formula values | No formula evaluation, formatting engine or chart rendering. |
| PPTX | Slide relationships, titles, shape text and bounds, notes, tables and embedded pictures | Master layouts and animations are ignored. |
| Digital PDF | Linearized files with classic cross-reference tables, page tree, text operators, WinAnsi and fixed-width one- or two-byte ToUnicode maps, ligatures, Flate, ASCII85 plus Flate, form XObjects, JPEG and 8-bit RGB, grayscale or indexed images, annotations and bookmarks | Indexed DeviceCMYK palettes use approximate RGB colors without a printer profile. Columns, aligned tables, headings and repeated margins use heuristics. Encrypted files, inline images, many custom fonts and complex incremental updates are unsupported. |
| EPUB, ODT, ODS, ODP | EPUB spine, text, headings, sheet cells, repeated rows and columns, slides and local images | Unencrypted packages. Layout is simplified. |
| RTF, LaTeX, AsciiDoc | Common text escapes, groups, headings and selected structural commands | No TeX execution or full macro expansion. |
| EML, MSG | MIME multipart text or HTML, common transfer encodings, Outlook compound streams for plain or HTML bodies, subject and address metadata | No attachment traversal, compressed RTF-only MSG bodies or comprehensive charset support. |
| JSON | DoclingDocument subset and optional Dnet fields | Other JSON formats are rejected. |

PDF updates are accepted for validated chains of classic xref sections with fresh generation-zero objects. Unsupported chains fail instead of falling back to an older revision. A scan can yield embedded images but requires a separate OCR workflow for searchable text.

## Retrieval

`Chunk(maxWords, overlapWords)` retains the simple whitespace window API. The `Chunk(ChunkOptions)` overload groups prose by section, source and page, prefers sentence boundaries, skips repeated headers and footers, keeps fitting code together and repeats table headers when the budget allows. Oversized blocks can span windows. Each result includes a deterministic identifier for the same document, options and ordering, heading path, inclusive block range, unit count, source, page and available bounds. The identifier serves as a lookup key, without cryptographic guarantees.

Word counts use runs of non-whitespace characters. For a byte budget set `Tokenizer = new BpeTokenizer([])`. Pass an ordered collection of merged UTF-8 strings to add byte-pair merges. No pretrained vocabulary or model-specific pre-tokenization is bundled. Overlap retains whole words within prose where possible. A token budget too small for one Unicode scalar fails explicitly.

## Limits and verification

Input is limited to 32 MiB. ZIP packages allow 10,000 entries, 16 MiB per extracted part and 48 MiB total reads. XML rejects DTDs. The PDF stream budget is 32 MiB. Chunk output is capped at 100,000 windows and 32 Mi UTF-16 code units. Invalid data, unsupported features and exceeded limits can raise exceptions. The guards cover common expansion paths and do not guarantee a fixed total memory footprint. Treat generated Markdown as untrusted input to any downstream renderer. CSV preserves cell contents, including spreadsheet formulas.

Run from the repository root with the repository SDK and Playwright installed.

```sh
dotnet test tests/Dnet.NetWasm.UnitTests -c Release --filter FullyQualifiedName~Docling
tools/e2e/docling/run.sh
samples/Dnet.NetWasm.DoclingLab/test.sh
dotnet run --project tools/e2e/docling-perf -c Release
```

See the [acceptance matrix](../../docs/docling/acceptance.md) and [Docling Lab](../../samples/Dnet.NetWasm.DoclingLab/README.md).
