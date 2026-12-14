using System;
using System.Runtime.InteropServices.JavaScript;
using System.Threading.Tasks;

namespace DnetIndexedDb;

internal static class Browser
{
    private const string Module = "dnet.indexeddb";
    [JSImport("open", Module)] internal static extern JSObject Open(string name, int version);
    [JSImport("upgrade", Module)] internal static extern JSSubscription Upgrade(JSObject request, Action configure);
    [JSImport("abortUpgrade", Module)] internal static extern void AbortUpgrade(JSObject request);
    [JSImport("stores", Module)] internal static extern string[] Stores(JSObject request);
    [JSImport("drop", Module)] internal static extern void Drop(JSObject request, string name);
    [JSImport("store", Module)] internal static extern JSObject Store(JSObject request, string name, string keyPath, bool autoIncrement);
    [JSImport("indexes", Module)] internal static extern string[] Indexes(JSObject store);
    [JSImport("dropIndex", Module)] internal static extern void DropIndex(JSObject store, string name);
    [JSImport("index", Module)] internal static extern void Index(JSObject store, string name, bool unique, bool multiEntry);
    [JSImport("ready", Module)] internal static extern Task<JSObject> Ready(JSObject request);
    [JSImport("active", Module)] internal static extern bool Active(JSObject db);
    [JSImport("close", Module)] internal static extern void Close(JSObject db);
    [JSImport("remove", Module)] internal static extern Task Remove(string name);
    [JSImport("begin", Module)] internal static extern JSObject Begin(JSObject db, string name, string mode);
    [JSImport("batch", Module)] internal static extern JSObject Batch(JSObject db, string[] names);
    [JSImport("target", Module)] internal static extern JSObject Target(JSObject first, string name);
    [JSImport("putObject", Module)] internal static extern void PutObject(JSObject target, JSObject value, string key);
    [JSImport("eraseRange", Module)] internal static extern void EraseRange(JSObject target, string lower, string upper);
    [JSImport("finishObject", Module)] internal static extern Task<JSObject> FinishObject(JSObject target, JSObject request);
    [JSImport("abort", Module)] internal static extern void Abort(JSObject target);
    [JSImport("write", Module)] internal static extern void Write(JSObject target, string operation, string value, string key);
    [JSImport("erase", Module)] internal static extern void Erase(JSObject target, string key);
    [JSImport("read", Module)] internal static extern JSObject Read(JSObject target, string operation, string indexName, string lower, string upper);
    [JSImport("finish", Module)] internal static extern Task<string> Finish(JSObject target, JSObject? request);
}
