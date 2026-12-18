using System.Text.Json;
using Dnet.Docling;

namespace Dnet.Pdf;

public sealed partial class PdfDocument
{
    /// <summary>Starts a single XDP calculation batch with an external JavaScript host.
    /// No document code is run automatically. Only authorize scripts from trusted sources.</summary>
    public static PdfXfaScriptJob BeginXdpScripts(ReadOnlySpan<byte> xdp,
        IReadOnlyDictionary<string,string>? values=null,byte[]? trueType=null) =>
        XdpSource(xdp).BeginXfaScripts(values,trueType);

    /// <summary>Combines separate template and datasets XML packets and starts a reviewed
    /// script batch. Each invocation binds a fresh set of row instances.</summary>
    public static PdfXfaScriptJob BeginXfaPacketScripts(ReadOnlySpan<byte> template,ReadOnlySpan<byte> datasets,
        IReadOnlyDictionary<string,string>? values=null,byte[]? trueType=null) =>
        XdpSource(template,datasets).BeginXfaScripts(values,trueType);

    /// <summary>Starts an external JavaScript calculation batch from an unsigned XFA snapshot.
    /// The caller owns script authorization, isolation and execution limits.</summary>
    public PdfXfaScriptJob BeginXfaScripts(IReadOnlyDictionary<string,string>? values=null,byte[]? trueType=null) =>
        new(Save(),values,trueType);
}

/// <summary>Single-owner bridge to an asynchronous host. A request exposes the form's field values.
/// Each response resumes the managed dependency resolver from the same immutable input. Scripts must
/// be pure since resolving a forward reference can require another evaluation.</summary>
public sealed class PdfXfaScriptJob
{
    private sealed class Suspended : Exception;
    private readonly byte[] input;
    private readonly byte[]? font;
    private readonly Dictionary<string,string> edits;
    private readonly Dictionary<PdfReader.ScriptKey,(string Script,string Value)> results=[];
    private readonly Dictionary<PdfReader.ScriptKey,HashSet<string>> dependencies=[];
    private readonly HashSet<string> unknown=new(StringComparer.Ordinal);
    private PdfReader.ScriptKey target;
    private string script="";
    private int rounds=64,bytes=16*1024*1024;
    private long parseBudget=256L*1024*1024;
    private PdfXfaImport? completed;

    internal PdfXfaScriptJob(byte[] snapshot,IReadOnlyDictionary<string,string>? values,byte[]? trueType)
    {
        if (trueType is { Length: <12 or >8388608 }) throw new ArgumentOutOfRangeException(nameof(trueType));
        input=snapshot;
        font=trueType?.ToArray();
        edits=values==null ? [] : PdfXfaSession.CopyEdits(values);
        Resume();
    }

    /// <summary>Pending JSON request with target, activity, source and indexed fields. Null fields are
    /// unresolved calculations. Null request means the job has completed or failed.</summary>
    public string? Pending { get; private set; }

    /// <summary>Completed static AcroForm view. Unavailable after failure or during calculation.</summary>
    public PdfXfaImport Result => completed ?? throw new InvalidOperationException("No completed XFA view.");

    /// <summary>Supplies a scalar result for the pending field and continues calculation.</summary>
    public void Accept(string value)
    {
        if (Pending==null) throw new InvalidOperationException("No pending script.");
        if (value==null || value.Length>4096) throw new ArgumentException("Expected a bounded scalar.",nameof(value));
        results.Add(target,(script,value));
        Resume();
    }

    /// <summary>Resolves an indexed forward reference before retrying the pending script.
    /// Unknown fields, repeated requests and cyclic dependencies are rejected.</summary>
    public void Require(string path)
    {
        if (Pending==null) throw new InvalidOperationException("No pending script.");
        if (target.Activity is not ("calculate" or "validate" or "presence" or "access" or "mandatory"))
            throw new NotSupportedException("Value events precede calculated fields.");
        if (path==target.Target || !unknown.Contains(path)) throw new ArgumentException("Invalid dependency.",nameof(path));
        if (!dependencies.TryGetValue(target,out var needs)) dependencies[target]=needs=new(StringComparer.Ordinal);
        if (!needs.Add(path)) throw new InvalidOperationException("Repeated dependency.");
        Resume();
    }

    private void Resume()
    {
        Pending=null;
        if ((parseBudget-=input.Length)<0) throw new InvalidDataException("XFA replay limit.");
        try { completed=PdfDocument.XfaView(input,edits,font,host:Evaluate); }
        catch (Suspended) { }
    }

    private string Evaluate(PdfReader.ScriptKey name,string code,IEnumerable<string> names,
        Func<string,string?> known,Func<string,string> resolve)
    {
        if (results.TryGetValue(name,out var answer) && answer.Script==code) return answer.Value;
        if (dependencies.TryGetValue(name,out var needs))
            foreach (string path in needs) resolve(path);
        if (--rounds<0) throw new InvalidOperationException("XFA script request limit.");
        target=name;
        script=code;
        unknown.Clear();
        using var buffer=new MemoryStream();
        using (var json=new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            json.WriteString("target",name.Target);
            json.WriteString("activity",name.Activity);
            json.WriteString("source",code);
            json.WriteStartObject("fields");
            int fields=0;
            foreach (string path in names)
            {
                if (++fields>4096 || path.Length>1024 || json.BytesPending+json.BytesCommitted>2097152)
                    throw new InvalidOperationException("XFA field snapshot limit.");
                string? value=known(path);
                if (value==null) unknown.Add(path);
                else if (value.Length>4096) throw new InvalidOperationException("XFA field size limit.");
                json.WriteString(path,value);
            }
            json.WriteEndObject();
            json.WriteEndObject();
        }
        if (buffer.Length>2097152 || (bytes-=(int)buffer.Length)<0)
            throw new InvalidOperationException("XFA script transfer limit.");
        Pending=Encoding.UTF8.GetString(buffer.GetBuffer(),0,(int)buffer.Length);
        throw new Suspended();
    }

    /// <summary>Updates bound datasets after successful calculation. The dynamic revision retains
    /// original scripts and historical values. For script-free delivery use Result.Document.Save().</summary>
    public byte[] SaveDynamic()
    {
        _=Result;
        if (edits.Count==0 && !results.Keys.Any(k=>k.Activity=="calculate")) return input.ToArray();
        return PdfReader.WriteFields(input,edits,host:(key,code,_,_,_)=>
            results.TryGetValue(key,out var answer) && answer.Script==code ? answer.Value :
                throw new InvalidOperationException("Unexpected script during XFA save."),refreshXfa:true);
    }
}
