using Dnet.Docling;
using System.Text;
using System.Text.Json;

namespace Dnet.NetWasm.UnitTests;

public sealed class DoclingExportTests
{
    [Fact]
    public void Exports_keep_hierarchy_escaped_text_and_quoted_cells()
    {
        var doc = DocumentConverter.Convert(Encoding.UTF8.GetBytes("# Guía\n\n## Datos\n\n<script>&\n\n| A | B |\n|---|---|\n| x,y | \"dos\" |"), "informe.md");
        Assert.Equal("informe.md", doc.Name);
        Assert.Equal(0, doc.Blocks[1].ParentIndex);
        Assert.Equal(1, doc.Blocks[3].ParentIndex);
        Assert.Contains("&lt;script&gt;&amp;", doc.ToHtml());
        Assert.Contains("<th>A</th>", doc.ToHtml());
        Assert.Contains("x,y\t\"dos\"", doc.ToPlainText());
        Assert.Equal("A,B\r\n\"x,y\",\"\"\"dos\"\"\"", doc.Blocks[3].ToCsv());
        using var json = JsonDocument.Parse(doc.ToJson());
        Assert.Equal("DoclingDocument", json.RootElement.GetProperty("schema_name").GetString());
        var copy = DocumentConverter.Convert(Encoding.UTF8.GetBytes(doc.ToJson()), "test.json");
        Assert.Equal(doc.Blocks.Select(b => b.Kind), copy.Blocks.Select(b => b.Kind));
        Assert.Equal(doc.ToPlainText(), copy.ToPlainText());
    }

    [Fact]
    public void Rejects_cyclic_reference_graphs()
    {
        var json = """{"schema_name":"DoclingDocument","body":{"children":[{"$ref":"#/texts/0"}]},"texts":[{"label":"text","text":"a","children":[{"$ref":"#/texts/0"}]}]}""";
        Assert.Throws<InvalidDataException>(() => DocumentConverter.Convert(Encoding.UTF8.GetBytes(json), "bad.json"));
    }
}
