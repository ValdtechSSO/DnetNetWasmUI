namespace Dnet.Docling;

/// <summary>Converts in-memory documents locally. The file name selects the reader.</summary>
public static class DocumentConverter
{
    /// <summary>Streams plain-text paragraphs from a caller-owned reader without buffering the document.
    /// Newlines are normalized to LF. The limit applies to a single paragraph.</summary>
    public static async IAsyncEnumerable<DocumentBlock> ReadTextBlocksAsync(TextReader reader, int maxParagraphChars = 1_048_576,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reader);
        if (maxParagraphChars < 1) throw new ArgumentOutOfRangeException(nameof(maxParagraphChars));
        var buffer = new char[16384];
        var paragraph = new System.Text.StringBuilder();
        bool cr = false, newline = false;
        int n;
        while ((n = await reader.ReadAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false)) > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (int i = 0; i < n; i++)
            {
                char ch = buffer[i];
                if (cr && ch == '\n') { cr = false; continue; }
                cr = ch == '\r';
                if (cr || ch == '\n')
                {
                    if (newline && paragraph.Length > 0)
                    {
                        string value = paragraph.ToString();
                        paragraph.Clear();
                        if (!string.IsNullOrWhiteSpace(value)) yield return new(BlockKind.Paragraph, value) { Literal = true };
                        cancellationToken.ThrowIfCancellationRequested();
                    }
                    newline = true;
                    continue;
                }
                if (newline && paragraph.Length > 0) paragraph.Append('\n');
                newline = false;
                if (paragraph.Length >= maxParagraphChars) throw new InvalidDataException("Text paragraph exceeds the configured limit.");
                paragraph.Append(ch);
            }
        }
        if (paragraph.Length > 0 && !string.IsNullOrWhiteSpace(paragraph.ToString()))
            yield return new(BlockKind.Paragraph, paragraph.ToString()) { Literal = true };
    }

    /// <summary>Reads a local document. The file extension determines the reader.</summary>
    public static DoclingDocument Convert(byte[] bytes, string fileName) => Convert(bytes, fileName, 32 * 1024 * 1024);

    /// <summary>Reads a PDF with optional CFF2 outline adjustments keyed by font name and four-character axis tag.
    /// Use the FontAxes on a first conversion to discover supported coordinates. Values are clamped to each axis range.
    /// Text positions and advances still come from the PDF.</summary>
    public static DoclingDocument ConvertPdf(byte[] bytes, string fileName,
        IReadOnlyDictionary<(string Font, string Tag), double> fontVariations, int maxBytes = 32 * 1024 * 1024)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(fileName);
        ArgumentNullException.ThrowIfNull(fontVariations);
        CheckLimit(maxBytes);
        if (bytes.Length > maxBytes) throw new InvalidDataException("Input exceeds the configured byte limit.");
        foreach (var value in fontVariations.Values)
            if (!double.IsFinite(value)) throw new ArgumentOutOfRangeException(nameof(fontVariations));
        var document = PdfReader.Read(bytes,fontVariations);
        document.Name = fileName[(Math.Max(fileName.LastIndexOf('/'), fileName.LastIndexOf('\\')) + 1)..];
        return document;
    }

    /// <summary>Reads an input stream in bounded pieces, reporting bytes read before parsing the buffered document.
    /// Leaves the stream open. Decompression limits still apply.</summary>
    public static async Task<DoclingDocument> ConvertAsync(Stream input, string fileName, int maxBytes = 32 * 1024 * 1024,
        IProgress<long>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(fileName);
        CheckLimit(maxBytes);
        using var buffer = new MemoryStream();
        byte[] part = new byte[65536];
        int count;
        while ((count = await input.ReadAsync(part.AsMemory(0, Math.Min(part.Length, maxBytes - (int)buffer.Length + 1)), cancellationToken)
            .ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + count > maxBytes) throw new InvalidDataException("Input exceeds the configured byte limit.");
            buffer.Write(part, 0, count);
            progress?.Report(buffer.Length);
        }
        cancellationToken.ThrowIfCancellationRequested();
        return Convert(buffer.ToArray(), fileName, maxBytes);
    }

    private static void CheckLimit(int maxBytes)
    {
        if (maxBytes is <= 0 or > 128 * 1024 * 1024) throw new ArgumentOutOfRangeException(nameof(maxBytes));
    }

    /// <summary>Converts a document with an explicit input byte limit of up to 128 MiB.</summary>
    public static DoclingDocument Convert(byte[] bytes, string fileName, int maxBytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(fileName);
        CheckLimit(maxBytes);
        if (bytes.Length > maxBytes) throw new InvalidDataException("Input exceeds the configured byte limit.");
        string extension = fileName[(fileName.LastIndexOf('.') + 1)..].ToLowerInvariant();
        var document = extension switch
        {
            "md" or "markdown" => MarkdownReader.Read(TextInputs.Decode(bytes)),
            "txt" or "text" => TextInputs.Plain(TextInputs.Decode(bytes)),
            "html" or "htm" or "xhtml" => TextInputs.Html(TextInputs.Decode(bytes)),
            "csv" or "tsv" => TextInputs.Delimited(TextInputs.Decode(bytes), extension == "csv" ? ',' : '\t'),
            "docx" or "xlsx" or "pptx" or "epub" or "odt" or "ods" or "odp" => Package.Read(bytes, extension),
            "pdf" => PdfReader.Read(bytes),
            "json" => DoclingJson.Read(bytes),
            "rtf" => AdditionalInputs.Rtf(bytes),
            "eml" => Envelope(AdditionalInputs.Mail(bytes)),
            "msg" => Envelope(MessageReader.Read(bytes)),
            "tex" or "latex" => AdditionalInputs.Scientific(TextInputs.Decode(bytes), true),
            "adoc" or "asciidoc" => AdditionalInputs.Scientific(TextInputs.Decode(bytes), false),
            _ => throw new NotSupportedException("Unsupported document format.")
        };
        if (document.Name.Length == 0) document.Name = fileName[(Math.Max(fileName.LastIndexOf('/'), fileName.LastIndexOf('\\')) + 1)..];
        return document;
    }

    private static DoclingDocument Envelope(DoclingDocument body)
    {
        var blocks = new List<DocumentBlock>();
        if (body.Metadata.TryGetValue("subject", out var subject)) blocks.Add(new(BlockKind.Heading, subject, 1));
        foreach (var field in new[] { "From", "To", "Date" })
            if (body.Metadata.TryGetValue(field.ToLowerInvariant(), out var value))
                blocks.Add(new(BlockKind.Paragraph, field + ": " + value.Replace("<", "&lt;").Replace(">", "&gt;")));
        blocks.AddRange(body.Blocks);
        return new(blocks, images: body.Images.ToList(), metadata: new(body.Metadata));
    }
}
