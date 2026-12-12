using System.Text;

namespace Dnet.Docling;

/// <summary>Converts in-memory documents locally. The file name selects the reader.</summary>
public static class DocumentConverter
{
    /// <summary>Reads UTF-8 Markdown, WordprocessingML in DOCX or a digital PDF with extractable text.</summary>
    public static DoclingDocument Convert(byte[] bytes, string fileName)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(fileName);
        if (bytes.Length > 32 * 1024 * 1024) throw new InvalidDataException("Input exceeds 32 MiB.");
        string extension = fileName[(fileName.LastIndexOf('.') + 1)..].ToLowerInvariant();
        return extension switch
        {
            "md" or "markdown" => MarkdownReader.Read(Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF')),
            "docx" => WordReader.Read(bytes),
            "pdf" => PdfReader.Read(bytes),
            _ => throw new NotSupportedException("Expected .md, .markdown, .docx or .pdf.")
        };
    }
}
