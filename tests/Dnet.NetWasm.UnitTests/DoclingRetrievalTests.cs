using Dnet.Docling;
using System.Text;

namespace Dnet.NetWasm.UnitTests;

public sealed class DoclingRetrievalTests
{
    static DoclingDocument Read(string text) => DocumentConverter.Convert(Encoding.UTF8.GetBytes(text), "test.md");

    [Fact]
    public void Hybrid_keeps_sentences_code_and_headers_with_provenance()
    {
        var document = Read("# Datos\n\nUna frase. Otra más larga.\n\n| A | B |\n|---|---|\n| 1 | 2 |\n| 3 | 4 |\n\n~~~cs\nreturn 1;\n~~~");
        var options = new ChunkOptions { MaxUnits = 4 };
        var parts = document.Chunk(options);
        Assert.Equal(["Una frase.", "Otra más larga.", "A\tB\n1\t2", "A\tB\n3\t4", "~~~cs\nreturn 1;\n~~~"], parts.Select(p => p.Text));
        Assert.All(parts, p => Assert.Equal(["Datos"], p.Headings));
        Assert.Equal(2, parts[2].FirstBlock);
        Assert.Equal(parts.Select(p => p.Id), document.Chunk(options).Select(p => p.Id));
        Assert.Equal(parts.Count, parts.Select(p => p.Id).Distinct().Count());
    }

    [Fact]
    public void Bpe_obeys_merge_priority_and_counts_utf8_bytes()
    {
        var tokenizer = new BpeTokenizer(["ab", "bc", "abc"]);
        Assert.Equal(1, tokenizer.Count("abc"));
        Assert.Equal(2, tokenizer.Count("ñ"));
        Assert.Equal(4, tokenizer.Count("🌳"));
        var parts = Read("abc abc abc").Chunk(new ChunkOptions { MaxUnits = 3, Overlap = 1, Tokenizer = tokenizer });
        Assert.Equal(["abc abc", "abc abc"], parts.Select(p => p.Text));
        Assert.All(parts, p => Assert.InRange(p.Units, 1, 3));
        Assert.Throws<ArgumentOutOfRangeException>(() => Read("hi").Chunk(new ChunkOptions { MaxUnits = 1, Overlap = 1 }));
    }
}
