using System.Text;
using System.Text.Json;
using Jint;

namespace Dnet.Pdf;

public static partial class PdfFormInterpreter
{
    private static string ReadModule() => Encoding.UTF8.GetString(Convert.FromBase64String(FieldFacade.Base64));

    private static class Automation
    {
        internal static readonly string Program=Load();

        private static string Load()
        {
            string module=ReadModule();
            int start=module.IndexOf("function automate(script)",StringComparison.Ordinal);
            int end=module.IndexOf("export async function evaluateAcrobat(",StringComparison.Ordinal);
            return start>=0 && end>start ? module[start..end] : throw new InvalidDataException("Missing Acrobat facade.");
        }
    }

    /// <summary>Evaluates a reviewed document action or one complete sequence. Named scripts and
    /// events in a sequence share a temporary realm. Bind only application-selected helper names.
    /// No operation is performed until the host separately authorizes the proposals with Execute.</summary>
    public static void Step(PdfAcrobatJob job,Func<string,string,string,bool> authorize,
        IReadOnlyDictionary<string,PdfAcrobatOperation>? trustedFunctions=null,CancellationToken cancellation=default)
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(authorize);
        cancellation.ThrowIfCancellationRequested();
        string request=job.Pending ?? throw new InvalidOperationException("No pending action.");
        if (request.Length>4194304) throw new InvalidDataException("Oversized document request.");
        using var json=JsonDocument.Parse(request);
        var root=json.RootElement;
        static string Read(JsonElement value,string key) =>
            value.TryGetProperty(key,out var member) && member.GetString() is string text
                ? text : throw new InvalidDataException("Incomplete document action.");
        bool sequence=Read(root,"model") switch
        {
            "AcrobatSequence"=>true,
            "Acrobat"=>false,
            _=>throw new InvalidDataException("Unknown document request.")
        };
        var body=new StringBuilder();
        void Append(JsonElement action,int index)
        {
            string source=Read(action,"source");
            string target=Read(action,"target");
            string activity=Read(action,"activity");
            if (source.Length is 0 or >16384 || !authorize(source,target,activity))
                throw new UnauthorizedAccessException("Document script denied.");
            if (!sequence) { body.AppendLine(source); return; }
            body.Append("event=advance(").Append(index).AppendLine(");");
            if (activity=="Open" && target.StartsWith("JavaScript/",StringComparison.Ordinal))
                body.AppendLine(source).AppendLine(";");
            else body.AppendLine("if((function(){").AppendLine(source).AppendLine("}).call(this)?.then) throw new Error();");
        }
        if (sequence)
        {
            int index=0;
            if (!root.TryGetProperty("actions",out var actions) || actions.GetArrayLength() is 0 or >32)
                throw new InvalidDataException("Invalid document sequence.");
            foreach (var action in actions.EnumerateArray()) Append(action,index++);
        }
        else Append(root,0);

        // Only identifiers and fixed method names enter the binding table. No delegates,
        // paths, or capability objects are exposed to the interpreter.
        var bindings=new StringBuilder("[");
        if (trustedFunctions!=null)
        {
            int count=0;
            foreach (var (name,operation) in trustedFunctions)
            {
                if (++count>32 || name.Length is 0 or >63 || char.IsAsciiDigit(name[0]) ||
                    name is "app" or "event" or "arguments" or "advance" ||
                    name.Any(c=>!char.IsAsciiLetterOrDigit(c) && c is not ('_' or '$')))
                    throw new ArgumentException("Invalid trusted helper.",nameof(trustedFunctions));
                string method=operation switch
                {
                    PdfAcrobatOperation.SaveAs=>"saveAs", PdfAcrobatOperation.Print=>"print",
                    PdfAcrobatOperation.ExtractPages=>"extractPages", PdfAcrobatOperation.ExportXfdf=>"exportAsXFDF",
                    _=>throw new ArgumentOutOfRangeException(nameof(trustedFunctions))
                };
                bindings.Append("['").Append(name).Append("','").Append(method).Append("'],");
            }
        }
        bindings.Append(']');
        cancellation.ThrowIfCancellationRequested();
        using var engine=CreateEngine(cancellation);
        engine.SetValue("payload",request);
        string program="""
            "use strict";
            (function(){
            const self=globalThis, input=JSON.parse(payload);
            let response;
            self.postMessage=value=>{response=value;};
            """+"\n"+Automation.Program+"\ninput.bindings="+bindings+";\nautomate(function(app,event,advance){\n"+body+
            "\n});\nself.onmessage({data:input});\nreturn response?.commands ?? '';\n})();";
        string result=engine.Evaluate(program).AsString();
        cancellation.ThrowIfCancellationRequested();
        if (result.Length==0 || !ReferenceEquals(request,job.Pending))
            throw new InvalidOperationException("Invalid or changed document action.");
        job.Accept(result);
    }
}
