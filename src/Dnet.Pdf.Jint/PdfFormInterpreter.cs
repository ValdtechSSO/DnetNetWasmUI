using System;
using System.IO;
using System.Threading;
using Jint;
using Jint.Native;
using System.Text.Json;

namespace Dnet.Pdf;

/// <summary>Interprets one authorized form action or document sequence in a fresh managed ECMAScript realm.
/// Run only reviewed programs. Execution constraints do not replace process isolation.</summary>
public static partial class PdfFormInterpreter
{
    /// <summary>Processes the current AcroForm request. The authorization callback receives
    /// exact source, field name and activity. Denial leaves the request pending.</summary>
    public static void Step(PdfAcroFormScriptJob job,Func<string,string,string,bool> authorize,
        CancellationToken cancellation=default)
    {
        ArgumentNullException.ThrowIfNull(job);
        string? pending=job.Pending;
        var reply=Evaluate(pending,authorize,cancellation);
        if (!ReferenceEquals(pending,job.Pending)) throw new InvalidOperationException("Request changed.");
        job.Accept(reply.Value,!reply.Rejected);
    }

    /// <summary>Processes one XFA request or schedules its unresolved dependency.
    /// Authorize exact source, field path and activity on every step, including replays.</summary>
    public static void Step(PdfXfaScriptJob job,Func<string,string,string,bool> authorize,
        CancellationToken cancellation=default)
    {
        ArgumentNullException.ThrowIfNull(job);
        string? pending=job.Pending;
        var reply=Evaluate(pending,authorize,cancellation);
        if (!ReferenceEquals(pending,job.Pending)) throw new InvalidOperationException("Request changed.");
        if (reply.Required!=null) job.Require(reply.Required);
        else job.Accept(reply.Value);
    }

    private static Engine CreateEngine(CancellationToken cancellation) => new(options=>
    {
        options.DisableStringCompilation().MaxStatements(200000).LimitRecursion(64);
        options.LimitMemory(32*1024*1024).TimeoutInterval(TimeSpan.FromSeconds(2)).CancellationToken(cancellation);
        options.Constraints.RegexTimeout=TimeSpan.FromMilliseconds(100);
        options.Constraints.MaxArraySize=65536;
    });

    private static readonly string Facade=ReadFacade();

    private static string ReadFacade()
    {
        string module=ReadModule();
        int end=module.IndexOf("// Runs only in the opaque-origin frame.",StringComparison.Ordinal);
        return end>0 ? module[..end] : throw new InvalidDataException("Missing form facade.");
    }

    private readonly record struct Reply(string Value,string? Required=null,bool Rejected=false);

    private static Reply Evaluate(string? request,Func<string,string,string,bool> authorize,CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(authorize);
        cancellation.ThrowIfCancellationRequested();
        if (request==null) throw new InvalidOperationException("No pending action.");
        using var input=JsonDocument.Parse(request);
        var root=input.RootElement;
        string Read(string key)=>root.TryGetProperty(key,out var item) && item.GetString() is string s ? s : throw new InvalidDataException();
        string source=Read("source");
        if (source.Length>16384 || !authorize(source,Read("target"),Read("activity")))
            throw new UnauthorizedAccessException("Form action was not authorized.");

        // No CLR objects, application callbacks, or browser globals are exposed.
        // Only the reviewed source enters the program. Field names and values are JSON data.
        using var engine=CreateEngine(cancellation);
        // Transfer scalars as data properties, including unusual keys such as "__proto__".
        JsValue Copy(JsonElement element)
        {
            switch (element.ValueKind)
            {
                case JsonValueKind.Null: return JsValue.Null;
                case JsonValueKind.Number: return element.GetInt32();
                case JsonValueKind.String: return element.GetString()!;
                case JsonValueKind.Object:
                    var obj=new JsObject(engine);
                    foreach (var p in element.EnumerateObject())
                        if (!obj.DefineOwnProperty(p.Name,new Jint.Runtime.Descriptors.PropertyDescriptor(Copy(p.Value),true,true,true)))
                            throw new InvalidDataException();
                    return obj;
                default: throw new InvalidDataException();
            }
        }
        engine.SetValue("input",Copy(root));
        const string prefix="""
            "use strict";
            (function(){
            const self=globalThis;
            let response;
            self.postMessage=message=>{response=message;};
            input.answers=[];
            """;
        const string signature="function(xfa,$,event,util,AFSimple_Calculate,AFNumber_Format,AFRange_Validate,AFMakeNumber,AFNumber_Keystroke,app)";
        const string suffix="""
            });
            self.onmessage({data:input});
            if(typeof response.value==="string")return "v"+response.value;
            if(typeof response.require==="string")return "r"+response.require;
            if(response.rejected===true)return "x";
            return "";
            })();
            """;
        string program=prefix+"\nconst register=(()=>{\n"+Facade+
            "\nreturn script=>calculate(script,acrobat);})();\nregister("+signature+"{\n"+source+"\n"+suffix;
        string result=engine.Evaluate(program).AsString();
        cancellation.ThrowIfCancellationRequested();
        if (result.Length is >0 and <=4097 && result[0]=='v') return new(result[1..]);
        if (result.Length is >1 and <=1025 && result[0]=='r') return new("",result[1..]);
        if (result=="x") return new("",Rejected:true);
        throw new InvalidOperationException("Form action failed or returned an unsupported value.");
    }
}
