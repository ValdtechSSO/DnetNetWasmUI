using System.Text;
using Dnet.Pdf;
using Dnet.Pdf.Rendering;

namespace Dnet.NetWasm.UnitTests;

public sealed partial class PdfDocumentTests
{
    [Fact]
    public async Task Local_ocr_preserves_languages_positions_and_confidence()
    {
        var preview=new PdfPreview(Sample().Save());
        var progress=new List<(int,int)>();
        var searchable=await preview.RecognizeLocalAsync(["spa","ell"],[Face("Regular")],(page,token)=>
        {
            Assert.Equal(new[]{"spa","ell"},page.Languages);
            Assert.True(page.Png.Span.StartsWith(new byte[]{137,80,78,71}));
            string word=page.PageIndex==0 ? "Café" : "Αθήνα";
            return Task.FromResult("5\t1\t1\t1\t1\t1\t20\t20\t90\t20\t92\t"+word+"\n"+
                "5\t1\t1\t1\t1\t2\t20\t60\t90\t20\t25\tNoise");
        },50,(pages,words)=>progress.Add((pages,words)));
        Assert.Equal(new[]{(1,1),(2,2)},progress);
        var recovered=new PdfPreview(searchable);
        Assert.Equal(0,Assert.Single(recovered.FindWords("Café")).PageIndex);
        Assert.Equal(1,Assert.Single(recovered.FindWords("Αθήνα")).PageIndex);
        Assert.Empty(recovered.FindWords("Noise"));
    }

    [Fact]
    public async Task Local_ocr_stops_between_pages_and_rejects_resource_paths()
    {
        var preview=new PdfPreview(Sample().Save());
        using var cancel=new CancellationTokenSource();
        int calls=0;
        Task<string> Engine(PdfOcrRequest request,CancellationToken token)
        {
            calls++;
            cancel.Cancel();
            return Task.FromResult("");
        }
        await Assert.ThrowsAsync<ArgumentException>(()=>preview.RecognizeLocalAsync(["../fra"],[],Engine));
        await Assert.ThrowsAsync<OperationCanceledException>(()=>preview.RecognizeLocalAsync(["spa"],[Face("Regular")],
            Engine,cancellation:cancel.Token));
        Assert.Equal(1,calls);
    }

    [Fact]
    public void Progressive_prefix_matches_the_complete_first_page_before_the_tail_arrives()
    {
        var doc=Sample();
        doc.RotatePage(0,90);
        doc.AddImage(0,new(10,20,45,20),1,1,[255,0,20]);
        var file=doc.SaveLinearized();
        int end=PdfDocument.FirstPageByteCount(file.AsSpan(0,512),file.Length);
        Assert.InRange(end,512,file.Length-1);
        Assert.Null(PdfPreview.TryRenderFirstPage(file.AsSpan(0,end-1)));
        Assert.Null(PdfPreview.TryRenderFirstPage(file,1,file.Length+1));
        var early=PdfPreview.TryRenderFirstPage(file.AsSpan(0,end),1,file.Length);
        Assert.NotNull(early);
        Assert.True(new PdfPreview(file).Render(0).Pixels.SequenceEqual(early.Pixels));
        Assert.Equal(2,PdfDocument.Open(file).PageCount);
    }

    [Fact]
    public async Task Progressive_transfer_paints_before_tail_and_detects_cancellation_and_truncation()
    {
        var doc=Sample();
        doc.AddImage(1,new(10,10,40,40),50,50,Enumerable.Range(0,7500).Select(n=>(byte)n).ToArray());
        var bytes=doc.SaveLinearized();
        using var stream=new MemoryStream(bytes);
        long when=0;
        var final=await PdfPreview.OpenProgressiveAsync(stream,_=>when=stream.Position,bytes.Length);
        Assert.InRange(when,1,bytes.Length-1);
        Assert.True(stream.CanRead);
        Assert.Equal(2,final.PageCount);
        stream.Position=0;
        using var cancel=new CancellationTokenSource();
        await Assert.ThrowsAsync<OperationCanceledException>(()=>PdfPreview.OpenProgressiveAsync(stream,
            _=>cancel.Cancel(),cancellation:cancel.Token));
        Assert.True(stream.Position<bytes.Length);
        stream.Position=0;
        await Assert.ThrowsAsync<EndOfStreamException>(()=>PdfPreview.OpenProgressiveAsync(stream,_=>{},bytes.Length+10));
        stream.Position=0;
        await Assert.ThrowsAsync<InvalidDataException>(()=>PdfPreview.OpenProgressiveAsync(stream,_=>{},maxBytes:512));
    }

    [Fact]
    public void Progressive_preview_refuses_unindexed_or_interactive_prefixes()
    {
        var doc=Sample();
        Assert.Equal(0,PdfDocument.FirstPageByteCount(doc.Save()));
        var web=doc.SaveLinearized();
        int start=web.AsSpan().IndexOf("xref"u8);
        web[start]=(byte)'Z';
        Assert.Null(PdfPreview.TryRenderFirstPage(web));
        doc.AddTextField(0,"user",new(10,40,120,20),"Text");
        Assert.Null(PdfPreview.TryRenderFirstPage(doc.SaveLinearized()));
    }

    [Fact]
    public void Virtual_viewer_renders_only_requested_pages_and_evicts_lru_across_two_thousand_pages()
    {
        var doc=new PdfDocument();
        for (int i=0;i<2000;i++) doc.AddPage(100,100);
        doc.AddText(1999,"End",10,70);
        var viewer=new PdfVirtualViewer(doc.Save(),80000);
        Assert.Equal(2000,viewer.PageCount);
        var window=viewer.Viewport(1998,2,overscan:2).Take(2).ToArray();
        Assert.All(window,p=>Assert.True(p.Visible));
        Assert.Equal(2,viewer.RenderCount);
        Assert.Equal(80000,viewer.CachedBytes);
        Assert.Same(window[0].Image,viewer.Render(1998));
        Assert.Equal(1,viewer.CacheHits);
        viewer.Render(0);
        Assert.Same(window[0].Image,viewer.Render(1998));
        Assert.NotSame(window[1].Image,viewer.Render(1999));
        Assert.Equal(4,viewer.RenderCount);
        Assert.Equal(2,viewer.CachedPages);
        viewer.ClearCache();
        Assert.Equal(0,viewer.CachedBytes);
        Assert.Equal(new[]{1,2,0},viewer.Viewport(1,1).Select(p=>p.Index));
    }

    [Fact]
    public void Virtual_viewer_separates_scale_and_honors_cancelled_cache_hits()
    {
        var bytes=Sample().Save();
        var viewer=new PdfVirtualViewer(bytes,300000);
        var original=viewer.Render(0);
        Assert.True(original.Pixels.SequenceEqual(new PdfPreview(bytes).Render(0).Pixels));
        Assert.Equal(600,viewer.Render(0,2).Width);
        Assert.Equal(1,viewer.CachedPages);
        Assert.Throws<OperationCanceledException>(()=>viewer.Render(0,1,new CancellationToken(true)));
        Assert.Equal(0,viewer.CacheHits);
        Assert.Same(original,viewer.Render(0));
    }

    [Fact]
    public void Comparison_distinguishes_text_structure_and_display_pixels()
    {
        var doc=Sample();
        var before=new PdfPreview(doc.Save());
        Assert.All(before.ComparePages(before),d=>Assert.False(d.Changed));
        doc.ReplaceOccurrences(0,"Informe","Balance");
        doc.AddRectangle(1,new(40,40,20,20),0xeeeeee);
        doc.AddPage();
        var after=new PdfPreview(doc.Save());
        var changes=before.ComparePages(after,includeMap:true).ToArray();
        Assert.Equal(3,changes.Length);
        Assert.False(before.SameStructure(after));
        Assert.Contains("Informe",changes[0].BeforeText);
        Assert.Contains("Balance",changes[0].AfterText);
        Assert.True(changes[0].TextChanged);
        Assert.True(changes[0].ChangedPixels>0);
        Assert.False(changes[1].TextChanged);
        Assert.Equal(new PixelBox(40,240,20,20),changes[1].Bounds);
        Assert.Equal(400,changes[1].ChangedPixels);
        Assert.NotNull(changes[1].DifferencePng);
        Assert.Null(changes[2].BeforeText);
        Assert.True(changes[2].StructureChanged);
        Assert.Equal(0,before.ComparePages(after,tolerance:20).ElementAt(1).ChangedPixels);
        Assert.Throws<OperationCanceledException>(()=>before.ComparePages(after,cancellation:new(true)).ToArray());
    }

    [Fact]
    public void Comparison_detects_outline_only_changes_and_removed_pages()
    {
        var doc=Sample();
        var before=new PdfPreview(doc.Save());
        doc.SetOutline([new("Start",0)]);
        var after=new PdfPreview(doc.Save());
        Assert.False(before.SameStructure(after));
        Assert.All(before.ComparePages(after),p=>Assert.False(p.Changed));
        doc.RemovePage(1);
        Assert.Null(before.ComparePages(new PdfPreview(doc.Save())).Last().AfterText);
    }

    [Fact]
    public void History_supports_direct_restore_branching_and_atomic_failure()
    {
        byte[] source=Sample().Save();
        var history=new PdfHistory(source);
        long first=history.Current.Id;
        source[0]=0;
        var second=history.Commit("Add",d=>d.AddPage());
        var third=history.Commit("Rotate",d=>d.RotatePage(0,90));
        Assert.Equal(second,history.Undo());
        Assert.Equal(third,history.Redo());
        history.Restore(first);
        Assert.Equal(2,PdfDocument.Open(history.Save()).PageCount);
        Assert.Throws<InvalidOperationException>(()=>history.Commit("Recursive",d=>history.Redo()));
        Assert.True(history.CanRedo);
        Assert.Throws<ArgumentException>(()=>history.Commit("Failed",d=>{d.AddPage();throw new ArgumentException();}));
        Assert.Equal(first,history.Current.Id);
        history.Commit("New branch",d=>d.RemovePage(1));
        Assert.False(history.CanRedo);
        Assert.Throws<ArgumentOutOfRangeException>(()=>history.Restore(third.Id));
        Assert.Equal(1,history.Current.PageCount);
    }

    [Fact]
    public void History_bounds_storage_and_defends_snapshot_bytes()
    {
        byte[] bytes=Sample().Save();
        var history=new PdfHistory(bytes,2,bytes.Length*3);
        history.Commit("One",d=>d.RotatePage(0,90));
        history.Commit("Two",d=>d.RotatePage(0,180));
        Assert.Equal(2,history.Versions.Count);
        Assert.Equal(history.Versions.Sum(s=>s.Bytes),history.RetainedBytes);
        var snapshot=history.Save();
        snapshot[0]=0;
        Assert.Equal((byte)'%',history.Save()[0]);
        Assert.Throws<InvalidOperationException>(()=>history.Commit("Too large",d=>d.AddText(0,new string('X',4000),5,20)));
        Assert.Equal("Two",history.Current.Label);
    }

    [Fact]
    public void Ua2_declares_2024_revision_and_structure_namespaces_and_detects_tampering()
    {
        var pdf=PdfDocument.AccessibleText2("Informe","es",[[new("Inicio",20,740,16,true),new("Texto",20,700)]],Face("Regular"));
        Assert.True(pdf.AsSpan().StartsWith("%PDF-2.0"u8));
        Assert.Empty(PdfDocument.Open(pdf).InspectProfile(PdfOutputProfile.Accessible2));
        Assert.DoesNotContain(new PdfFinding("missing-title"),PdfDocument.Open(pdf).Inspect());
        Assert.Equal("Informe",PdfDocument.Open(pdf).ReadProperties().Title);
        Assert.Contains(new PdfFinding("profile-xmp"),PdfDocument.Open(pdf).InspectProfile(PdfOutputProfile.Accessible1));
        var raw=Encoding.Latin1.GetString(pdf);
        void Reject(string token,string replacement,string code)
        {
            Assert.Contains(token,raw);
            var modified=Encoding.Latin1.GetBytes(raw.Replace(token,replacement));
            Assert.Contains(PdfDocument.Open(modified).InspectProfile(PdfOutputProfile.Accessible2),finding=>finding.Code==code);
        }
        Reject("pdfuaid:rev=\"2024\"","pdfuaid:rev=\"2023\"","profile-xmp");
        Reject("/Namespaces","/IgnoredKey","ua2-namespace");
        Reject("%PDF-2.0","%PDF-1.7","ua2-version");
        Reject("/Tabs /S","/Tabs /R","ua2-tabs");
    }
}
