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
    public void Multiple_source_pages_and_character_ranges_round_trip()
    {
        const string input = """
            {"schema_name":"DoclingDocument","body":{"children":[{"$ref":"#/texts/0"}]},
            "pages":{"2":{"page_no":2,"size":{"width":200,"height":300}}},
            "texts":[{"label":"text","text":"two pages","prov":[
              {"page_no":1,"bbox":{"l":2,"t":3,"r":4,"b":5},"charspan":[0,3]},
              {"page_no":2,"bbox":{"l":2,"t":280,"r":40,"b":250,"coord_origin":"BOTTOMLEFT"},"charspan":[4,9]}]}]}
            """;
        var doc = DocumentConverter.Convert(Encoding.UTF8.GetBytes(input), "in.json");
        Assert.Equal(1, doc.Blocks[0].PageNumber);
        Assert.Equal(new DocumentProvenance(2, new(2,20,40,50), 4, 9), doc.Blocks[0].Provenance[1]);
        var copy = DocumentConverter.Convert(Encoding.UTF8.GetBytes(doc.ToJson()), "copy.json");
        Assert.Equal(doc.Blocks[0].Provenance, copy.Blocks[0].Provenance);
        Assert.Empty(copy.WithText(0, "fixed").Blocks[0].Provenance);
    }

    [Fact]
    public void Rejects_cyclic_reference_graphs()
    {
        var json = """{"schema_name":"DoclingDocument","body":{"children":[{"$ref":"#/texts/0"}]},"texts":[{"label":"text","text":"a","children":[{"$ref":"#/texts/0"}]}]}""";
        Assert.Throws<InvalidDataException>(() => DocumentConverter.Convert(Encoding.UTF8.GetBytes(json), "bad.json"));
    }
}
