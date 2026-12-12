# Dnet.Docling

An independent C# proof of concept for local document conversion and chunking on .NET 10 and NetWasm AOT. The library uses the .NET base class library only. There are no model downloads, native document parsers, network calls or JavaScript imports. The document model covers a subset of Docling concepts. It does not implement the upstream JSON schema.

## Convert a document

Reference `src/Dnet.Docling/Dnet.Docling.csproj`. Pass the original bytes and file name. The extension selects the reader.

```csharp
using Dnet.Docling;

var document = DocumentConverter.Convert(bytes, "informe.docx");
string markdown = document.ToMarkdown();

foreach (var chunk in document.Chunk(maxWords: 200, overlapWords: 20))
{
    string section = string.Join(" / ", chunk.Headings);
    Console.WriteLine($"{section} {chunk.PageNumber}\n{chunk.Text}");
}
```

`Blocks` exposes the ordered source text and structural roles. Markdown export normalizes line endings and block spacing. Text is preserved literally, including inline Markdown and HTML. Sanitize any rendered HTML before displaying untrusted documents.

## Coverage

| Input | What the reader extracts | Limits |
| --- | --- | --- |
| UTF-8 Markdown (`.md`, `.markdown`) | ATX headings, paragraphs, ordered and unordered list items, fenced code and standalone pipe tables | Inline markup stays in the text. No full CommonMark parsing. |
| DOCX | The main WordprocessingML body, Title and Heading1–6 styles, text runs, tabs, line breaks, simple list markers and tables | No merged cell reconstruction or nested tables. No numbering reconstruction, custom style resolution, headers, footers or pagination. |
| Digital PDF | One block per nonempty page, in page tree order. Text operators, literal and hex strings, WinAnsi fallback, fixed-width one- and two-byte ToUnicode maps, unfiltered, Flate and ASCII85 plus Flate streams | Content order can differ from visual order. No layout reconstruction, OCR, form XObject text, custom encoding differences, encrypted files or incremental revisions. |

Table blocks expose `Rows` as a read-only list of cells per row. The first row supplies the column headings. DOCX conversion escapes pipes and turns internal line breaks into `<br>` in Markdown. The cell values retain their original line breaks. Markdown tables require outer pipes, a separator row with at least three dashes per column and consistent row lengths. They retain their original Markdown formatting. Chunking uses tab-separated cells and newline-separated rows so formatting characters do not count as words.

PDF extraction expands common Latin ligatures such as `ﬁ` to `fi` for text search. PDF page numbers are one-based and retain gaps for pages without text. A PDF with no extractable text raises `NotSupportedException`. Unsupported formats and features can also raise this exception. Malformed containers can raise `InvalidDataException`. This is a prototype for bounded inputs. It does not validate every PDF object or resource. Input is limited to 32 MiB, the Word XML part to 16 MiB and decoded PDF streams to 32 MiB in total.

## Chunking

A word is a run of non-whitespace characters. Each window contains up to `maxWords` words (default 256). Overlap defaults to zero and must be smaller than the window. Whitespace within a window is preserved. Titles are carried separately as a heading path and do not consume the word budget. A heading or page change resets overlap. Empty sections yield no chunks. Long paragraphs and code blocks may span multiple windows. The output is capped at 100,000 chunks and 32 Mi UTF-16 code units.

## Verification

Run from the repository root with the repository SDK and Playwright browsers installed.

```sh
dotnet test tests/Dnet.NetWasm.UnitTests -c Release --filter FullyQualifiedName~DoclingTests
tools/e2e/docling/run.sh
```

The second command publishes a small NetWasm host. Playwright generates a digital PDF with Chromium and verifies conversion and overlapping chunks for all three formats in Chromium and WebKit. Only the test host exports a JavaScript entry point.
