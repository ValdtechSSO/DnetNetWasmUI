using Dnet.Pdf;

internal static class StrategicFixtures
{
    internal static void Write(string directory)
    {
        Directory.CreateDirectory(directory);
        void Save(string name,byte[] bytes) => File.WriteAllBytes(Path.Combine(directory,name+".pdf"),bytes);
        var pdf=new PdfDocument();
        pdf.AddPage(400,500);
        pdf.AddText(0,"Offer 123",40,420,18);
        pdf.AddPage(400,500);
        pdf.AddText(1,"Schedule",40,420,18);
        Save("original",pdf.Save());
        var room=new PdfCollaboration(pdf.Save());
        using var reviewer=room.Connect("Ana",PdfReviewRole.Reviewer);
        using var editor=room.Connect("Ben",PdfReviewRole.Editor);
        reviewer.Commit(0,"review",new(PdfReviewAction.Comment,0,"Update offer",Area:new(35,370,16,16)));
        editor.Commit(1,"update",new(PdfReviewAction.ReplaceText,0,"456",Before:"123"));
        editor.Commit(2,"reply",new(PdfReviewAction.Reply,0,"Updated",1));
        reviewer.Commit(3,"ok",new(PdfReviewAction.Reply,0,"Confirmed",1));
        editor.Commit(4,"close",new(PdfReviewAction.Resolve,0,Thread:1));
        Save("shared",reviewer.Read().Bytes);

        var font=File.ReadAllBytes("src/Dnet.Docling.Rendering/LiberationSansRegular.ttf");
        var templates=new PdfBusinessTemplates("Dnet Studio",[font]);
        Save("invoice",templates.Invoice("A100","Ana Vega",[new("Design",2,12.5m),new("Review",1,5m)],"EUR",0.21m).Save());
        Save("contract",templates.Contract("Terms",["Services for {{client}}","Delivery in {{days}} days"],
            new Dictionary<string,string>{{"client","Ana Vega"},{"days","14"}}).Save());
        Save("report",templates.Report("Stock","Spring",["Item","Quantity"],
            Enumerable.Range(1,120).Select(i=>(IReadOnlyList<string>)new[]{"Product"+i,"12"}).ToArray()).Save());
        Save("form",templates.Form("Enrolment",[new("name","Name"),new("consent","Consent",true),
            new("city","City",Choices:["Paris","Madrid"])],new Dictionary<string,string>
            {{"name","Ana Vega"},{"consent","true"},{"city","Madrid"}}).Save());
        Save("accessible",PdfDocument.AccessibleText2("Annual report","en",[[new("Annual report",36,720)]],font));
    }
}
