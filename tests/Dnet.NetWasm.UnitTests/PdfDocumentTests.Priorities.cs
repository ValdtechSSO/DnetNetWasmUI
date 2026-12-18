using System.Text;
using Dnet.Docling;
using Dnet.Pdf;
using Dnet.Pdf.Rendering;

namespace Dnet.NetWasm.UnitTests;

public sealed partial class PdfDocumentTests
{
    [Fact]
    public void Pro17_recovers_both_floats_and_reflows_cell_edits_without_mutating_source()
    {
        var font=Face("Regular");
        var doc=PdfDocument.FlowRichText([font],[
            new([new("Seed",Size:11)]){Picture=new(1,1,[255,0,0],32),OppositePicture=new(1,1,[0,0,255],30,true)},
            new([]){Table=new([["Name","Total"],["Pears","42"],["Plums","12"]])}
        ],new(230,260,12));
        var preview=new PdfPreview(doc.Save());
        int block=preview.LayoutBlocks.ToList().FindIndex(b=>b.Text.Contains("Seed"));
        int grid=preview.LayoutBlocks.ToList().FindIndex(b=>b.Rows.Count>=3);
        Assert.True(grid>=0,string.Join("|",preview.LayoutBlocks.Select(b=>b.Kind+" "+b.Text)));
        var output=preview.ReflowEditedLayout(font,new(230,155,12),
            new Dictionary<int,string>{{block,"Changed "+string.Join(" ",Enumerable.Repeat("description",35))}},
            new Dictionary<(int,int,int),string>{{(grid,1,1),"67"}});
        var result=new PdfPreview(output.Save());
        Assert.True(output.PageCount>1);
        Assert.True(result.FindWords("Changed").Single().Left>.2);
        Assert.Equal(2,result.LayoutBlocks.Count(b=>b.Kind==BlockKind.Picture));
        Assert.Contains(result.LayoutBlocks,b=>b.Rows.Any(r=>r.Contains("67")));
        Assert.Equal("42",preview.LayoutBlocks[grid].Rows[1][1]);
        Assert.Throws<ArgumentException>(()=>preview.ReflowEditedLayout(font,new(),
            cells:new Dictionary<(int,int,int),string>{{(grid,50,0),"bad"}}));
    }

    [Theory]
    [InlineData(true,0)]
    [InlineData(false,127)]
    public void Pro18_knockout_distinguishes_alpha_shape_from_opacity(bool shape,int green)
    {
        const string page="/Group Do";
        const string content="1 0 0 rg 0 0 40 40 re f q /Half gs 0 0 1 rg 0 0 40 40 re f Q";
        var source=Encoding.ASCII.GetBytes($"""
            %PDF-1.6
            1 0 obj << /Type /Catalog /Pages 2 0 R >> endobj
            2 0 obj << /Type /Pages /Count 1 /Kids [3 0 R] >> endobj
            3 0 obj << /Type /Page /Parent 2 0 R /MediaBox [0 0 40 40] /Contents 4 0 R /Resources << /XObject << /Group 5 0 R >> >> >> endobj
            4 0 obj << /Length {page.Length} >> stream
            {page}
            endstream endobj
            5 0 obj << /Subtype /Form /Group << /S /Transparency /I true /K true >> /BBox [0 0 40 40]
              /Resources << /ExtGState << /Half << /ca .5 /AIS {(shape?"true":"false")} >> >> >> /Length {content.Length} >> stream
            {content}
            endstream endobj
            trailer << /Root 1 0 R /Size 6 >>
            %%EOF
            """);
        var preview=new PdfPreview(source);
        var rebuilt=preview.RebuildComposition(Face("Regular")).Save();
        foreach (var view in new[]{preview,new PdfPreview(rebuilt)})
        {
            var pixels=view.Render(0).Pixels;
            Assert.Equal(127,pixels[800]);
            Assert.Equal(green,pixels[801]);
            Assert.Equal(shape ? 128 : 255,pixels[802]);
        }
        var original=DocumentConverter.Convert(source,"shape.pdf");
        var copy=DocumentConverter.Convert(Encoding.UTF8.GetBytes(original.ToJson(true)),"shape.json");
        Assert.Equal(shape,copy.Pages[0].Shapes.Last().Paint!.Value.AlphaIsShape);
    }

    [Fact]
    public void Pro19_windowed_incremental_save_preserves_the_base_and_reopens()
    {
        var pdf=Sample().Save();
        using var source=new MemoryStream(pdf);
        using var destination=new MemoryStream();
        PdfDocument.EditLarge(source,destination,d=>d.AddPage(),PdfSaveMode.Incremental);
        Assert.True(destination.ToArray().AsSpan().StartsWith(pdf));
        Assert.Equal(0,source.Position);
        Assert.Equal(2,PdfDocument.Open(destination.ToArray()).RevisionCount);
        Assert.Equal(Sample().PageCount+1,PdfDocument.Open(destination.ToArray()).PageCount);
        Assert.Throws<ArgumentOutOfRangeException>(()=>PdfDocument.EditLarge(source,Stream.Null,_=>{},PdfSaveMode.Compact));
    }

    [Fact]
    public void Pro20_keeps_vertical_caption_once_and_reassembles_edited_fragments()
    {
        var session=PdfDocument.OpenXdpSession("""
            <xdp><template><subform name="form" layout="table" columnWidths="160pt">
              <pageSet><pageArea><medium short="200pt" long="120pt"/>
                <contentArea x="20pt" y="20pt" w="160pt" h="80pt"/></pageArea></pageSet>
              <subform name="row" layout="row"><field name="note">
                <caption placement="top" reserve="15pt"><value><text>Notes</text></value></caption>
                <ui><textEdit multiLine="1"/></ui></field></subform>
            </subform></template><datasets><data><form><row><note>start</note></row></form></data></datasets></xdp>
            """u8,new(){EditableFragments=true});
        const string key="form[0].row[0].note[0]";
        const string value="One\nTwo\nThree\nFour\nFive\nSix\nSeven\nEight\nNine\nTen";
        session.Apply(new Dictionary<string,string>{{key,value}});
        var view=session.Current;
        Assert.Equal(3,view.Fragments.Count);
        Assert.Equal(3,view.Document.PageCount);
        Assert.All(view.Fragments.Values,f=>Assert.Equal(key,f.Path));
        string first=view.Fragments.Keys.First(),last=view.Fragments.Keys.Last();
        Assert.Equal("One\nTwo\nThree\nFour",value[..view.Fragments[first].Length]);
        var form=DocumentConverter.Convert(view.Document.Save(),"fragments.pdf");
        Assert.Equal("Ten",form.Metadata["form."+last].ReplaceLineEndings("\n"));
        Assert.Throws<ArgumentException>(()=>session.ApplyFragments(new Dictionary<string,string>{{"invalid","x"}}));
        Assert.Same(view,session.Current);
        session.ApplyFragments(new Dictionary<string,string>{{first,"Intro"},{last,"End"}});
        string xml=Encoding.UTF8.GetString(session.SaveDynamic()).ReplaceLineEndings("\n");
        Assert.Contains("<note>Intro\nFive\nSix\nSeven\nEight\nNine\nEnd</note>",xml);
    }

    [Fact]
    public void Pro20_external_hybrid_map_resolves_unrelated_names_and_rejects_reuse()
    {
        const string xml="<xdp><template><subform name='order' layout='tb'><field name='qty'/>"+
            "<field name='sum'><calculate><script>qty * 5</script></calculate></field></subform></template>"+
            "<datasets><data><order><qty>2</qty><sum>10</sum></order></data></datasets></xdp>";
        var pdf=PdfDocument.Open(Encoding.ASCII.GetBytes($"""
            %PDF-1.7
            1 0 obj << /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [5 0 R 6 0 R] /XFA 4 0 R >> >> endobj
            2 0 obj << /Type /Pages /Count 1 /Kids [3 0 R] >> endobj
            3 0 obj << /Type /Page /Parent 2 0 R /MediaBox [0 0 300 300] /Resources << >> /Annots [5 0 R 6 0 R] >> endobj
            4 0 obj << /Length {xml.Length} >> stream
            {xml}
            endstream endobj
            5 0 obj << /Subtype /Widget /FT /Tx /T (pieces) /V (2) /Rect [20 200 200 230] >> endobj
            6 0 obj << /Subtype /Widget /FT /Tx /T (total) /Ff 1 /V (10) /Rect [20 160 200 190] >> endobj
            trailer << /Root 1 0 R /Size 7 >>
            %%EOF
            """));
        var map=new Dictionary<string,string>{{"pieces","order[0].qty[0]"},{"total","order[0].sum[0]"}};
        var changes=new Dictionary<string,string>{{"pieces","9"}};
        var bytes=pdf.FillHybrid(map,changes);
        Assert.Contains("<qty>9</qty><sum>45</sum>",Encoding.UTF8.GetString(bytes));
        Assert.Equal("45",DocumentConverter.Convert(bytes,"hybrid.pdf").Metadata["form.total"]);
        map["total"]=map["pieces"];
        Assert.Throws<NotSupportedException>(()=>pdf.FillHybrid(map,changes));
    }

    [Fact]
    public void Pro19_streams_past_one_gib_without_buffering_the_payload()
    {
        using var source=new FileStream(Path.Combine(Path.GetTempPath(),Path.GetRandomFileName()),
            FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,32768,FileOptions.DeleteOnClose);
        const int length=1025*1024*1024;
        source.Write("%PDF-1.7\n1 0 obj << /Type /Catalog /Pages 2 0 R /Data 4 0 R >> endobj\n"u8);
        source.Write("2 0 obj << /Type /Pages /Count 1 /Kids [3 0 R] >> endobj\n"u8);
        source.Write("3 0 obj << /Type /Page /Parent 2 0 R /MediaBox [0 0 300 200] >> endobj\n"u8);
        source.Write(Encoding.ASCII.GetBytes($"4 0 obj << /Length {length} >> stream\n"));
        source.Position+=length;
        source.Write("\nendstream\nendobj\ntrailer << /Size 5 /Root 1 0 R >>\n%%EOF\n"u8);
        source.Position=0;
        var target=new CountOutput();
        long start=GC.GetAllocatedBytesForCurrentThread();
        PdfDocument.EditLarge(source,target,d=>d.AddText(0,"Added",20,50),PdfSaveMode.PreserveReferences);
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread()-start,0,8*1024*1024);
        Assert.True(target.Written>length);
        Assert.True(target.Largest<=32768);
        Assert.Equal(0,source.Position);
        Assert.Equal(1,PdfDocument.ExtractPages(source,[0]).PageCount);
    }

    private sealed class CountOutput : Stream
    {
        internal long Written;
        internal int Largest;
        public override void Write(ReadOnlySpan<byte> buffer)
        {
            Written+=buffer.Length;
            Largest=Math.Max(Largest,buffer.Length);
        }
        public override void Write(byte[] buffer,int offset,int count)=>Write(buffer.AsSpan(offset,count));
        public override bool CanRead=>false;
        public override bool CanWrite=>true;
        public override bool CanSeek=>false;
        public override long Length=>throw new NotSupportedException();
        public override long Position {get=>throw new NotSupportedException(); set=>throw new NotSupportedException();}
        public override int Read(byte[] buffer,int offset,int count)=>throw new NotSupportedException();
        public override long Seek(long offset,SeekOrigin origin)=>throw new NotSupportedException();
        public override void SetLength(long value)=>throw new NotSupportedException();
        public override void Flush() { }
    }
}
