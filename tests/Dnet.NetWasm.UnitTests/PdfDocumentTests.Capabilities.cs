using System.Text;
using Dnet.Docling;
using Dnet.Pdf;
using Dnet.Pdf.Rendering;

namespace Dnet.NetWasm.UnitTests;

public sealed partial class PdfDocumentTests
{
    [Fact]
    public void Linearized_namespaced_fields_remain_editable_and_the_original_is_unchanged()
    {
        var source=Sample();
        source.AddTextField(0,"name",new(10,30,120,20),"First");
        source.AddCheckBox(1,"paid",new(20,40,16,16),true);
        var merged=source.MergeWith(source,"other");
        var before=merged.Save();
        var output=merged.SaveLinearized();
        Assert.Equal(before,merged.Save());
        var copy=PdfDocument.Open(output);
        Assert.Equal(4,copy.PageCount);
        var changed=copy.FillFields(new Dictionary<string,string>{{"other.name","Second"}});
        var fields=DocumentConverter.Convert(changed,"result.pdf").Metadata;
        Assert.Equal("First",fields["form.name"]);
        Assert.Equal("Second",fields["form.other.name"]);
        Assert.Equal("Yes",fields["form.other.paid"]);
    }

    [Fact]
    public void Merged_bands_stay_together_with_repeated_headings_and_weighted_columns()
    {
        var face=Face("Regular");
        IReadOnlyList<IReadOnlyList<string>> rows=[
            ["Statement","",""],["Group","Item","Cost"],["Alpha","Tea","23"],["","Coffee","42"],
            ["Beta","Bread","14"],["","Honey","70"]];
        var table=new PdfFlowTable(rows){HeaderRows=2,ColumnWeights=[2,3,1],
            Spans=[(0,0,1,3),(2,0,2,1),(4,0,2,1)],
            Alignments=[PdfAlignment.Left,PdfAlignment.Left,PdfAlignment.Right]};
        PdfDocument Create(PdfFlowTable grid)=>PdfDocument.FlowRichText([face],[new([]){Table=grid}],new(300,120,12));
        var doc=Create(table);
        Assert.Equal(2,doc.PageCount);
        var preview=new PdfPreview(doc.Save());
        Assert.Equal(2,preview.FindWords("Statement").Count());
        Assert.Equal(2,preview.FindWords("Cost").Count());
        Assert.True(preview.FindWords("70").Single().Left>.85);
        Assert.Contains("Honey",Text(doc.Extract(1).Save()));
        Assert.Contains("Coffee",Text(doc.Extract(0).Save()));
        Assert.Throws<ArgumentException>(()=>Create(table with {Spans=[(2,0,2,1),(2,0,1,2)]}));
        Assert.Throws<ArgumentException>(()=>Create(table with {Spans=[(1,0,2,1)]}));
        Assert.Throws<ArgumentException>(()=>Create(table with {Spans=[(2,0,1,2)]}));
    }

    [Fact]
    public void Opposed_floats_restore_available_width_at_independent_heights()
    {
        var font=Face("Regular");
        var text=new PdfParagraph([new("One\nTwo\nThree\nFour",Size:10)]){
            Picture=new(1,1,[255,0,0],24),
            OppositePicture=new(1,2,[0,0,255,0,0,255],20,true)};
        var doc=PdfDocument.FlowRichText([font],[text],new(200,150,10));
        var preview=new PdfPreview(doc.Save());
        Assert.True(preview.FindWords("One").Single().Left>.17);
        Assert.True(preview.FindWords("Three").Single().Left<.1);
        var pixels=preview.Render(0).Pixels;
        Assert.Equal(0,pixels[(30*200+180)*4]);
        Assert.Equal(0,pixels[(15*200+15)*4+2]);
        Assert.Throws<ArgumentException>(()=>PdfDocument.FlowRichText([font],[text with {OppositePicture=text.Picture}]));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Compressed_xfa_rows_preserve_nested_bindings_and_other_packets(bool split)
    {
        const string template="""
            <template><subform name="order" layout="tb">
              <subform name="line" layout="tb"><occur min="1" max="4"/>
                <field name="units"><bind match="dataRef" ref="$.metrics.qty"/></field>
                <field name="price"><bind match="dataRef" ref="$.metrics.price"/></field>
                <field name="cost"><calculate><script>units * price</script></calculate></field>
              </subform>
            </subform></template>
            """;
        const string dataset="<datasets><data><order><line><metrics><qty>2</qty><price>3</price></metrics><cost>6</cost></line></order></data></datasets>";
        static string Stream(int id,string xml)
        {
            using var output=new MemoryStream();
            using (var z=new System.IO.Compression.ZLibStream(output,System.IO.Compression.CompressionLevel.Optimal,true))
                z.Write(Encoding.UTF8.GetBytes(xml));
            return $"{id} 0 obj << /Length {output.Length} /Filter /FlateDecode >> stream\n{Encoding.Latin1.GetString(output.ToArray())}\nendstream\nendobj\n";
        }
        var packet=split ? "[(template) 4 0 R (datasets) 5 0 R (config) 6 0 R]" : "4 0 R";
        var body=split ? Stream(4,template)+Stream(5,dataset)+Stream(6,"<config/>") :
            Stream(4,"<xdp>"+template+dataset+"</xdp>");
        var pdf=Encoding.Latin1.GetBytes("%PDF-1.7\n1 0 obj << /Type /Catalog /Pages 2 0 R /NeedsRendering true "+
            $"/AcroForm << /Fields [] /XFA {packet} >> >> endobj\n"+
            "2 0 obj << /Type /Pages /Count 1 /Kids [3 0 R] >> endobj\n"+
            "3 0 obj << /Type /Page /Parent 2 0 R /MediaBox [0 0 300 200] >> endobj\n"+body+
            "trailer << /Size 7 /Root 1 0 R >>\n%%EOF");
        var doc=PdfDocument.Open(pdf);
        var session=PdfDocument.Open(doc.SaveLinearized()).OpenXfaSession();
        session.ReplaceRows("line",[new Dictionary<string,string>{{"units","4"},{"price","7"}},
            new Dictionary<string,string>{{"units","5"},{"price","9"}}]);
        var saved=session.SaveDynamic();
        var xml=Encoding.Latin1.GetString(saved);
        Assert.Contains("<metrics><qty>5</qty><price>9</price></metrics><cost>45</cost>",xml);
        if (split)
        {
            Assert.Contains("<636F6E666967>",xml,StringComparison.OrdinalIgnoreCase);
            string config=Stream(6,"<config/>").Split("stream\n",2)[1].Split("\nendstream")[0];
            Assert.Contains(config,xml);
        }
        var view=PdfDocument.Open(saved).OpenXfaSession().Current;
        Assert.Equal(6,view.FieldNames.Count);
        Assert.Equal("28",DocumentConverter.Convert(view.Document.Save(),"test.pdf").Metadata[
            "form."+view.FieldNames["order[0].line[0].cost[0]"]]);
    }

    [Fact]
    public void Host_calculation_is_persisted_even_without_explicit_input_edits()
    {
        var job=PdfDocument.BeginXdpScripts(ScriptForm("this.rawValue = 50;"));
        Assert.NotNull(job.Pending);
        job.Accept("50");
        Assert.Null(job.Pending);
        Assert.Contains("<total>50</total>",Encoding.UTF8.GetString(job.SaveDynamic()));
    }

    [Fact]
    public void Damaged_tree_salvage_recovers_inherited_boxes_and_reports_lost_pages()
    {
        const string input="""
            %PDF-1.7
            2 0 obj << /Type /Pages /Kids [5 0 R 3 0 R 4 0 R 15 0 R] /Count 500 /MediaBox [0 0 300 210] /Rotate 90 >> endobj
            3 0 obj << /Type /Page /Contents 8 0 R >> endobj
            4 0 obj << /Type /Page /Resources 77 0 R >> endobj
            5 0 obj << /Type /Page /Rotate 0 /Contents 7 0 R >> endobj
            6 0 obj 3 endobj
            7 0 obj << /Length 6 0 R >> stream
            q Q
            endstream
            endobj
            8 0 obj << /Length 200 >> stream
            damaged
            """;
        var recovered=PdfDocument.SalvagePages(Encoding.ASCII.GetBytes(input));
        Assert.False(recovered.UsedPhysicalOrder);
        Assert.Equal(8,recovered.TruncatedStreamId);
        Assert.Equal([5],recovered.RecoveredObjectIds);
        Assert.Equal([3,4,15],recovered.OmittedObjectIds);
        var doc=PdfDocument.Open(recovered.Bytes);
        Assert.Equal(new PdfBox(0,0,300,210),doc.Page(0).MediaBox);
        Assert.Equal(0,doc.Page(0).Rotation);
        Assert.Equal(1,doc.PageCount);
        Assert.DoesNotContain("damaged",Encoding.ASCII.GetString(recovered.Bytes));
    }

    [Fact]
    public void Orphan_pages_require_opt_in_and_keep_only_page_artwork_in_file_order()
    {
        const string pages="""
            %PDF-1.7
            6 0 obj << /Type /Page /MediaBox [0 0 200 300] /Annots [42 0 R] >> endobj
            3 0 obj << /Type /Page /MediaBox [0 0 300 200] >> endobj

            """;
        byte[] input=Encoding.ASCII.GetBytes(pages+"xref\n0 4\n0000000000 65535 f\n");
        Assert.Throws<NotSupportedException>(()=>PdfDocument.SalvagePages(input));
        var result=PdfDocument.SalvagePages(input,true);
        Assert.True(result.UsedPhysicalOrder);
        Assert.Equal([6,3],result.RecoveredObjectIds);
        var doc=PdfDocument.Open(result.Bytes);
        Assert.Equal(200,doc.Page(0).MediaBox.Width);
        Assert.Equal(0,doc.AnnotationCount(0));
        foreach (string tail in new[]{"4 0 obj << /Unsafe << /ByteRange [] >> >> endobj",
            "4 0 obj << /Filter /Standard >> endobj","trailer << /Prev 17 >>",
            "trailer << /Encrypt 9 0 R >>","3 0 obj 0 endobj","xref\n1 0 obj 123 endobj",
            "trailer << /Size 7 >> garbage","%%EOF\n5 0 obj 1 endobj"})
            Assert.Throws<InvalidDataException>(()=>PdfDocument.SalvagePages(Encoding.ASCII.GetBytes(pages+tail),true));
    }

    [Fact]
    public void Salvage_keeps_logical_order_and_skips_unreferenced_orphans()
    {
        var doc=Sample();
        doc.MovePage(1,0);
        string raw=Encoding.Latin1.GetString(doc.Save());
        int marker=raw.IndexOf("xref\n",StringComparison.Ordinal);
        var damaged=Encoding.Latin1.GetBytes(raw[..marker]+
            "96 0 obj << /Type /Page /MediaBox [0 0 80 80] >> endobj\nxref\n0 9\ntrailer << /Size 97 >>\nstartxref\n0\n%%EOF");
        var result=PdfDocument.SalvagePages(damaged);
        Assert.False(result.UsedPhysicalOrder);
        Assert.Equal([96],result.OmittedObjectIds);
        var recovered=PdfDocument.Open(result.Bytes);
        Assert.Equal(2,recovered.PageCount);
        Assert.Contains("Café",Text(recovered.Extract(0).Save()));
        Assert.Contains("Informe",Text(recovered.Extract(1).Save()));
    }

    [Fact]
    public void Tall_row_continues_across_columns_without_repeating_short_cells()
    {
        string lines=string.Join("\n",Enumerable.Range(1,28).Select(n=>"Part"+n.ToString("D2")));
        var table=new PdfFlowTable([["Code","Parts"],["Batch",lines],["End","Done"]]);
        var doc=PdfDocument.FlowRichText([Face("Regular")],[new([]){Table=table}],new(350,128,12,2));
        var preview=new PdfPreview(doc.Save());
        Assert.True(doc.PageCount>=3);
        Assert.True(preview.FindWords("Code").Count()>=5);
        Assert.Single(preview.FindWords("Batch"));
        Assert.Single(preview.FindWords("Done"));
        for (int i=1;i<=28;i++) Assert.Single(preview.FindWords("Part"+i.ToString("D2")));
    }

    [Fact]
    public void Damaged_root_reference_uses_unique_tree_and_skips_missing_subtree()
    {
        var result=PdfDocument.SalvagePages("""
            %PDF-1.7
            1 0 obj << /Type /Catalog /Pages 40 0 R >> endobj
            2 0 obj << /Type /Pages /Kids [3 0 R 4 0 R] /MediaBox [0 0 300 210] >> endobj
            3 0 obj << /Type /Pages /Parent 2 0 R /Kids 21 0 R >> endobj
            4 0 obj << /Type /Page /Parent 2 0 R >> endobj
            """u8);
        Assert.Equal([3],result.OmittedObjectIds);
        Assert.Equal([4],result.RecoveredObjectIds);
        Assert.False(result.UsedPhysicalOrder);
    }

    [Theory]
    [InlineData("/Fields []")]
    [InlineData("/Fields [4 0 R 4 0 R]")]
    [InlineData("/Fields [4 0 R] /XFA [(template)]")]
    [InlineData("/Fields [4 0 R] /XFA 3 0 R")]
    public void Ambiguous_widget_or_packet_trees_do_not_linearize(string form)
    {
        var doc=PdfDocument.Open(Encoding.ASCII.GetBytes("%PDF-1.7\n"+
            $"1 0 obj << /Type /Catalog /AcroForm << {form} >> /Pages 2 0 R >> endobj\n"+
            "2 0 obj << /Type /Pages /Kids [3 0 R] /Count 1 >> endobj\n"+
            "3 0 obj << /Type /Page /Annots [4 0 R] /Parent 2 0 R /MediaBox [0 0 300 200] >> endobj\n"+
            "4 0 obj << /Subtype /Widget /FT /Tx /T (name) /P 3 0 R /Rect [20 20 80 40] >> endobj\n"+
            "trailer << /Size 5 /Root 1 0 R >>\n%%EOF"));
        Assert.Throws<NotSupportedException>(()=>doc.SaveLinearized());
    }
}
