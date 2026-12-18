using System;
using System.Collections.Generic;
using System.Runtime.InteropServices.JavaScript;
using Dnet.Pdf;
using Dnet.Pdf.Rendering;

namespace Dnet.Pdf.Web;

// Each workspace owns one worker and one instance of this module.
public static partial class Exports
{
    private static PdfCollaboration? workspace;
    private static readonly Dictionary<int,PdfCollaboration.Client> clients=[];
    private static PdfPreview? preview;
    private static PdfReviewSnapshot? snapshot;
    private static int next;

    [JSExport("load")]
    public static int Load(byte[] bytes)
    {
        if (workspace!=null) throw new InvalidOperationException();
        workspace=new PdfCollaboration(bytes);
        using var reader=workspace.Connect("Preview",PdfReviewRole.Viewer);
        snapshot=reader.Read();
        preview=new PdfPreview(snapshot.Bytes);
        return preview.PageCount;
    }

    [JSExport("connect")]
    public static int Connect(string author,string role)
    {
        var client=workspace!.Connect(author,role switch
        {
            "viewer"=>PdfReviewRole.Viewer,
            "reviewer"=>PdfReviewRole.Reviewer,
            "editor"=>PdfReviewRole.Editor,
            _=>throw new ArgumentException("Invalid role.")
        });
        clients.Add(++next,client);
        return next;
    }

    [JSExport("disconnect")]
    public static void Disconnect(int client)
    {
        if (clients.Remove(client,out var connection)) connection.Dispose();
    }

    [JSExport("commit")]
    public static int Commit(int client,int expected,string key,string action,int page,string text,int thread,string before)
    {
        try
        {
            var operation=action switch
            {
                "comment"=>PdfReviewAction.Comment,
                "reply"=>PdfReviewAction.Reply,
                "resolve"=>PdfReviewAction.Resolve,
                "reopen"=>PdfReviewAction.Reopen,
                "rotate"=>PdfReviewAction.Rotate,
                "replace"=>PdfReviewAction.ReplaceText,
                "add"=>PdfReviewAction.AddText,
                _=>throw new ArgumentException()
            };
            var receipt=clients[client].Commit(expected,key,new(operation,page,text,thread,before));
            if (receipt.Number>snapshot!.Revision)
            {
                snapshot=clients[client].Read();
                preview=null;
            }
            return receipt.Number;
        }
        catch (UnauthorizedAccessException) { return -1; }
        catch (InvalidOperationException) when (expected!=snapshot!.Revision) { return -2; }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or NotSupportedException) { return -3; }
    }

    [JSExport("save")]
    public static byte[] Save() => snapshot!.Bytes;

    [JSExport("render")]
    public static byte[] Render(int page,double scale)
    {
        preview??=new PdfPreview(snapshot!.Bytes);
        return preview.Render(page,scale).ToPng();
    }
}
