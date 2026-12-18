using System.Text;
using Dnet.Pdf;
using Dnet.Pdf.Rendering;

namespace Dnet.NetWasm.UnitTests;

public sealed partial class PdfDocumentTests
{
    [Theory]
    [InlineData("q % comment", "BT /F 12 Tf 10 60 Td (Invoice) Tj ET Q")]
    [InlineData("q", "BT /F 12 Tf 10 60 Td (Invoice) Tj ET Q")]
    [InlineData("/Span << ", "/MCID 0 >> BDC BT /F 12 Tf 10 60 Td (Invoice) Tj ET EMC")]
    [InlineData("BT /F 12 Tf 10 60 Td (Invo", "ice) Tj ET")]
    public void Adjacent_page_streams_form_one_token_sequence(string first, string second)
    {
        var bytes = Encoding.Latin1.GetBytes($"""
            %PDF-1.7
            1 0 obj << /Type /Catalog /Pages 2 0 R >> endobj
            2 0 obj << /Type /Pages /Kids [3 0 R] /Count 1 >> endobj
            3 0 obj << /Type /Page /Parent 2 0 R /MediaBox [0 0 200 100] /Contents [4 0 R 5 0 R]
            /Resources << /Font << /F << /Type /Font /Subtype /Type1 /BaseFont /Helvetica >> >> >> >> endobj
            4 0 obj << /Length {first.Length} >> stream
            {first}
            endstream
            endobj
            5 0 obj << /Length {second.Length} >> stream
            {second}
            endstream
            endobj
            trailer << /Root 1 0 R /Size 6 >>
            startxref
            0
            %%EOF
            """);
        Assert.Contains("Invoice", Text(bytes));
        Assert.Single(new PdfPreview(PdfDocument.Open(bytes).Save()).FindWords("Invoice"));
    }

    [Fact]
    public void Hybrid_base_takes_the_catalog_from_the_trailer_after_a_supplemental_stream()
    {
        const string body = "%PDF-1.7\n1 0 obj << /Type /Catalog /Pages 2 0 R >> endobj\n" +
            "2 0 obj << /Type /Pages /Count 1 /Kids [3 0 R] >> endobj\n" +
            "3 0 obj << /Type /Page /Parent 2 0 R /MediaBox [0 0 200 100] >> endobj\n";
        const string supplement = "4 0 obj << /Type /XRef /Size 5 /W [1 2 1] /Index [0 1] /Length 4 >> " +
            "stream\n\0\0\0\0\nendstream\nendobj\n";
        string source = body + supplement;
        string entries = string.Concat(Enumerable.Range(1, 4)
            .Select(i => $"{source.IndexOf($"{i} 0 obj", StringComparison.Ordinal):D10} 00000 n \n"));
        var bytes = Encoding.Latin1.GetBytes(source + "xref\n0 5\n0000000000 65535 f \n" + entries +
            $"trailer << /Size 5 /Root 1 0 R /XRefStm {body.Length} >>\nstartxref\n{source.Length}\n%%EOF");
        Assert.Equal(1, PdfDocument.Open(bytes).PageCount);
    }

    [Theory]
    [InlineData("forward")]
    [InlineData("return")]
    [InlineData("placeholder")]
    [InlineData("root")]
    public void Linearized_stream_checks_both_offsets_placeholder_and_catalog(string fault)
    {
        const string header = "%PDF-1.7\n1 0 obj << /Linearized 1 >> endobj\n";
        const string index = "/Type /XRef /Size 7 /W [1 2 1] /Index [0 1] /Length 4";
        const string end = "stream\n\0\0\0\0\nendstream\nendobj\n";
        string first = $"{header}2 0 obj << {index} /Root 3 0 R /Prev XXXXX >> {end}startxref\n0\n%%EOF\n" +
            "3 0 obj << /Type /Catalog /Pages 4 0 R >> endobj\n" +
            "4 0 obj << /Type /Pages /Count 1 /Kids [5 0 R] >> endobj\n" +
            "5 0 obj << /Type /Page /Parent 4 0 R /MediaBox [0 0 200 100] >> endobj\n";
        byte[] Input(string error)
        {
            string offset = (first.Length + (error == "forward" ? 1 : 0)).ToString("D5");
            string prefix = first.Replace("XXXXX", offset);
            if (error == "placeholder") prefix = prefix.Replace("startxref\n0", "startxref\n1");
            int root = error == "root" ? 4 : 3;
            int back = header.Length + (error == "return" ? 1 : 0);
            return Encoding.Latin1.GetBytes($"{prefix}6 0 obj << {index} /Root {root} 0 R >> {end}startxref\n{back}\n%%EOF");
        }
        Assert.Equal(1, PdfDocument.Open(Input("intact")).PageCount);
        Assert.Throws<InvalidDataException>(() => PdfDocument.Open(Input(fault)));
    }
}
