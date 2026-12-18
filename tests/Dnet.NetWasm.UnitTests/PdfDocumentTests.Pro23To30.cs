using System.Text;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Dnet.Pdf;
using Dnet.Pdf.Rendering;

namespace Dnet.NetWasm.UnitTests;

public sealed partial class PdfDocumentTests
{
    [Fact]
    public void Pro23_unsigned_signature_widgets_layers_and_tagged_pages_survive_linearization()
    {
        var input=Encoding.ASCII.GetBytes("""
            %PDF-1.7
            1 0 obj << /Type /Catalog /AcroForm << /SigFlags 1 /Fields [4 0 R] >> /Pages 2 0 R >> endobj
            2 0 obj << /Type /Pages /Kids [3 0 R] /Count 1 >> endobj
            3 0 obj << /Type /Page /Annots [5 0 R] /Parent 2 0 R /MediaBox [0 0 300 200] >> endobj
            4 0 obj << /FT /Sig /T (approval) /Kids [5 0 R] >> endobj
            5 0 obj << /Subtype /Widget /Parent 4 0 R /P 3 0 R /Rect [20 20 80 40] >> endobj
            trailer << /Size 6 /Root 1 0 R >>
            %%EOF
            """);
        var web=PdfDocument.Open(PdfDocument.Open(input).SaveLinearized());
        Assert.False(web.HasSignatures);
        Assert.Contains("/FT /Sig",Encoding.Latin1.GetString(web.Save()));
        var tagged=PdfDocument.TaggedText("Title","en",[[new("First",10,70)],[new("Second",10,70)]]);
        var copy=PdfDocument.Open(tagged.SaveLinearized());
        Assert.Contains("Second",Text(copy.Extract(1).Save()));
        Assert.Contains("/OCProperties",Encoding.Latin1.GetString(PdfDocument.Open(CompositionFixtures.OptionalLayer()).SaveLinearized()));
    }

    [Fact]
    public void Pro24_rebuilds_stream_lengths_and_isolates_bad_flate_pages_and_cycles()
    {
        var input=Encoding.ASCII.GetBytes("""
            %PDF-1.7
            1 0 obj << /Type /Catalog /Pages 2 0 R >> endobj
            2 0 obj << /Type /Pages /MediaBox [0 0 200 300] /Kids [2 0 R 3 0 R 4 0 R 3 0 R] >> endobj
            3 0 obj << /Type /Page /Contents 5 0 R >> endobj
            4 0 obj << /Type /Page /Contents 6 0 R >> endobj
            5 0 obj << /Length 9000 >> stream
            0 0 20 20 re f
            endstream
            endobj
            6 0 obj << /Length 4 /Filter /FlateDecode >> stream
            junk
            endstream
            endobj
            """);
        Assert.Throws<InvalidDataException>(()=>PdfDocument.SalvagePages(input));
        var recovery=PdfDocument.SalvageDamagedPages(input);
        Assert.Equal([3],recovery.RecoveredObjectIds);
        Assert.Equal([4],recovery.OmittedObjectIds);
        Assert.Equal([5],recovery.RepairedLengthIds);
        Assert.Equal([6],recovery.CorruptStreamIds);
        Assert.Equal(2,recovery.SkippedPageLinks);
        Assert.Contains("20 20 re f",Encoding.ASCII.GetString(PdfDocument.Open(recovery.Bytes).Save()));
        var ambiguous=Encoding.ASCII.GetString(input).Replace("0 0 20","endobj\n8 0 obj 20");
        Assert.Throws<InvalidDataException>(()=>PdfDocument.SalvageDamagedPages(Encoding.ASCII.GetBytes(ambiguous)));
    }

    [Fact]
    public void Pro25_combines_nested_parent_trees_languages_roles_and_classes_without_overwriting()
    {
        static PdfDocument Part(string language,string role,string mapped) => PdfDocument.Open(Encoding.ASCII.GetBytes($"""
            %PDF-1.7
            1 0 obj << /Type /Catalog /Lang ({language}) /StructTreeRoot 4 0 R /MarkInfo << /Marked true >> /Pages 2 0 R >> endobj
            2 0 obj << /Type /Pages /Kids [3 0 R] /Count 1 >> endobj
            3 0 obj << /Type /Page /StructParents 8 /Parent 2 0 R /MediaBox [0 0 300 200] >> endobj
            4 0 obj << /Type /StructTreeRoot /K 5 0 R /ParentTree << /Kids [<< /Nums [8 [7 0 R]] >>] >> /RoleMap << /{role} /{mapped} >> /ClassMap << /{role} << /O /Layout /SpaceAfter 8 >> >> >> endobj
            5 0 obj << /S /Document /K [6 0 R] /P 4 0 R >> endobj
            6 0 obj << /S /Sect /K [7 0 R] /P 5 0 R >> endobj
            7 0 obj << /S /{role} /C /{role} /K 0 /Pg 3 0 R /P 6 0 R >> endobj
            trailer << /Size 8 /Root 1 0 R >>
            %%EOF
            """));
        var first=Part("en","Lead","H1");
        var second=Part("es","Body","P");
        var output=first.MergeWith(second).SaveLinearized();
        var raw=Encoding.ASCII.GetString(output);
        Assert.Contains("/Lead /H1",raw);
        Assert.Contains("/Body /P",raw);
        Assert.Contains("/Lang <6573>",raw);
        Assert.Contains("/Lang <656E>",raw);
        Assert.Contains("/StructParents 1",raw);
        Assert.Equal(2,PdfDocument.Open(output).PageCount);
        Assert.Throws<NotSupportedException>(()=>first.MergeWith(Part("it","Lead","P")));
        Assert.Equal(1,first.PageCount);
    }

    [Fact]
    public void Pro26_key_identifier_envelope_and_ciphertext_coverage_use_the_selected_provider()
    {
        using var rsa=RSA.Create(2048);
        var request=new CertificateRequest("CN=Reader",rsa,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey,false));
        using var cert=request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1),DateTimeOffset.UtcNow.AddDays(1));
        using var card=new ProviderRsa(rsa);
        var doc=Sample();
        var encoded=doc.SaveForCertificates([cert],PdfPermissions.All,true);
        Assert.Equal(2,PdfDocument.OpenWithRecipientKey(encoded,cert,card).PageCount);
        var signed=doc.SignForCertificates([cert],(_,_)=>[48,0],useKeyIdentifier:true);
        var frozen=signed.ToArray();
        var review=Assert.Single(PdfDocument.ReviewRecipientSignatures(signed,cert,card));
        Assert.Equal("whole-file",review.Coverage);
        Assert.NotEqual("verified",review.Integrity);
        Assert.Equal(frozen,signed);
        Assert.Equal(2,card.Decryptions);
        Assert.Throws<NotSupportedException>(()=>PdfDocument.OpenWithRecipientKey(signed,cert,card));
    }

    [Fact]
    public async Task Pro27_invalid_language_and_pre_cancelled_native_recognition_never_spawn()
    {
        var preview=new PdfPreview(Sample().Save());
        var path=Path.GetFullPath("missing");
        Assert.Throws<ArgumentException>(()=>{ _=preview.RecognizeTesseractAsync("relative",path,["eng"],[]); });
        await Assert.ThrowsAsync<ArgumentException>(()=>preview.RecognizeTesseractAsync(path,path,["--help"],[]));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>preview.RecognizeTesseractAsync(path,path,["eng"],[],
            cancellation:new CancellationToken(true)));
    }

    [Fact]
    public void Pro29_nested_tags_cross_check_the_widget_and_reading_order()
    {
        var complex=PdfDocument.AccessibleContent2("Report","en",[[new("Sect",
            new("H1"){Line=new("Report",30,780,20)},
            new("L",new PdfAccessibleElement("LI",new("Lbl"){Line=new("1.",30,740)},new("LBody"){Line=new("Sales",50,740)})),
            new("Table",new("TR",new PdfAccessibleElement("TH"){Line=new("Totals",30,700),Columns=2}),
                new("TR",new("TH"){Line=new("Item",30,680)},new("TH"){Line=new("Count",180,680)}),
                new("TR",new("TD"){Line=new("Apples",30,660)},new("TD"){Line=new("42",180,660)})),
            new("Figure"){Label="Red square",Bounds=new(30,590,40,40),Image=new(1,1,[255,0,0],40)},
            new("P"){Line=new("Approved",60,550)},
            new("Form"){Label="Approved",CheckBox="approved",Bounds=new(30,545,16,16)})]],Face("Regular"));
        var doc=PdfDocument.Open(complex);
        Assert.Empty(doc.InspectProfile(PdfOutputProfile.Accessible2));
        Assert.Empty(PdfDocument.Open(doc.SaveLinearized()).InspectProfile(PdfOutputProfile.Accessible2));
        foreach (var (before,after,code) in new[]{("/ListNumbering","/ListNumberinX","ua2-list-numbering"),
            ("/Scope","/Xcope","ua2-table-scope"),("/Alt","/Xlt","ua2-alt"),("/TU ","/XX ","ua2-widget")})
        {
            var broken=Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(complex).Replace(before,after));
            Assert.Contains(new PdfFinding(code),PdfDocument.Open(broken).InspectProfile(PdfOutputProfile.Accessible2));
        }
    }

    [Fact]
    public void Pro30_compound_cascade_fractional_grid_and_ordered_list_keep_their_geometry()
    {
        var doc=PdfDocument.FromHtml("""
            <style>
                section > div.hot p.note.active { font-size:150% !important }
                #lead { font-size:8pt }
                .hot > p.note {color:#ff0000}
                .grid {display:grid; grid-template-columns: 2fr 1fr}
                li.hide { display:none }
            </style>
            <section><div class="hot"><p class="note active" id="lead" style="font-size:7pt">Target</p></div>
              <p class="note active">Other</p></section>
            <div class="grid"><span>Left</span><span>Right</span><span>Lower</span></div>
            <ol start="4"><li>Apple</li><li class="hide">Hidden</li><li>Pear</li></ol>
            """,[Face("Regular")],new(400,400,20));
        var words=new PdfPreview(doc.Save()).LayoutBlocks.SelectMany(b=>b.Words).ToArray();
        var target=Assert.Single(words,w=>w.Text=="Target");
        Assert.Equal(18,target.Style!.Size,1);
        Assert.True(target.Style.Rgb>0x800000);
        Assert.Equal(12,Assert.Single(words,w=>w.Text=="Other").Style!.Size,1);
        var right=Assert.Single(words,w=>w.Text=="Right");
        Assert.InRange(right.Box.Left,260,266);
        Assert.True(Assert.Single(words,w=>w.Text=="Lower").Box.Top>right.Box.Top);
        Assert.Contains("4. Apple",Text(doc.Save()));
        Assert.Contains("5. Pear",Text(doc.Save()));
        Assert.DoesNotContain("Hidden",Text(doc.Save()));
    }

    [Fact]
    public void Pro25_ua2_merge_shares_the_standard_namespace_and_renumbers_form_parents()
    {
        var font=Face("Regular");
        var source=PdfDocument.Open(PdfDocument.AccessibleContent2("Form","es",[[new("P"){Line=new("Pago",10,70)},
            new("Form"){Label="Pago",CheckBox="pago",Bounds=new(10,30,18,18)}]],font));
        var merged=PdfDocument.Open(source.MergeWith(source).SaveLinearized());
        Assert.Equal(2,merged.PageCount);
        Assert.Equal(1,Encoding.ASCII.GetString(merged.Save()).Split("/Type /Namespace").Length-1);
        Assert.Equal(new[]{new PdfFinding("profile-xmp"),new PdfFinding("ua-display-title")}.OrderBy(f=>f.Code),
            merged.InspectProfile(PdfOutputProfile.Accessible2).OrderBy(f=>f.Code));
    }
}
