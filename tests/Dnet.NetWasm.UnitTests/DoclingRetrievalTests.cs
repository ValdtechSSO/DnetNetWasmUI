using Dnet.Docling;
using System.Text;

namespace Dnet.NetWasm.UnitTests;

public sealed class DoclingRetrievalTests
{
    static DoclingDocument Read(string text) => DocumentConverter.Convert(Encoding.UTF8.GetBytes(text), "test.md");

    [Fact]
    public void O200k_keeps_contractions_and_combining_marks_and_splits_camel_case()
    {
        var bpe = new BpeTokenizer(["ab","'s","ab's","CD","abCD","12","123","1234","ab́","ab́c"]);
        Assert.Equal(1,bpe.CountO200K("ab's"));
        Assert.Equal(2,bpe.CountO200K("abCD"));
        Assert.Equal(2,bpe.CountO200K("1234"));
        Assert.Equal(0,bpe.CountO200K(""));
        Assert.Equal(4,bpe.CountO200K("🌳"));
    }

    [Fact]
    public void Cl100k_pre_tokenization_limits_digit_groups_and_respects_contractions()
    {
        var tokenizer = new BpeTokenizer(["12","123","1234","ab","ab1","'s","ab's"," a"," ab","  ","  a","  ab"]);
        Assert.Equal(1,tokenizer.Count("1234"));
        Assert.Equal(2,tokenizer.CountCl100K("1234"));
        Assert.Equal(2,tokenizer.CountCl100K("ab1"));
        Assert.Equal(2,tokenizer.CountCl100K("ab's"));
        Assert.Equal(2,tokenizer.CountCl100K("  ab"));
        Assert.Equal(1,tokenizer.CountCl100K(" ab"));
        Assert.Equal(4,tokenizer.CountCl100K("🌳"));
        Assert.Equal(0,tokenizer.CountCl100K(""));
        Assert.All(Read("ab1 ab1").Chunk(new ChunkOptions { MaxUnits = 2,TokenCounter = tokenizer.CountCl100K }),
            chunk => Assert.Equal(2,chunk.Units));
    }

    [Fact]
    public void External_token_counts_reserve_prompt_capacity_and_keep_unicode_scalars()
    {
        var doc = Read("# T\n\ná🌳x hi");
        var chunks = doc.Chunk(new ChunkOptions { MaxUnits = 4, ReservedUnits = 2,
            TokenCounter = s => s.EnumerateRunes().Count() });
        Assert.Equal(["á🌳","x","hi"],chunks.Select(c => c.Text));
        Assert.Equal([2,1,2],chunks.Select(c => c.Units));
        Assert.Throws<ArgumentException>(() => doc.Chunk(new ChunkOptions { TokenCounter = _ => 1, Tokenizer = new([]) }));
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.Chunk(new ChunkOptions { ReservedUnits = 256 }));
        Assert.Throws<InvalidOperationException>(() => doc.Chunk(new ChunkOptions { TokenCounter = _ => -1 }));
    }

    [Fact]
    public async Task Incremental_csv_preserves_quotes_across_buffers_and_rejects_an_oversized_row()
    {
        string prefix = new string('a',16382);
        using var input = new StringReader("\""+prefix+"\"\"x\r\ny\",b\r\n1,2,\r\n");
        var rows = new List<IReadOnlyList<string>>();
        await foreach (var row in DocumentConverter.ReadDelimitedRowsAsync(input)) rows.Add(row);
        Assert.Equal([prefix+"\"x\ny","b"],rows[0]);
        Assert.Equal(["1","2",""],rows[1]);
        Assert.Equal(2,rows.Count);
        Assert.Equal(-1,input.Read());
        await Assert.ThrowsAsync<InvalidDataException>(async () =>
        {
            await foreach (var _ in DocumentConverter.ReadDelimitedRowsAsync(new StringReader("123\t456"),'\t',5)) { }
        });
        using var token = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var row in DocumentConverter.ReadDelimitedRowsAsync(new StringReader("abc\n123\n"),cancellationToken:token.Token))
                token.Cancel();
        });
    }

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
    public async Task Stream_limits_edits_and_retrieval_exports_keep_previous_revisions_intact()
    {
        using var stream = new MemoryStream("# Top\n\none two\n\n## Sub\n\nthree"u8.ToArray());
        await Assert.ThrowsAsync<InvalidDataException>(() => DocumentConverter.ConvertAsync(stream, "file.md", 3));
        stream.Position = 0;
        var original = await DocumentConverter.ConvertAsync(stream, "file.md");
        var edited = original.MoveBlock(3, 1).WithText(1, "corrected");
        Assert.Equal(0, edited.Blocks[1].ParentIndex);
        Assert.Equal(2, original.Blocks[3].ParentIndex);
        Assert.Equal("three", original.Blocks[3].Text);
        using var output = new MemoryStream();
        RetrievalExport.WriteJsonLines(output, edited.Chunk(new ChunkOptions { MaxUnits = 1 }));
        var lines = Encoding.UTF8.GetString(output.ToArray()).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(3, lines.Length);
        using var record = System.Text.Json.JsonDocument.Parse(lines[0]);
        Assert.Equal("corrected", record.RootElement.GetProperty("text").GetString());
        Assert.Equal("Top", record.RootElement.GetProperty("headings")[0].GetString());
        var grid = Read("A | B\n--- | ---\n1 | 2");
        Assert.Equal("A,B\r\n3,4", grid.WithTable(0, [["A","B"],["3","4"]]).Blocks[0].ToCsv());
        Assert.Contains("1 | 2", grid.ToMarkdown());
    }

    [Fact]
    public async Task Streaming_plain_text_handles_split_crlf_and_cancels_between_records()
    {
        string first = new string('x', 16383);
        using var input = new StringReader(first + "\r\ny\r\n\r\nsecond\n\nthird");
        using var token = new CancellationTokenSource();
        await using var blocks = DocumentConverter.ReadTextBlocksAsync(input, cancellationToken: token.Token).GetAsyncEnumerator();
        Assert.True(await blocks.MoveNextAsync());
        Assert.Equal(first + "\ny", blocks.Current.Text);
        Assert.True(await blocks.MoveNextAsync());
        Assert.Equal("second", blocks.Current.Text);
        token.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => { await blocks.MoveNextAsync(); });
    }

    [Fact]
    public void Ranked_binary_tokens_can_merge_partial_utf8_sequences()
    {
        var bpe = BpeTokenizer.FromRanks(new StringReader("8J8= 256\n8J+M 257\n8J+Msw== 258\n"));
        Assert.Equal(1, bpe.Count("🌳"));
        Assert.Throws<InvalidDataException>(() => BpeTokenizer.FromRanks(new StringReader("Yg== 3\nYQ== 3")));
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
