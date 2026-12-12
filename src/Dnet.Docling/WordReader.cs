using System.IO.Compression;
using System.Text;
using System.Xml;

namespace Dnet.Docling;

internal static class WordReader
{
    private const int MaxXml = 16 * 1024 * 1024;

    public static DoclingDocument Read(byte[] bytes)
    {
        using var buffer = new MemoryStream(bytes, false);
        using var zip = new ZipArchive(buffer, ZipArchiveMode.Read);
        var part = zip.GetEntry("word/document.xml") ?? throw new InvalidDataException("Missing word/document.xml.");
        if (part.Length > MaxXml) throw new InvalidDataException("Word body exceeds 16 MiB.");
        using var stream = part.Open();
        try
        {
            using var xml = XmlReader.Create(stream, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = MaxXml
            });
            return ReadBody(xml);
        }
        catch (XmlException ex)
        {
            throw new InvalidDataException("Invalid WordprocessingML.", ex);
        }
    }

    private static DoclingDocument ReadBody(XmlReader xml)
    {
        var blocks = new List<DocumentBlock>();
        var text = new StringBuilder();
        List<IReadOnlyList<string>>? table = null;
        List<string>? row = null;
        var cell = new StringBuilder();
        int level = 0;
        bool body = false, found = false, paragraph = false, runText = false, list = false;
        while (xml.Read())
        {
            if (runText && xml.NodeType is XmlNodeType.Text or XmlNodeType.SignificantWhitespace or XmlNodeType.Whitespace)
                text.Append(xml.Value);
            if (xml.NamespaceURI is not ("http://schemas.openxmlformats.org/wordprocessingml/2006/main"
                or "http://purl.oclc.org/ooxml/wordprocessingml/main")) continue;
            if (xml.NodeType == XmlNodeType.EndElement)
            {
                if (xml.LocalName == "body") body = false;
                if (xml.LocalName == "t") runText = false;
                if (xml.LocalName == "p" && paragraph)
                {
                    string value = text.ToString().Trim();
                    if (value.Length != 0 && table != null)
                    {
                        if (cell.Length != 0) cell.Append('\n');
                        cell.Append(value);
                    }
                    else if (value.Length != 0)
                        blocks.Add(level != 0 ? new DocumentBlock(BlockKind.Heading, value, level)
                            : list ? new DocumentBlock(BlockKind.ListItem, "- " + value)
                            : new DocumentBlock(BlockKind.Paragraph, value));
                    paragraph = false;
                }
                if (xml.LocalName == "tc" && row != null) row.Add(cell.ToString());
                if (xml.LocalName == "tr" && table != null && row != null)
                {
                    if (row.Count > 0) table.Add(row.AsReadOnly());
                    row = null;
                }
                if (xml.LocalName == "tbl" && table != null)
                {
                    if (table.Count > 0) blocks.Add(DocumentTable.FromWord(table));
                    table = null;
                }
                continue;
            }
            if (xml.NodeType != XmlNodeType.Element) continue;
            if (xml.LocalName == "body") { found = true; body = !xml.IsEmptyElement; }
            if (!body) continue;
            if (xml.LocalName == "tbl" && !xml.IsEmptyElement)
            {
                if (table != null) throw new NotSupportedException("Nested Word tables.");
                table = [];
            }
            if (xml.LocalName == "tr" && table != null) row = [];
            if (xml.LocalName == "tc" && row != null)
            {
                cell.Clear();
                if (xml.IsEmptyElement) row.Add("");
            }
            if (xml.LocalName == "p")
            {
                paragraph = !xml.IsEmptyElement;
                text.Clear();
                level = 0;
                list = false;
            }
            if (!paragraph) continue;
            switch (xml.LocalName)
            {
                case "t": runText = !xml.IsEmptyElement; break;
                case "br": case "cr": text.Append('\n'); break;
                case "tab": text.Append('\t'); break;
                case "numPr": list = true; break;
                case "pStyle":
                    string style = xml.GetAttribute("val", xml.NamespaceURI) ?? "";
                    if (style == "Title") level = 1;
                    if (style.Length == 8 && style.StartsWith("Heading", StringComparison.OrdinalIgnoreCase)
                        && style[7] is >= '1' and <= '6') level = style[7] - '0';
                    break;
            }
        }
        if (!found) throw new InvalidDataException("Missing Word body.");
        return new DoclingDocument(blocks);
    }
}
