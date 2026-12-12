# Dnet.Docling

Assembly `Dnet.Docling`. [Index](../README.md)

## BlockKind

```csharp
public enum BlockKind
```

Structural roles recognized by the readers.

- `Code = 3`: A fenced code block including its delimiters.
- `Heading = 1`: A section title.
- `ListItem = 2`: A list item including its marker.
- `Paragraph = 0`: Body text.
- `Table = 4`: A table whose first row supplies the column headings.

## DoclingDocument

```csharp
public sealed class DoclingDocument
```

Ordered document blocks shared by all input formats.

- `public IReadOnlyList<DocumentBlock> Blocks { get; }`: Extracted content in source order.
- `public IReadOnlyList<DocumentChunk> Chunk(int maxWords = 256, int overlapWords = 0)`: Splits each section or PDF page into windows of whitespace-delimited words. Titles are metadata outside the budget.
- `public string ToMarkdown()`: Writes Markdown with ATX headings, blank lines between blocks and LF line endings.

## DocumentBlock

```csharp
public sealed record DocumentBlock
```

One block in reading order. Heading levels and PDF page numbers start at one.

- `public DocumentBlock(BlockKind Kind, string Text, int HeadingLevel = 0, int? PageNumber = null)`: One block in reading order. Heading levels and PDF page numbers start at one.
- `public int HeadingLevel { get; init; }`
- `public BlockKind Kind { get; init; }`
- `public int? PageNumber { get; init; }`
- `public IReadOnlyList<IReadOnlyList<string>> Rows { get; }`: Table cells in source order, including the header row. Empty for other block kinds.
- `public string Text { get; init; }`

## DocumentChunk

```csharp
public sealed record DocumentChunk
```

One text window with the enclosing section titles and optional PDF page number.

- `public DocumentChunk(string Text, IReadOnlyList<string> Headings, int? PageNumber)`: One text window with the enclosing section titles and optional PDF page number.
- `public IReadOnlyList<string> Headings { get; init; }`
- `public int? PageNumber { get; init; }`
- `public string Text { get; init; }`

## DocumentConverter

```csharp
public static class DocumentConverter
```

Converts in-memory documents locally. The file name selects the reader.

- `public static DoclingDocument Convert(byte[] bytes, string fileName)`: Reads UTF-8 Markdown, WordprocessingML in DOCX or a digital PDF with extractable text.
