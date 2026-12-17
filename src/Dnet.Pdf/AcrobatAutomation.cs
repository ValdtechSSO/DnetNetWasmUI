using System.Text.Json;
using Dnet.Docling;

namespace Dnet.Pdf;

/// <summary>Document lifecycle event selected explicitly by the application.</summary>
public enum PdfAcrobatEvent
{
    /// <summary>Named document scripts followed by the open action.</summary>
    Open,
    /// <summary>Before saving.</summary>
    WillSave,
    /// <summary>After saving.</summary>
    DidSave,
    /// <summary>Before printing.</summary>
    WillPrint,
    /// <summary>After printing.</summary>
    DidPrint,
    /// <summary>Before closing.</summary>
    WillClose
}

/// <summary>Operations that the application can authorize individually.</summary>
public enum PdfAcrobatOperation
{
    /// <summary>Save the interactive snapshot without catalog script triggers.</summary>
    SaveAs,
    /// <summary>Prepare a static PDF of the requested pages with printable appearances.</summary>
    Print,
    /// <summary>Prepare a static PDF with visible appearances.</summary>
    ExtractPages,
    /// <summary>Export scalar form data.</summary>
    ExportXfdf
}

/// <summary>One untrusted proposal and its originating script. Page indices are zero-based and inclusive.
/// Name is a suggested leaf name, never a path. Print has an empty name.</summary>
public sealed record PdfAcrobatCommand(PdfAcrobatEvent Activity,string Target,string Source,
    PdfAcrobatOperation Operation,string Name,int FirstPage,int LastPage);

/// <summary>In-memory output for a command approved by the host. The host chooses the final destination.</summary>
public sealed record PdfAcrobatOutput(PdfAcrobatCommand Command,ReadOnlyMemory<byte> Content);

public sealed partial class PdfDocument
{
    /// <summary>Collects the requested document actions on a private unsigned snapshot. Neither opening
    /// a document nor starting a job executes JavaScript. Only use with individually reviewed scripts.</summary>
    public PdfAcrobatJob BeginAcrobatAutomation(PdfAcrobatEvent activity)
    {
        Writable();
        return Open(Save()).CollectActions(activity);
    }

    private PdfAcrobatJob CollectActions(PdfAcrobatEvent activity)
    {
        var requests=new List<(string Target,string Source)>();
        var active=new HashSet<Dict>();
        void Visit(object token,string target)
        {
            var action=Dictionary(token);
            if (requests.Count>=32 || !active.Add(action)) throw Invalid();
            if (Resolve(action.Get("/S")) is not "/JavaScript")
                throw new NotSupportedException("Expected a document JavaScript action.");
            requests.Add((target,JavaScriptSource(action)));
            if (action.Get("/Next") is object nextAction)
            {
                if (Resolve(nextAction) is List<object> array)
                {
                    if (array.Count>32) throw Invalid();
                    foreach (var child in array) Visit(child,target);
                }
                else Visit(nextAction,target);
            }
            active.Remove(action);
        }

        var nodes=new HashSet<Dict>();
        var names=new HashSet<string>(StringComparer.Ordinal);
        void ReadTree(object token,int depth)
        {
            var node=Dictionary(token);
            if (depth>16 || !nodes.Add(node) || nodes.Count>128) throw Invalid();
            if (Resolve(node.Get("/Kids")) is List<object> kids)
            {
                if (node.ContainsKey("/Names") || kids.Count>128) throw Invalid();
                foreach (var kid in kids) ReadTree(kid,depth+1);
                return;
            }
            if (Resolve(node.Get("/Names")) is not List<object> entries ||
                node.ContainsKey("/Kids") || entries.Count>64 || entries.Count%2!=0) throw Invalid();
            for (int i=0;i<entries.Count;i+=2)
            {
                string name=PdfReader.FieldText(Resolve(entries[i])) ?? throw Invalid();
                if (name.Length is 0 or >256 || name.Contains('\0') || !names.Add(name)) throw Invalid();
                Visit(entries[i+1],"JavaScript/"+name);
            }
        }

        var (label,key)=activity switch
        {
            PdfAcrobatEvent.Open=>("Open","/OpenAction"),
            PdfAcrobatEvent.WillSave=>("WillSave","/WS"),
            PdfAcrobatEvent.DidSave=>("DidSave","/DS"),
            PdfAcrobatEvent.WillPrint=>("WillPrint","/WP"),
            PdfAcrobatEvent.DidPrint=>("DidPrint","/DP"),
            PdfAcrobatEvent.WillClose=>("WillClose","/WC"),
            _=>throw new ArgumentOutOfRangeException(nameof(activity))
        };
        if (catalog.Get("/Names") is object treeToken)
        {
            var trees=Copy(Dictionary(treeToken));
            if (trees.Remove("/JavaScript",out var scripts) && activity==PdfAcrobatEvent.Open)
                ReadTree(scripts,0);
            Edit(root)["/Names"]=trees;
        }
        if (activity==PdfAcrobatEvent.Open)
        {
            if (Resolve(catalog.Get(key)) is Dict open) Visit(open,"OpenAction");
        }
        else if (catalog.Get("/AA") is object events && Dictionary(events).Get(key) is object handler)
            Visit(handler,"AA"+key);

        // A save produced by this job must not re-trigger the catalog scripts.
        Edit(root).Remove("/AA");
        if (Resolve(catalog.Get("/OpenAction")) is Dict) Edit(root).Remove("/OpenAction");
        return new(this,activity,label,requests);
    }
}

/// <summary>Single-owner document automation transaction. Worker responses are proposals only.
/// A rejected response, denied operation or failed execution ends the transaction.</summary>
public sealed class PdfAcrobatJob
{
    private readonly PdfDocument document;
    private readonly PdfAcrobatEvent activity;
    private readonly string label;
    private readonly List<(string Target,string Source)> requests;
    private readonly List<PdfAcrobatCommand> commands=[];
    private int index;
    private bool closed;

    internal PdfAcrobatJob(PdfDocument document,PdfAcrobatEvent activity,string label,List<(string,string)> requests)
    {
        this.document=document;
        this.activity=activity;
        this.label=label;
        this.requests=requests;
        Pending=Request();
    }

    /// <summary>Request for evaluateAcrobat in browser/xfa-worker.mjs. Null after the last script or failure.</summary>
    public string? Pending { get; private set; }

    private string? Request()
    {
        if (index==requests.Count) return null;
        var (target,source)=requests[index];
        using var buffer=new MemoryStream();
        using (var json=new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            json.WriteString("model","Acrobat");
            json.WriteString("activity",label);
            json.WriteString("target",target);
            json.WriteString("source",source);
            json.WriteNumber("pages",document.PageCount);
            json.WriteEndObject();
        }
        return Encoding.UTF8.GetString(buffer.GetBuffer(),0,(int)buffer.Length);
    }

    /// <summary>Validates an untrusted JSON array of proposed operations for the current script.</summary>
    public void Accept(string response)
    {
        if (closed || Pending==null) throw new InvalidOperationException("No pending document action.");
        closed=true;
        Pending=null;
        if (response is null or { Length:>32768 }) throw InvalidCommand();
        using var json=JsonDocument.Parse(response,new JsonDocumentOptions{MaxDepth=3});
        var array=json.RootElement;
        if (array.ValueKind!=JsonValueKind.Array || array.GetArrayLength()>32-commands.Count) throw InvalidCommand();
        var (target,source)=requests[index];
        foreach (var item in array.EnumerateArray())
        {
            if (item.ValueKind!=JsonValueKind.Object || item.EnumerateObject().Count()!=4 ||
                !item.TryGetProperty("operation",out var op) || op.ValueKind!=JsonValueKind.String ||
                !item.TryGetProperty("name",out var file) || file.ValueKind!=JsonValueKind.String ||
                !item.TryGetProperty("first",out var start) || start.ValueKind!=JsonValueKind.Number ||
                !item.TryGetProperty("last",out var end) || end.ValueKind!=JsonValueKind.Number ||
                !start.TryGetInt32(out int first) || !end.TryGetInt32(out int last) ||
                first<0 || first>last || last>=document.PageCount) throw InvalidCommand();
            var operation=op.GetString() switch
            {
                "saveAs"=>PdfAcrobatOperation.SaveAs,
                "print"=>PdfAcrobatOperation.Print,
                "extractPages"=>PdfAcrobatOperation.ExtractPages,
                "exportAsXFDF"=>PdfAcrobatOperation.ExportXfdf,
                _=>throw InvalidCommand()
            };
            if (operation is PdfAcrobatOperation.SaveAs or PdfAcrobatOperation.ExportXfdf &&
                (first!=0 || last!=document.PageCount-1)) throw InvalidCommand();
            string name=file.GetString()!;
            if (operation==PdfAcrobatOperation.Print ? name.Length!=0 :
                !ValidName(name,operation==PdfAcrobatOperation.ExportXfdf ? ".xfdf" : ".pdf")) throw InvalidCommand();
            commands.Add(new(activity,target,source,operation,name,first,last));
        }
        index++;
        Pending=Request();
        closed=false;
    }

    private static bool ValidName(string name,string extension) =>
        name.Length>extension.Length && name.Length<=128 && name.EndsWith(extension,StringComparison.OrdinalIgnoreCase) &&
        char.IsAsciiLetterOrDigit(name[0]) && !name.Contains("..",StringComparison.Ordinal) &&
        name.All(c=>char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' or ' ');

    private static InvalidDataException InvalidCommand() => new("Invalid Acrobat operation or range.");

    /// <summary>Checks every command before generating any outputs. Returns the complete batch once.
    /// No file, network, printer or viewer access is granted to the script.</summary>
    public IReadOnlyList<PdfAcrobatOutput> Execute(Func<PdfAcrobatCommand,bool> authorize,
        CancellationToken cancellation=default)
    {
        ArgumentNullException.ThrowIfNull(authorize);
        if (closed || Pending!=null) throw new InvalidOperationException("Automation is incomplete or already closed.");
        closed=true;
        cancellation.ThrowIfCancellationRequested();
        foreach (var command in commands)
        {
            if (!authorize(command)) throw new UnauthorizedAccessException("Document operation denied.");
            cancellation.ThrowIfCancellationRequested();
        }
        var result=new List<PdfAcrobatOutput>(commands.Count);
        int budget=128*1024*1024;
        foreach (var command in commands)
        {
            int[] Pages() => Enumerable.Range(command.FirstPage,command.LastPage-command.FirstPage+1).ToArray();
            byte[] content=command.Operation switch
            {
                PdfAcrobatOperation.SaveAs=>document.Save(),
                PdfAcrobatOperation.Print=>document.PrintArtwork(Pages(),cancellation).Save(),
                PdfAcrobatOperation.ExtractPages=>document.RebuildArtwork(Pages(),cancellation:cancellation).Save(),
                PdfAcrobatOperation.ExportXfdf=>Encoding.UTF8.GetBytes(document.ExportXfdf()),
                _=>throw InvalidCommand()
            };
            cancellation.ThrowIfCancellationRequested();
            if ((budget-=content.Length)<0) throw InvalidCommand();
            result.Add(new(command,content));
        }
        return result;
    }
}
