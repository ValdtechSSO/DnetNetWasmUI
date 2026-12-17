using System.Text;
using Dnet.Docling;
using Dnet.Pdf;
using Dnet.Pdf.Rendering;

namespace Dnet.NetWasm.UnitTests;

public sealed partial class PdfDocumentTests
{
    [Theory]
    [InlineData("owner")]
    [InlineData("reader")]
    public void Password_open_creates_a_fresh_base_for_edits_and_reencryption(string password)
    {
        var doc=Sample();
        doc.AddTextField(0,"office",new(15,25,100,24),"Sevilla");
        var encrypted=doc.SaveEncrypted("reader","owner");
        var before=encrypted.ToArray();
        var opened=PdfDocument.OpenEncrypted(encrypted,password);
        Assert.Equal(before,encrypted);
        Assert.Equal(1,opened.RevisionCount);
        Assert.Equal(1,opened.ReplaceOccurrences(0,"123","456"));
        var plain=opened.Save(PdfSaveMode.Incremental);
        Assert.DoesNotContain("/Encrypt",Encoding.Latin1.GetString(plain));
        Assert.Contains("456",Text(plain));
        Assert.Contains("Sevilla",opened.ExportXfdf());
        var protectedAgain=opened.SaveEncrypted("next","admin");
        Assert.Throws<UnauthorizedAccessException>(()=>PdfDocument.OpenEncrypted(protectedAgain,password));
        Assert.Contains("456",Text(PdfDocument.OpenEncrypted(protectedAgain,"next").Save()));
        Assert.Throws<InvalidDataException>(()=>PdfDocument.OpenEncrypted(plain,password));
    }

    [Fact]
    public void In_place_matches_cross_adjacent_show_operators_but_stop_at_positioning_and_text_boundaries()
    {
        var doc=PdfDocument.Open(CompositionFixtures.RegionPage());
        Assert.Equal(0,doc.ReplaceOccurrences(0,"ValueSECRET","No"));
        Assert.Equal(1,doc.ReplaceOccurrences(0,"OLD Value","New"));
        string raw=Encoding.Latin1.GetString(doc.Save());
        Assert.Contains("-20",raw);
        Assert.Contains("New",Text(doc.Save()));
        Assert.Contains("SECRET",Text(doc.Save()));
    }

    [Fact]
    public void Paragraph_reflow_replaces_multiple_text_objects_without_moving_surrounding_content()
    {
        var preview=new PdfPreview(CompositionFixtures.RegionPage());
        var blocks=preview.LayoutBlocks.Select((b,i)=>(b,i)).Where(x=>x.b.Words.Any(w=>w.Box.Top<70)).Select(x=>x.i).ToArray();
        Assert.NotEmpty(blocks);
        var copy=preview.RewriteParagraph(blocks,new(18,16,220,110),"Revisión de Αθήνα con varias palabras y otra línea",
            Face("Regular"),fontSize:14);
        var bytes=copy.Save();
        var text=Text(bytes);
        Assert.Contains("Αθήνα",text);
        Assert.DoesNotContain("SECRET",text);
        Assert.DoesNotContain("OLD",text);
        var read=new PdfPreview(bytes);
        Assert.True(read.FindWords("otra").Single().Top>read.FindWords("Revisión").Single().Top);
        Assert.Equal(preview.FindWords("KEEP").Single().Top,read.FindWords("KEEP").Single().Top,3);
        Assert.Throws<InvalidOperationException>(()=>preview.RewriteParagraph(blocks,new(10,10,20,20),"Overflow",Face("Regular")));
        Assert.Throws<InvalidOperationException>(()=>preview.RewriteParagraph(blocks,new(10,10,230,150),"Overlap",Face("Regular")));
        Assert.Single(preview.FindWords("SECRET"));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void Redaction_drops_source_data_and_keeps_unrelated_text_and_paths(int angle)
    {
        var doc=PdfDocument.Open(CompositionFixtures.RegionPage());
        doc.RotatePage(0,angle);
        doc.Attach("private.txt","SECRET"u8);
        var preview=new PdfPreview(doc.Save());
        var hit=preview.FindWords("SECRET").Single();
        var output=preview.RedactWords([hit],Face("Regular"));
        Assert.Empty(output.RasterizedPages);
        var raw=Encoding.Latin1.GetString(output.Content);
        Assert.DoesNotContain("/EmbeddedFile",raw);
        Assert.DoesNotContain("/Image",raw);
        Assert.DoesNotContain("SECRET",raw);
        Assert.DoesNotContain("005300450043005200450054",raw);
        Assert.DoesNotContain("SECRET",Text(output.Content));
        Assert.Contains("KEEP",Text(output.Content));
        var after=new PdfPreview(output.Content).Render(0,2);
        var rect=hit.Bounds(after.Width,after.Height);
        Assert.Equal(0,after.Pixels[((rect.Y+rect.Height/2)*after.Width+rect.X+rect.Width/2)*4]);
        Assert.Throws<ArgumentException>(()=>preview.RedactWords([hit with { Text="other" }],Face("Regular")));
        Assert.Throws<OperationCanceledException>(()=>preview.RedactWords([hit],Face("Regular"),cancellation:new(true)));
    }

    [Fact]
    public void Complex_redaction_rasterizes_only_the_image_page()
    {
        var doc=Sample();
        doc.AddImage(1,new(10,15,50,45),1,1,[255,0,0]);
        var preview=new PdfPreview(doc.Save());
        var result=preview.RedactWords(preview.FindWords("Café"),Face("Regular"));
        Assert.Equal(new[]{1},result.RasterizedPages);
        Assert.Contains("Informe",Text(result.Content));
        Assert.DoesNotContain("Café",Text(result.Content));
    }

    [Fact]
    public void Namespaced_merge_isolates_nested_form_values_and_aliases()
    {
        var a=PdfDocument.Open(CompositionFixtures.MissingAppearances(name:"First"));
        var b=PdfDocument.Open(CompositionFixtures.MissingAppearances(name:"Second"));
        var merged=a.MergeWith(b,"billing");
        var bytes=merged.Save();
        var values=DocumentConverter.Convert(bytes,"merged.pdf").Metadata;
        Assert.Equal("First",values["form.customer"]);
        Assert.Equal("Second",values["form.billing.customer"]);
        Assert.Equal("MAD",values["form.billing.office"]);
        Assert.Contains("/Merge1",Encoding.Latin1.GetString(bytes));
        var edited=merged.FillFields(new Dictionary<string,string>{{"billing.customer","New"}});
        var updated=DocumentConverter.Convert(edited,"new.pdf").Metadata;
        Assert.Equal("First",updated["form.customer"]);
        Assert.Equal("New",updated["form.billing.customer"]);
        Assert.Contains("New",Text(PdfDocument.Open(edited).CopyForViewing().Save()));
        Assert.Throws<ArgumentException>(()=>merged.MergeWith(b,"billing"));
        Assert.Equal(bytes,merged.Save());
        Assert.Equal(1,b.PageCount);
    }

    [Fact]
    public void Tagged_merge_reindexes_both_parent_trees_and_layer_merge_retains_both_groups()
    {
        var a=PdfDocument.TaggedText("One","en",[[new("First",10,70)]]);
        var b=PdfDocument.TaggedText("Two","en",[[new("Second",10,70)],[new("Third",10,70)]]);
        var doc=PdfDocument.Open(a.MergeWith(b).Save());
        Assert.Equal(3,doc.PageCount);
        var subset=doc.Extract(2,0).Save();
        Assert.Contains("Third",Text(subset));
        Assert.Contains("First",Text(subset));
        Assert.DoesNotContain("Second",Text(subset));
        Assert.Throws<NotSupportedException>(()=>a.MergeWith(Sample()));
        var layers=PdfDocument.Open(CompositionFixtures.OptionalLayer());
        var merged=layers.MergeWith(layers);
        Assert.Equal(2,merged.PageCount);
        Assert.Equal(2,Encoding.Latin1.GetString(merged.Save()).Split("/Type /OCG").Length-1);
        Assert.Equal(1,layers.PageCount);
    }

    [Fact]
    public void Visible_approval_checks_area_before_signing_and_rejects_an_invalid_fingerprint()
    {
        var bytes=Sample().Save();
        bool called=false;
        PdfCmsSigner issue=(_,_)=>{ called=true; return [48,0]; };
        Assert.Throws<ArgumentException>(()=>PdfDocument.AppendVerifiedSignature(bytes,"approval",issue,"invalid",[],[]));
        Assert.Throws<ArgumentException>(()=>PdfDocument.AppendVerifiedSignature(bytes,"approval",issue,new string('0',64),
            [[1]],[],new(0,new(12,12,1,1),"Caption")));
        Assert.False(called);
    }
}
