using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Dnet.Docling;
using Dnet.Pdf;

namespace Dnet.NetWasm.UnitTests;

public sealed partial class PdfDocumentTests
{
    [Fact]
    public void Managed_engine_runs_authorized_AcroForm_events_and_rejects_bad_inputs()
    {
        var document=PdfDocument.Open(CompositionFixtures.OrderForm());
        var job=document.BeginAcroFormScripts(new Dictionary<string,string>{{"qty"," 10 "}});
        string? pending=job.Pending;
        Assert.Throws<UnauthorizedAccessException>(()=>PdfFormInterpreter.Step(job,(_,_,_)=>false));
        Assert.Equal(pending,job.Pending);
        Assert.Throws<OperationCanceledException>(()=>PdfFormInterpreter.Step(job,(_,_,_)=>true,new(true)));
        var events=new List<string>();
        while (job.Pending!=null)
            PdfFormInterpreter.Step(job,(source,target,activity)=>
            {
                events.Add(target+"."+activity);
                return source.Length>0;
            });
        Assert.Equal(["qty.Keystroke","qty.Validate","net.Calculate","invoice.Calculate","invoice.Format"],events);
        var data=job.Result.Save();
        Assert.Equal("1506.00",DocumentConverter.Convert(data,"result.pdf").Metadata["form.invoice"]);
        Assert.Contains(Convert.ToHexString("$1,506.00"u8),System.Text.Encoding.Latin1.GetString(data));
        var invalid=document.BeginAcroFormScripts(new Dictionary<string,string>{{"qty","100"}});
        PdfFormInterpreter.Step(invalid,(_,_,_)=>true);
        Assert.Throws<InvalidOperationException>(()=>PdfFormInterpreter.Step(invalid,(_,_,_)=>true));
        Assert.Throws<InvalidOperationException>(()=>invalid.Result);
    }

    [Fact]
    public void Managed_engine_runs_XFA_array_operations_and_preserves_dynamic_data()
    {
        var job=PdfDocument.BeginXdpScripts(ScriptForm("""
            const rates = [1,2,3].map(x=>x*Number(qty.rawValue));
            this.rawValue = rates.reduce((a,b)=>a+b);
            """),new Dictionary<string,string>{{"order[0].qty[0]","6"}});
        PdfFormInterpreter.Step(job,(_,target,activity)=>target=="order[0].total[0]" && activity=="calculate");
        Assert.Null(job.Pending);
        Assert.Contains("<total>36</total>",System.Text.Encoding.Latin1.GetString(job.SaveDynamic()));
        var fields=DocumentConverter.Convert(job.Result.Document.Save(),"xfa.pdf").Metadata;
        Assert.Equal("36",fields["form."+job.Result.FieldNames["order[0].total[0]"]]);
    }

    [Fact]
    public void Script_replay_requires_approval_of_each_forward_reference_and_preserves_indexed_instances()
    {
        const string template="""
            <template><subform name="order" layout="tb">
              <subform name="row" layout="tb"><occur min="0" max="-1"/><field name="qty"/></subform>
              <field name="total"><calculate><script contentType="application/javascript">
                this.rawValue = Number(net.rawValue) + 1;
              </script></calculate></field>
              <field name="net"><calculate><script contentType="application/javascript">
                this.rawValue = xfa.resolveNodes("order.row[*].qty").map(x=>Number(x.rawValue)).reduce((a,b)=>a+b,0);
              </script></calculate></field>
            </subform></template>
            """;
        var job=PdfDocument.BeginXfaPacketScripts(System.Text.Encoding.UTF8.GetBytes(template),"""
            <datasets><data><order><row><qty>2</qty></row><row><qty>4</qty></row><total>0</total><net>0</net></order></data></datasets>
            """u8,new Dictionary<string,string>{{"order[0].row[1].qty[0]","7"}});
        var calls=new List<string>();
        while (job.Pending!=null) PdfFormInterpreter.Step(job,(_,target,_)=>{calls.Add(target);return true;});
        Assert.Equal(["order[0].total[0]","order[0].net[0]","order[0].total[0]"],calls);
        Assert.Contains("<total>10</total><net>9</net>",System.Text.Encoding.Latin1.GetString(job.SaveDynamic()));
    }

    [Fact]
    public void Archive_requests_bind_evidence_order_and_the_new_field_to_a_stable_imprint()
    {
        var doc=new PdfDocument();
        doc.AddPage();
        var original=PdfDocument.AppendSignature(doc.Save(),"approval",(_,_)=>[0x30,0x00]);
        var evidence=new PdfDssEvidence([[0x30,0x00]],[],[]);
        var request=PdfDocument.CreateArchiveTimestampRequest(original,"seal1",evidence);
        Assert.Equal(request,PdfDocument.CreateArchiveTimestampRequest(original,"seal1",evidence));
        Assert.NotEqual(request,PdfDocument.CreateArchiveTimestampRequest(original,"seal2",evidence));
        Assert.NotEqual(request,PdfDocument.CreateArchiveTimestampRequest(original,"seal1",new([],[],[])));
        Assert.Throws<ArgumentException>(()=>PdfDocument.CreateArchiveTimestampRequest(original,"approval",evidence));
        Assert.Throws<InvalidOperationException>(()=>PdfDocument.CreateArchiveTimestampRequest(doc.Save(),"seal",evidence));
    }

    [Theory]
    [InlineData("this.rawValue = typeof System === 'undefined' ? eval('1') : 3;")]
    [InlineData("this.rawValue = fetch('https://example.invalid');")]
    [InlineData("this.rawValue = new Function('return 42')();")]
    public void Managed_engine_has_no_CLR_network_or_runtime_code_generation(string source)
    {
        var job=PdfDocument.BeginXdpScripts(ScriptForm(source));
        Assert.Throws<InvalidOperationException>(()=>PdfFormInterpreter.Step(job,(_,_,_)=>true));
        Assert.Throws<InvalidOperationException>(()=>job.Result);
    }

    [Fact]
    public void Pfx_and_nonexportable_provider_keys_open_only_their_own_unrestricted_copy()
    {
        using var key=RSA.Create(2048);
        var request=new CertificateRequest("CN=Test",key,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyEncipherment,true));
        using var certificate=request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1),DateTimeOffset.UtcNow.AddDays(1));
        using var publicOnly=X509CertificateLoader.LoadCertificate(certificate.RawData);
        var doc=new PdfDocument();
        doc.AddPage();
        doc.AddText(0,"Private copy",10,50);
        var bytes=doc.SaveForCertificates([publicOnly]);
        var pfx=certificate.ExportPkcs12(Pkcs12ExportPbeParameters.Pbes2Aes256Sha256,"temporary");
        Assert.ThrowsAny<CryptographicException>(()=>PdfDocument.OpenWithRecipientPfx(bytes,pfx,"wrong"));
        var opened=PdfDocument.OpenWithRecipientPfx(bytes,pfx,"temporary");
        Assert.Contains("Private copy",DocumentConverter.Convert(opened.Save(),"opened.pdf").ToMarkdown());
        using var card=new ProviderRsa(key);
        Assert.Equal(1,PdfDocument.OpenWithRecipientKey(bytes,publicOnly,card).PageCount);
        Assert.Equal(1,card.Decryptions);
        var restricted=doc.SaveForCertificates([publicOnly],PdfPermissions.Fill);
        Assert.Throws<System.Security.SecurityException>(()=>PdfDocument.OpenWithRecipientKey(restricted,publicOnly,card));
        using var wrong=RSA.Create(2048);
        Assert.ThrowsAny<CryptographicException>(()=>PdfDocument.OpenWithRecipientKey(bytes,publicOnly,wrong));
        CryptographicOperations.ZeroMemory(pfx);
    }

    // Only the provider has access to private parameters.
    private sealed class ProviderRsa(RSA inner) : RSA
    {
        public int Decryptions { get; private set; }
        public override int KeySize { get=>inner.KeySize; set=>throw new NotSupportedException(); }
        public override RSAParameters ExportParameters(bool includePrivateParameters) =>
            includePrivateParameters ? throw new NotSupportedException() : inner.ExportParameters(false);
        public override void ImportParameters(RSAParameters parameters)=>throw new NotSupportedException();
        public override byte[] Decrypt(byte[] data,RSAEncryptionPadding padding)
        {
            Assert.Equal(RSAEncryptionPadding.OaepSHA256,padding);
            Decryptions++;
            return inner.Decrypt(data,padding);
        }
    }
}
