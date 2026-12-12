namespace Dnet.Docling;

/// <summary>Converts in-memory documents locally. The file name selects the reader.</summary>
public static class DocumentConverter
{
    /// <summary>Reads a local document. The file extension determines the reader.</summary>
    public static DoclingDocument Convert(byte[] bytes, string fileName)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(fileName);
        if (bytes.Length > 32 * 1024 * 1024) throw new InvalidDataException("Input exceeds 32 MiB.");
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
