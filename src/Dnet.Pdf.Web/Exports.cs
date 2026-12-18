using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices.JavaScript;
using Dnet.Pdf;
using Dnet.Pdf.Rendering;

namespace Dnet.Pdf.Web;

// Each workspace owns one worker and one instance of this module.
public static partial class Exports
{
    private static PdfCollaboration? workspace;
    private static readonly Dictionary<int,PdfCollaboration.Client> clients=[];
    private const int CacheBudget=4*1024*1024;
    private const int CacheEntries=4;
    private static readonly List<(int Page,double Scale,byte[] Bytes)> previews=new(CacheEntries);
    private static int cachedBytes;
    private static long nextCollection=6*1024*1024;
    private static byte[]? sourceBytes;
    private static int revision;
    private static int next;

    [JSExport("load")]
    public static int Load(byte[] bytes)
    {
        if (sourceBytes!=null) throw new InvalidOperationException();
        workspace=PdfCollaboration.FromWorker(bytes);
        sourceBytes=workspace.WorkerBytes;
        return workspace.PageCount;
    }

    [JSExport("loadView")]
    public static int LoadView(byte[] bytes)
    {
        if (sourceBytes!=null || bytes.Length>64*1024*1024) throw new InvalidOperationException();
        int count=PdfDocument.CountDisplayPages(bytes);
        sourceBytes=bytes;
        return count;
    }

    [JSExport("connect")]
    public static int Connect(string author,string role)
    {
        if (workspace==null)
        {
            if (sourceBytes==null || role!="viewer") throw new UnauthorizedAccessException();
            return ++next;
        }
        var client=workspace.Connect(author,role switch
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
            if (workspace==null) return -1;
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
            if (receipt.Number>revision)
            {
                revision=receipt.Number;
                sourceBytes=workspace.WorkerBytes;
                previews.Clear();
                cachedBytes=0;
            }
            return receipt.Number;
        }
        catch (UnauthorizedAccessException) { return -1; }
        catch (InvalidOperationException) when (expected!=revision) { return -2; }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or NotSupportedException) { return -3; }
    }

    // The worker asks for short ranges, yielding to other participants between batches.
    [JSExport("find")]
    public static string Find(int first,int count,string query)
    {
        if (first<0 || count is <1 or >8 || query.Length>256) throw new ArgumentOutOfRangeException();
        using var source=new MemoryStream(sourceBytes!,false);
        foreach (var hit in PdfPreview.SearchPages(source,query,first,count))
        {
            var json=new System.Text.StringBuilder("[");
            json.Append(hit[0].PageIndex.ToString(System.Globalization.CultureInfo.InvariantCulture));
            foreach (var word in hit)
                json.Append(FormattableString.Invariant($",[{word.Left:R},{word.Top:R},{word.Right:R},{word.Bottom:R}]"));
            return json.Append(']').ToString();
        }
        return "[]";
    }

    [JSExport("save")]
    public static byte[] Save() => sourceBytes!;

    [JSExport("render")]
    public static byte[] Render(int page,double scale)
    {
        for (int i=previews.Count-1;i>=0;i--)
        {
            var hit=previews[i];
            if (hit.Page!=page || hit.Scale!=scale) continue;
            if (i!=previews.Count-1)
            {
                previews.RemoveAt(i);
                previews.Add(hit);
            }
            return hit.Bytes;
        }
        // Keep recent pages and zoom levels within one shared byte budget.
        // Only this isolated worker owns the heap. Reclaim transient index
        // and raster buffers before the next peak.
        if (previews.Count==CacheEntries) EvictOldest();
        if (GC.GetTotalMemory(false)>=nextCollection)
        {
            GC.Collect();
            nextCollection=Math.Max(6*1024*1024,GC.GetTotalMemory(false)+4*1024*1024);
        }
        using var source=new MemoryStream(sourceBytes!,false);
        using var output=new MemoryStream();
        PdfPreview.WritePagePng(source,page,output,scale);
        var bytes=output.ToArray();
        if (bytes.Length<=CacheBudget)
        {
            while (cachedBytes>CacheBudget-bytes.Length) EvictOldest();
            previews.Add((page,scale,bytes));
            cachedBytes+=bytes.Length;
        }
        return bytes;
    }

    private static void EvictOldest()
    {
        cachedBytes-=previews[0].Bytes.Length;
        previews.RemoveAt(0);
    }
}
