using System.Security;
using System.Text;
using Dnet.Pdf;
using Dnet.Pdf.Rendering;

namespace Dnet.NetWasm.UnitTests;

public sealed partial class PdfDocumentTests
{
    [Fact]
    public void Full_stream_edit_copies_large_payload_in_bounded_memory_and_reopens()
    {
        static FileStream Temporary() => new(Path.Combine(Path.GetTempPath(),Path.GetRandomFileName()),
            FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,32768,FileOptions.DeleteOnClose);
        using var source=Temporary();
        using var target=Temporary();
        const int length=130*1024*1024;
        source.Write("skip%PDF-1.7\n1 0 obj << /Type /Catalog /Pages 2 0 R /Data 4 0 R >> endobj\n"u8);
        source.Write("2 0 obj << /Type /Pages /Count 1 /Kids [3 0 R] >> endobj\n"u8);
        source.Write("3 0 obj << /Type /Page /Parent 2 0 R /MediaBox [0 0 300 200] >> endobj\n"u8);
        source.Write(Encoding.ASCII.GetBytes($"4 0 obj << /Length {length} >> stream\n"));
        source.Position+=length-4;
        source.Write("TAIL\nendstream\nendobj\ntrailer << /Size 5 /Root 1 0 R >>\n%%EOF\n"u8);
        source.Position=4;
        long before=GC.GetAllocatedBytesForCurrentThread();
        PdfDocument? borrowed=null;
        PdfDocument.EditLarge(source,target,doc=>
        {
            borrowed=doc;
            doc.AddText(0,"Revised",20,80);
            doc.AddPage();
            doc.SetProperties(new("Large file"));
        });
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread()-before,0,8*1024*1024);
        Assert.Throws<ObjectDisposedException>(()=>borrowed!.Save());
        Assert.Equal(4,source.Position);
        Assert.True(target.Length>length);
        target.Position=target.Length-2048;
        var tail=new byte[2048];
        target.ReadExactly(tail);
        Assert.Contains("TAIL\nendstream",Encoding.Latin1.GetString(tail));
        target.Position=0;
        var selected=PdfDocument.ExtractPages(target,[0,1]);
        Assert.Equal(2,selected.PageCount);
        Assert.Contains("Revised",Text(selected.Save()));
        target.Position=0;
        Assert.Throws<InvalidDataException>(()=>PdfDocument.Open(target));
        using var incremental=Temporary();
        long allocated=GC.GetAllocatedBytesForCurrentThread();
        PdfDocument.EditLarge(target,incremental,d=>d.AddPage(),PdfSaveMode.Incremental);
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread()-allocated,0,8*1024*1024);
        Assert.True(incremental.Length>target.Length);
        incremental.Position=0;
        var full=PdfDocument.Open(incremental,132*1024*1024);
        Assert.Equal(2,full.RevisionCount);
        Assert.Equal(3,full.PageCount);
        full.AddText(1,"Ordinary",10,40);
        full.Save(Stream.Null);
        Assert.Throws<ArgumentException>(()=>PdfDocument.EditLarge(source,source,_=>{}));
        Assert.Throws<OperationCanceledException>(()=>PdfDocument.EditLarge(source,Stream.Null,_=>{},new(true)));
    }

    [Fact]
    public void Nested_repeat_rebinds_inputs_and_recomputes_two_levels_atomically()
    {
        var session=PdfDocument.OpenXdpSession("""
            <xdp><template><subform name="order" layout="tb">
              <subform name="section" layout="tb"><occur min="1" max="4"/>
                <subform name="row" layout="tb"><occur min="1" max="4"/>
                  <field name="qty"><bind match="dataRef" ref="$.units"/></field>
                  <field name="cost"><calculate><script>Round(qty * 2.5, 2)</script></calculate></field>
                </subform>
              </subform>
              <field name="total"><calculate><script>Sum($form.order.section[*].row[*].cost)</script></calculate></field>
            </subform></template>
            <datasets><data><order><section><row><units>2</units><cost>5</cost></row></section>
              <section><row><units>4</units><cost>10</cost></row></section><total>15</total></order></data></datasets></xdp>
            """u8);
        static IReadOnlyDictionary<string,string> Row(string n)=>new Dictionary<string,string>{{"qty",n}};
        session.ReplaceRows("section[1].row",[Row("6"),Row("8")]);
        var bytes=session.SaveDynamic();
        string data=Encoding.UTF8.GetString(bytes);
        Assert.Contains("<units>6</units>",data);
        Assert.Contains("<total>40</total>",data);
        Assert.Equal(7,PdfDocument.Open(bytes).OpenXfaSession().Current.FieldNames.Count);
        Assert.Throws<ArgumentOutOfRangeException>(()=>session.ReplaceRows("section[9].row",[Row("7")]));
        Assert.Equal(bytes,session.SaveDynamic());
    }

    [Fact]
    public void Restricted_password_requires_owner_for_editing_and_copying()
    {
        byte[] bytes=Sample().SaveEncrypted("reader","manager",PdfPermissions.Print|PdfPermissions.Fill);
        Assert.Throws<SecurityException>(()=>PdfDocument.OpenEncrypted(bytes,"reader"));
        Assert.Throws<SecurityException>(()=>Dnet.Docling.DocumentConverter.ConvertProtectedPdf(bytes,"x.pdf","reader"));
        Assert.Equal(2,PdfDocument.OpenEncrypted(bytes,"manager").PageCount);
        Assert.Throws<ArgumentOutOfRangeException>(()=>Sample().SaveEncrypted("reader","manager",(PdfPermissions)1));
    }

    [Fact]
    public void Drawing_appearances_and_slanted_quads_survive_incremental_save()
    {
        var doc=PdfDocument.Open(Sample().Save());
        doc.AddInk(0,[new(10,10),new(60,40),new(80,30)],0xff0000,4);
        doc.AddPolygon(0,[new(90,20),new(100,50),new(140,10)],0x00ff00);
        doc.AddQuadHighlight(0,[new(10,100),new(90,110),new(92,94),new(12,84)],0xffff00);
        doc.AddImageStamp(0,new(160,20,40,40),1,1,[0,0,255],"Reviewed");
        Assert.Throws<ArgumentException>(()=>doc.AddQuadHighlight(0,[new(1,1),new(2,1),new(1,2),new(2,2)],1));
        byte[] output=doc.Save(PdfSaveMode.Incremental);
        Assert.Equal(4,PdfDocument.Open(output).AnnotationCount(0));
        Assert.Contains("/InkList",Encoding.Latin1.GetString(output));
        var page=new PdfPreview(output).Render(0);
        Assert.Equal(0,page.Pixels[(160*300+180)*4]);
    }

    [Fact]
    public void Mixed_flow_wraps_beside_picture_then_repeats_table_heading()
    {
        var font=Face("Regular");
        var rows=Enumerable.Range(0,20).Select(i=>(IReadOnlyList<string>)[i==0?"Units":"Row"+i,"42"]).ToArray();
        var doc=PdfDocument.FlowRichText([font],[
            new([new("First line\nSecond line\nThird line\nFourth line",Size:10)])
                {Picture=new(1,1,[255,0,0],32)},
            new([]){Table=new(rows)}
        ],new(210,160,12));
        var preview=new PdfPreview(doc.Save());
        Assert.True(doc.PageCount>=3);
        Assert.True(preview.FindWords("First").Single().Left>.2);
        Assert.True(preview.FindWords("Fourth").Single().Left<.1);
        Assert.True(preview.FindWords("Units").Count()>=2);
        Assert.Single(preview.FindWords("Row19"));
        var rebuilt=preview.ReflowLayout(font,options:new(260,240,12){RecoverGraphics=true});
        Assert.Contains("/Subtype /Image",Encoding.Latin1.GetString(rebuilt.Save()));
        Assert.Contains("Row19",Text(rebuilt.Save()));
    }

    [Fact]
    public void Multilingual_ocr_uses_two_faces_and_keeps_logical_reading_order()
    {
        var roboto=File.ReadAllBytes(Path.Combine(LocalizationTests.FindRoot(),"src/Dnet.Image/Roboto-Regular.ttf"));
        var preview=new PdfPreview(Sample().Save());
        const string line="Invoice שלום 42";
        var bytes=preview.SearchableMultilingualDocument((_,_,_)=>[new(line,new(10,20,120,16))],[roboto,Face("Regular")]);
        Assert.Equal(2,Encoding.Latin1.GetString(bytes).Split("/FontFile2").Length-1);
        Assert.Contains(line,Text(bytes));
        var ocr=preview.BeginMultilingualOcr([roboto,Face("Regular")]);
        foreach (var word in new[]{"שלום","Αθήνα"})
        {
            ocr.NextPng();
            Assert.Equal(1,ocr.AcceptTsv($"5\t1\t1\t1\t1\t1\t10\t10\t75\t20\t87\t{word}"));
        }
        Assert.Contains("Αθήνα",Text(ocr.Finish()));
    }

    [Fact]
    public void Recovery_skips_stream_payloads_and_rejects_ambiguous_catalogs()
    {
        var doc=Sample();
        doc.Attach("false.txt","endobj 99 0 obj << /Type /Catalog >> endobj"u8);
        byte[] bytes=doc.Save();
        int cutoff=bytes.AsSpan().IndexOf("xref\n"u8);
        var recovered=PdfDocument.Open(PdfDocument.RecoverMissingTrailer(bytes.AsSpan(0,cutoff)));
        Assert.Equal(2,recovered.PageCount);
        Assert.Single(recovered.Attachments());
        int trailer=bytes.AsSpan().IndexOf("trailer"u8);
        Assert.Equal(2,PdfDocument.Open(PdfDocument.RecoverMissingTrailer(bytes.AsSpan(0,trailer))).PageCount);
        byte[] extra=[..bytes.AsSpan(0,trailer),.."77 0 obj << /Type /Catalog >> endobj"u8];
        Assert.Throws<InvalidDataException>(()=>PdfDocument.RecoverMissingTrailer(extra));
        byte[] ambiguous=[..bytes.AsSpan(0,cutoff),.."77 0 obj << /Type /Catalog >> endobj\n"u8];
        Assert.Throws<InvalidDataException>(()=>PdfDocument.RecoverMissingTrailer(ambiguous));
        Assert.Throws<InvalidDataException>(()=>PdfDocument.RecoverMissingTrailer(bytes));
    }

    [Fact]
    public void Dossier_merge_rebases_labels_bookmarks_and_keeps_both_payloads()
    {
        var left=Sample();
        var right=Sample();
        left.SetPageLabels([new(0,PdfLabelStyle.RomanLower)]);
        left.SetOutline([new("Left",1)]);
        right.SetOutline([new("Right",0),new("Detail",1,1)]);
        left.Attach("first.txt","A"u8);
        right.Attach("second.txt","B"u8);
        var merged=PdfDocument.Open(left.MergeDossiers(right).Save());
        Assert.Equal(["i","ii","1","2"],merged.PageLabels());
        Assert.Equal([1,2,3],merged.ReadOutline().Select(item=>item.PageIndex));
        Assert.Equal("B"u8.ToArray(),merged.ReadAttachment("second.txt"));
        Assert.Equal(2,merged.Attachments().Count);
        right.Attach("first.txt","C"u8);
        Assert.Throws<ArgumentException>(()=>left.MergeDossiers(right));
        Assert.Equal(2,left.PageCount);
    }

    [Theory]
    [InlineData("image-extensions/fixtures/compat/420.jpg","DCTDecode",39,37)]
    [InlineData("docling/fixtures/jpeg2000/rgb.jp2","JPXDecode",17,12)]
    public void Compact_shares_identical_encoded_images_but_keeps_distinct_masks(string file,string filter,int w,int h)
    {
        var image=File.ReadAllBytes(Path.Combine(LocalizationTests.FindRoot(),"tools/e2e",file));
        string Image(int id,int mask) => $"{id} 0 obj << /Type /XObject /Subtype /Image /ColorSpace /DeviceRGB /Width {w} /Height {h} "+
            $"/BitsPerComponent 8 /SMask {mask} 0 R /Filter /{filter} /Length {image.Length} >> stream\n{Encoding.Latin1.GetString(image)}\nendstream\nendobj\n";
        string Mask(int id,char value)=> $"{id} 0 obj << /Type /XObject /Subtype /Image /ColorSpace /DeviceGray /Width 1 /Height 1 /BitsPerComponent 8 /Length 1 >> stream\n{value}\nendstream\nendobj\n";
        var bytes=Encoding.Latin1.GetBytes("%PDF-1.7\n1 0 obj << /Type /Catalog /Pages 2 0 R >> endobj\n"+
            "2 0 obj << /Type /Pages /Kids [3 0 R] /Count 1 >> endobj\n"+
            "3 0 obj << /Type /Page /Parent 2 0 R /Resources << /XObject << /A 4 0 R /B 5 0 R /C 6 0 R >> >> /MediaBox [0 0 200 200] >> endobj\n"+
            Image(4,7)+Image(5,7)+Image(6,8)+Mask(7,'a')+Mask(8,'b')+"trailer << /Size 9 /Root 1 0 R >>\n%%EOF");
        var optimized=PdfDocument.Open(bytes).OptimizePhotographs(8,70);
        Assert.Equal(3,optimized.Resized);
        string raw=Encoding.Latin1.GetString(optimized.Bytes);
        Assert.Equal(2,raw.Split("/SMask").Length-1);
        Assert.DoesNotContain("/JPXDecode",raw);
        Assert.Equal(2,raw.Split("/DCTDecode").Length-1);
        var result=PdfDocument.Open(bytes).Save(PdfSaveMode.Compact);
        Assert.Equal(2,Encoding.Latin1.GetString(result).Split("/"+filter).Length-1);
        Assert.Equal(1,PdfDocument.Open(result).PageCount);
    }

    [Fact]
    public void Independent_validation_rejects_wrong_profile_partial_and_changed_evidence()
    {
        byte[] bytes=Sample().Save();
        const string report="""{"engine":"BentoPDF Kura Engine 1.4.1","ok":true,"mode":"check","level":"x4","issues":[],"findings":0,"compliant":true}""";
        PdfProfileResult Check(string input) => PdfDocument.ValidateProfile(bytes,PdfOutputProfile.PrintX4,(_,_)=>input);
        var result=Check(report);
        Assert.False(result.Passed);
        Assert.NotEmpty(result.InternalFindings);
        Assert.Empty(result.ExternalIssues);
        Assert.Throws<InvalidDataException>(()=>Check("""{"level":"x3","""+report[1..]));
        Assert.Throws<InvalidDataException>(()=>Check(report.Replace("x4","x3",StringComparison.Ordinal)));
        Assert.Throws<InvalidDataException>(()=>Check(report.Replace(":0",":1",StringComparison.Ordinal)));
        Assert.Throws<InvalidDataException>(()=>PdfDocument.ValidateProfile(bytes,PdfOutputProfile.Accessible1,(_,_)=>"<report/>"));
        Assert.Throws<InvalidDataException>(()=>PdfDocument.ValidateProfile(bytes,PdfOutputProfile.PrintX4,(snapshot,_)=>
        {
            System.Runtime.InteropServices.MemoryMarshal.AsMemory(snapshot).Span[0]=0;
            return report;
        }));
        Assert.Equal((byte)'%',bytes[0]);
    }

    [Fact]
    public void Pinned_timestamp_requires_both_paths_and_positive_revocation()
    {
        string signer=new('a',64),tsa=new('b',64);
        var review=new PdfSignatureReview("Sig","whole-file",100,"verified",signer,"trusted","good",
            "verified","trusted","good",null){TimestampCertificateSha256=tsa};
        Assert.True(review.MatchesTrustPolicy(signer,tsa));
        Assert.False(review.MatchesTrustPolicy(tsa,signer));
        Assert.False((review with {TimestampRevocation="unknown"}).MatchesTrustPolicy(signer,tsa));
        Assert.False((review with {Coverage="partial"}).MatchesTrustPolicy(signer,tsa));
        Assert.False((review with {TimestampChain=null}).MatchesTrustPolicy(signer,tsa));
    }
}
