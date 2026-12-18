using System;
using System.IO;
using System.Threading;
using Jint;
using Jint.Native;
using System.Text.Json;

namespace Dnet.Pdf;

/// <summary>Interprets one authorized form action at a time in a fresh managed ECMAScript realm.
/// Run only reviewed programs. Execution constraints do not replace process isolation.</summary>
public static class PdfFormInterpreter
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

#if PDF_SCRIPT_WORKER
    // NetWasm cannot initialize Jint's reflection-backed Map and Math intrinsics.
    // These local bindings cover the operations used by the shared field facade.
    private const string Builtins="""
        const register=(()=>{
        class Map {
            constructor(){this.items=Object.create(null);}
            key(k){return typeof k==="string" ? "s"+k : "o"+(k?.somExpression ?? "");}
            has(k){return Object.hasOwn(this.items,this.key(k));}
            get(k){return this.items[this.key(k)]?.[1];}
            set(k,v){this.items[this.key(k)]=[k,v];return this;}
            forEach(f){Object.values(this.items).forEach(pair=>f(pair[1],pair[0]));}
        }
        """;
    private const string Arithmetic="""
        const Math=Object.freeze({
            abs:x=>x<0?-x:+x, trunc:x=>x-x%1,
            floor:x=>x-x%1-(x%1<0?1:0), ceil:x=>x-x%1+(x%1>0?1:0),
            round:x=>Math.floor(+x+0.5), pow:(a,b)=>a**b, sqrt:x=>x**0.5,
            min:(...a)=>a.map(Number).reduce((x,y)=>Number.isNaN(x)||x<y?x:y,Infinity),
            max:(...a)=>a.map(Number).reduce((x,y)=>Number.isNaN(x)||x>y?x:y,-Infinity)
        });
        """;
#else
    private const string Builtins="const register=(()=>{";
    private const string Arithmetic="";
#endif

    private static readonly string Facade=ReadFacade();

    private static string ReadFacade()
    {
        string module=System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(FieldFacade.Base64));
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
        using var engine=new Engine(options=>
        {
            options.DisableStringCompilation().MaxStatements(200000).LimitRecursion(64);
#if !PDF_SCRIPT_WORKER
            // The browser host enforces wall time and cancellation by terminating the worker.
            options.LimitMemory(32*1024*1024).TimeoutInterval(TimeSpan.FromSeconds(2)).CancellationToken(cancellation);
#endif
            options.Constraints.RegexTimeout=TimeSpan.FromMilliseconds(100);
            options.Constraints.MaxArraySize=65536;
        });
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
        string program=prefix+"\n"+Arithmetic+"\n"+Builtins+"\n"+Facade+
            "\nreturn script=>calculate(script,acrobat);})();\nregister("+signature+"{\n"+source+"\n"+suffix;
        string result=engine.Evaluate(program).AsString();
        cancellation.ThrowIfCancellationRequested();
        if (result.Length is >0 and <=4097 && result[0]=='v') return new(result[1..]);
        if (result.Length is >1 and <=1025 && result[0]=='r') return new("",result[1..]);
        if (result=="x") return new("",Rejected:true);
        throw new InvalidOperationException("Form action failed or returned an unsupported value.");
    }
}
