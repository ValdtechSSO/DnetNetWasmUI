using System.Security;
using System.Text;
using Dnet.Docling;

namespace Dnet.NetWasm.UnitTests;

public sealed class DoclingPasswordTests
{
    private static byte[] Fixture(string name) =>
        File.ReadAllBytes(Path.Combine(LocalizationTests.FindRoot(),"tools/e2e/docling/fixtures",name+".pdf"));

    [Theory]
    [InlineData("aes256","café")]
    [InlineData("aes256-r5","report")]
    [InlineData("linearized","report")]
    [InlineData("aes128","report")]
    [InlineData("latin","año€")]
    [InlineData("legacy128","report")]
    [InlineData("legacy40","report")]
    [InlineData("open","")]
    public void Opens_with_the_supplied_password_and_preserves_input(string name,string password)
    {
        var input = Fixture(name);
        var original = input.ToArray();
        var plain = DocumentConverter.Convert(Fixture("annotated"),"test.pdf");
        var required = Assert.Throws<PdfPasswordRequiredException>(() => DocumentConverter.Convert(input,"test.pdf"));
        Assert.Equal(name switch
        {
            "legacy40" => 2, "legacy128" => 3, "aes128" or "latin" => 4, "aes256-r5" => 5, _ => 6
        },required.Revision);
        Assert.Throws<UnauthorizedAccessException>(() => DocumentConverter.ConvertProtectedPdf(input,"test.pdf","wrong"));
        foreach (string p in new[] {password,"manager"})
        {
            var doc = DocumentConverter.ConvertProtectedPdf(input,"folder/test.pdf",p);
            Assert.Equal("test.pdf",doc.Name);
            Assert.Equal("Our quarterly report includes the total sales of each region.",doc.ToMarkdown());
            Assert.Equal("April report",Assert.Single(doc.Metadata).Value);
            Assert.Equal(plain.Blocks[0].Words.Select(w => w.Box),doc.Blocks[0].Words.Select(w => w.Box));
            Assert.Equal(1,Assert.Single(doc.Chunk(new ChunkOptions())).PageNumber);
            var json = doc.ToJson(true);
            Assert.DoesNotContain("manager",json);
            Assert.DoesNotContain("café",json);
            Assert.Equal(doc.ToMarkdown(),DocumentConverter.Convert(Encoding.UTF8.GetBytes(json),"copy.json").ToMarkdown());
        }
        Assert.Equal(original,input);
    }

    [Fact]
    public void Honors_extraction_permissions_and_rejects_tampered_permission_data()
    {
        var pdf = Fixture("restricted");
        Assert.Throws<SecurityException>(() => DocumentConverter.ConvertProtectedPdf(pdf,"file.pdf","report"));
        Assert.Single(DocumentConverter.ConvertProtectedPdf(pdf,"file.pdf","manager").Blocks);
        int start = pdf.AsSpan().IndexOf("/Perms <"u8);
        Assert.True(start > 0);
        pdf[start+8] = pdf[start+8] == '0' ? (byte)'1' : (byte)'0';
        Assert.Throws<InvalidDataException>(() => DocumentConverter.ConvertProtectedPdf(pdf,"file.pdf","manager"));
    }

    [Fact]
    public void Reopens_encrypted_incremental_edits_only_with_the_same_security_context()
    {
        var source = Encoding.Latin1.GetString(Fixture("aes128"));
        string previous = source.Split("startxref\n")[1].Split('\n')[0];
        string page = source[source.IndexOf("3 0 obj",StringComparison.Ordinal)..source.IndexOf("4 0 obj",StringComparison.Ordinal)];
        string content = source[source.IndexOf("4 0 obj",StringComparison.Ordinal)..source.IndexOf("5 0 obj",StringComparison.Ordinal)];
        string trailer = source.Split("trailer << ")[1].Split(" >>\nstartxref")[0];
        string edited = page.Replace("/Type /Page ","/Type /Page /Rotate 90 ");
        var start = source.Length+edited.Length;
        var xref = start+content.Length;
        byte[] Update(string fields) => Encoding.Latin1.GetBytes(source+edited+content+
            $"xref\n3 2\n{source.Length:D10} 00000 n \n{start:D10} 00000 n \n"+
            $"trailer << {fields} /Prev {previous} >>\nstartxref\n{xref}\n%%EOF\n");
        var doc = DocumentConverter.ConvertProtectedPdf(Update(trailer),"update.pdf","report");
        Assert.Equal(90,Assert.Single(doc.Pages).Rotation);
        Assert.Equal("April report",Assert.Single(doc.Metadata).Value);
        Assert.Equal("Our quarterly report includes the total sales of each region.",doc.ToMarkdown());
        foreach (var value in new[] {trailer.Replace("/Encrypt 6","/Encrypt 2"),trailer.Replace("/ID [<","/ID [<00"),
            trailer.Replace("/Encrypt 6 0 R","")})
            Assert.Throws<NotSupportedException>(() => DocumentConverter.ConvertProtectedPdf(Update(value),"update.pdf","report"));
    }

    [Fact]
    public async Task Stream_conversion_starts_at_the_current_position_and_leaves_the_input_open()
    {
        var source = Fixture("aes256");
        using var stream = new MemoryStream([1,2,3,..source],false);
        stream.Position = 3;
        var progress = new ProgressSink();
        var doc = await DocumentConverter.ConvertProtectedPdfAsync(stream,"folder/file.pdf","café",source.Length,progress);
        Assert.Equal("file.pdf",doc.Name);
        Assert.Equal("April report",Assert.Single(doc.Metadata).Value);
        Assert.True(stream.CanRead);
        Assert.Equal(source.Length,progress.Bytes);
        stream.Position = 3;
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            DocumentConverter.ConvertProtectedPdfAsync(stream,"file.pdf","café",source.Length-1));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            DocumentConverter.ConvertProtectedPdfAsync(stream,"file.pdf","café",cancellationToken:new CancellationToken(true)));
        Assert.Equal(3,stream.Position);
    }

    private sealed class ProgressSink : IProgress<long>
    {
        public long Bytes { get; private set; }
        public void Report(long value) => Bytes = value;
    }

    [Fact]
    public void Damaged_aes_stream_does_not_change_the_callers_buffer()
    {
        var pdf = Fixture("aes128");
        int length = pdf.AsSpan().IndexOf("/Length 112"u8);
        Assert.True(length > 0);
        pdf[length+10] = (byte)'1';
        var copy = pdf.ToArray();
        Assert.Throws<InvalidDataException>(() => DocumentConverter.ConvertProtectedPdf(pdf,"file.pdf","report"));
        Assert.Equal(copy,pdf);
    }

    [Fact]
    public void Invalid_encryption_is_distinct_from_an_invalid_password()
    {
        var input = Fixture("aes128");
        Assert.Throws<InvalidDataException>(() => DocumentConverter.ConvertProtectedPdf(input,"test.pdf","report",input.Length-1));
        Assert.Throws<ArgumentNullException>(() => DocumentConverter.ConvertProtectedPdf(input,"test.pdf",null!));
        int method = input.AsSpan().IndexOf("/AESV2"u8);
        Assert.True(method > 0);
        input[method+5] = (byte)'9';
        Assert.Throws<NotSupportedException>(() => DocumentConverter.ConvertProtectedPdf(input,"test.pdf","report"));
    }
}
