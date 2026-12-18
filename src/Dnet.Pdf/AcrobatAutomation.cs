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
    WillClose,
    /// <summary>A page becomes visible.</summary>
    PageOpen,
    /// <summary>A page leaves the view.</summary>
    PageClose,
    /// <summary>Pointer enters a widget.</summary>
    MouseEnter,
    /// <summary>Pointer leaves a widget.</summary>
    MouseExit,
    /// <summary>Pointer presses a widget.</summary>
    MouseDown,
    /// <summary>Pointer releases a widget.</summary>
    MouseUp,
    /// <summary>Widget receives focus.</summary>
    Focus,
    /// <summary>Widget loses focus.</summary>
    Blur
}

/// <summary>One explicit host event. Page and annotation are zero-based. Annotation is the
/// index in the page Annots array. Use -1 for an event without a widget.</summary>
public readonly record struct PdfAcrobatTrigger(PdfAcrobatEvent Activity,int Page=0,int Annotation=-1);

internal sealed record AcrobatAction(PdfAcrobatTrigger Trigger,string Label,string Target,string Source,string? Field);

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
    PdfAcrobatOperation Operation,string Name,int FirstPage,int LastPage)
{
    /// <summary>Originating page context for an explicit event sequence.</summary>
    public int Page { get; init; }
    /// <summary>Qualified widget name for field events.</summary>
    public string? Field { get; init; }
}

/// <summary>In-memory output for a command approved by the host. The host chooses the final destination.</summary>
public sealed record PdfAcrobatOutput(PdfAcrobatCommand Command,ReadOnlyMemory<byte> Content);

public sealed partial class PdfDocument
{
    /// <summary>Collects the requested document actions on a private unsigned snapshot. Neither opening
    /// a document nor starting a job executes JavaScript. Only use with individually reviewed scripts.</summary>
    public PdfAcrobatJob BeginAcrobatAutomation(PdfAcrobatEvent activity)
    {
        Writable();
        return Open(Save()).CollectActions([new(activity)],false,null);
    }

    /// <summary>Prepares one ordered batch for evaluateAcrobatSequence. The approved scripts share
    /// definitions for this sequence only. Include Open first to load named scripts. The application
    /// explicitly chooses which scalar field values can enter the worker. No fields are read by default.</summary>
    public PdfAcrobatJob BeginAcrobatSequence(IReadOnlyList<PdfAcrobatTrigger> events,
        IReadOnlyList<string>? readableFields=null)
    {
        Writable();
        ArgumentNullException.ThrowIfNull(events);
        if (events.Count is 0 or >32) throw new ArgumentOutOfRangeException(nameof(events));
        return Open(Save()).CollectActions(events.ToArray(),true,readableFields);
    }

    private PdfAcrobatJob CollectActions(PdfAcrobatTrigger[] events,bool sequence,IReadOnlyList<string>? readableFields)
    {
        var requests=new List<AcrobatAction>();
        var trigger=events[0];
        string label="";
        string? field=null;
        var active=new HashSet<Dict>();
        void Visit(object token,string target)
        {
            var action=Dictionary(token);
            if (requests.Count>=32 || !active.Add(action)) throw Invalid();
            if (Resolve(action.Get("/S")) is not "/JavaScript")
                throw new NotSupportedException("Expected a document JavaScript action.");
            requests.Add(new(trigger,label,target,JavaScriptSource(action),field));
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

        object? scripts=null;
        if (catalog.Get("/Names") is object treeToken)
        {
            var trees=Copy(Dictionary(treeToken));
            if (trees.Remove("/JavaScript",out scripts)) Edit(root)["/Names"]=trees;
        }
        var consumed=new HashSet<(Dict Owner,string Key)>();
        for (int i=0;i<events.Length;i++)
        {
            trigger=events[i];
            field=null;
            string key;
            (label,key)=trigger.Activity switch
            {
                PdfAcrobatEvent.Open when i==0=>("Open","/OpenAction"),
                PdfAcrobatEvent.WillSave=>("WillSave","/WS"),
                PdfAcrobatEvent.DidSave=>("DidSave","/DS"),
                PdfAcrobatEvent.WillPrint=>("WillPrint","/WP"),
                PdfAcrobatEvent.DidPrint=>("DidPrint","/DP"),
                PdfAcrobatEvent.WillClose when i==events.Length-1=>("WillClose","/WC"),
                PdfAcrobatEvent.PageOpen when sequence=>("PageOpen","/O"),
                PdfAcrobatEvent.PageClose when sequence=>("PageClose","/C"),
                PdfAcrobatEvent.MouseEnter when sequence=>("MouseEnter","/E"),
                PdfAcrobatEvent.MouseExit when sequence=>("MouseExit","/X"),
                PdfAcrobatEvent.MouseDown when sequence=>("MouseDown","/D"),
                PdfAcrobatEvent.MouseUp when sequence=>("MouseUp","/U"),
                PdfAcrobatEvent.Focus when sequence=>("Focus","/Fo"),
                PdfAcrobatEvent.Blur when sequence=>("Blur","/Bl"),
                _=>throw new ArgumentOutOfRangeException(nameof(events))
            };
            if ((uint)trigger.Page>=PageCount) throw new ArgumentOutOfRangeException(nameof(events));
            var owner=catalog;
            string target="AA";
            if (trigger.Activity is PdfAcrobatEvent.PageOpen or PdfAcrobatEvent.PageClose)
            {
                owner=Dictionary(pages[trigger.Page]);
                target="Page/"+I(trigger.Page);
            }
            else if (trigger.Activity is PdfAcrobatEvent.MouseEnter or PdfAcrobatEvent.MouseExit or
                PdfAcrobatEvent.MouseDown or PdfAcrobatEvent.MouseUp or PdfAcrobatEvent.Focus or PdfAcrobatEvent.Blur)
            {
                var page=Dictionary(pages[trigger.Page]);
                if (Resolve(page.Get("/Annots")) is not List<object> annotations ||
                    (uint)trigger.Annotation>=annotations.Count) throw new ArgumentOutOfRangeException(nameof(events));
                owner=Dictionary(annotations[trigger.Annotation]);
                if (Resolve(owner.Get("/Subtype")) is not "/Widget") throw new ArgumentException("Expected a widget.",nameof(events));
                field=WidgetName(owner);
                target="Page/"+I(trigger.Page)+"/Widget/"+I(trigger.Annotation);
            }
            if (field==null && trigger.Annotation!=-1) throw new ArgumentOutOfRangeException(nameof(events));
            if (trigger.Activity==PdfAcrobatEvent.Open)
            {
                if (scripts!=null) ReadTree(scripts,0);
                if (Resolve(catalog.Get(key)) is Dict open) Visit(open,"OpenAction");
            }
            else if (owner.Get("/AA") is object actions && Dictionary(actions).Get(key) is object handler)
            {
                Visit(handler,target+key);
                consumed.Add((owner,key));
            }
            else if (trigger.Activity==PdfAcrobatEvent.MouseUp && owner.Get("/A") is object primary)
            {
                Visit(primary,target+"/A");
                consumed.Add((owner,"/A"));
            }
        }

        // Defer removal until after collection so repeated events remain observable.
        foreach (var (owner,key) in consumed)
        {
            if (key=="/A") owner.Remove(key);
            else
            {
                var remaining=Copy(Dictionary(owner.Get("/AA")));
                remaining.Remove(key);
                if (remaining.Count==0) owner.Remove("/AA");
                else owner["/AA"]=remaining;
            }
        }
        // A save produced by this job must not re-trigger the catalog scripts.
        Edit(root).Remove("/AA");
        if (Resolve(catalog.Get("/OpenAction")) is Dict) Edit(root).Remove("/OpenAction");
        return new(this,requests,sequence,ReadAutomationFields(readableFields));
    }
}

/// <summary>Single-owner document automation transaction. Worker responses are proposals only.
/// A rejected response, denied operation or failed execution ends the transaction.</summary>
public sealed class PdfAcrobatJob
{
    private readonly PdfDocument document;
    private readonly List<AcrobatAction> requests;
    private readonly bool sequence;
    private readonly Dictionary<string,string> fields;
    private readonly List<PdfAcrobatCommand> commands=[];
    private int index;
    private bool closed;

    internal PdfAcrobatJob(PdfDocument document,List<AcrobatAction> requests,bool sequence,Dictionary<string,string> fields)
    {
        this.document=document;
        this.sequence=sequence;
        this.fields=fields;
        this.requests=requests;
        Pending=Request();
    }

    /// <summary>Request for evaluateAcrobat or evaluateAcrobatSequence in browser/xfa-worker.mjs. Null after the last script or failure.</summary>
    public string? Pending { get; private set; }

    /// <summary>Untrusted output proposals after all actions have completed. Review the
    /// entire batch before authorizing any exports. Only Execute creates output bytes.</summary>
    public IReadOnlyList<PdfAcrobatCommand> Proposals => closed || Pending!=null
        ? throw new InvalidOperationException("Automation is incomplete or already closed.")
        : commands.AsReadOnly();

    private string? Request()
    {
        if (index==requests.Count) return null;
        using var buffer=new MemoryStream();
        using (var json=new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            json.WriteString("model",sequence ? "AcrobatSequence" : "Acrobat");
            void WriteAction(AcrobatAction action)
            {
                json.WriteString("activity",action.Label);
                json.WriteString("target",action.Target);
                json.WriteString("source",action.Source);
                if (sequence)
                {
                    json.WriteNumber("page",action.Trigger.Page);
                    if (action.Field!=null) json.WriteString("field",action.Field);
                }
            }
            if (sequence)
            {
                json.WriteStartObject("fields");
                foreach (var (name,value) in fields) json.WriteString(name,value);
                json.WriteEndObject();
                json.WriteStartArray("actions");
                foreach (var action in requests)
                {
                    json.WriteStartObject();
                    WriteAction(action);
                    json.WriteEndObject();
                }
                json.WriteEndArray();
            }
            else WriteAction(requests[index]);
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
        if (sequence)
        {
            if (array.ValueKind!=JsonValueKind.Array || array.GetArrayLength()!=requests.Count) throw InvalidCommand();
            foreach (var group in array.EnumerateArray()) AcceptGroup(group);
        }
        else AcceptGroup(array);
        Pending=Request();
        closed=false;
    }

    private void AcceptGroup(JsonElement array)
    {
        if (array.ValueKind!=JsonValueKind.Array || array.GetArrayLength()>32-commands.Count) throw InvalidCommand();
        var action=requests[index];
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
            commands.Add(new(action.Trigger.Activity,action.Target,action.Source,operation,name,first,last)
                {Page=action.Trigger.Page,Field=action.Field});
        }
        index++;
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
