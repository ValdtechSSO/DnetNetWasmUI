using System;
using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;
using System.Threading.Tasks;

namespace DnetIndexedDb;

public partial class IndexedDbInterop
{
    /// <summary>Read a structured-clone object such as an ArrayBuffer or Map. The caller owns the returned handle. Missing records throw.</summary>
    public Task<JSObject> GetObject<TKey>(string name, TKey key) => ReadObject(name, "get", Key(key));

    /// <summary>Read all records as a native array without a JSON round trip. The caller owns the returned handle.</summary>
    public Task<JSObject> GetAllObjects(string name) => ReadObject(name, "getAll", "");

    private async Task<JSObject> ReadObject(string name, string operation, string key)
    {
        using var target = Browser.Begin(Database, name, "readonly");
        using var request = Browser.Read(target, operation, "", key, "");
        return await Browser.FinishObject(target, request);
    }

    /// <summary>
    /// Queue writes synchronously across the named stores. Await the returned task for the commit.
    /// Throwing in the callback or failing any request rolls back all stores in this transaction.
    /// </summary>
    public async Task WriteTransaction(string[] stores, Action<WriteBatch> enqueue)
    {
        if (stores.Length == 0) throw new ArgumentException("Specify at least one store.");
        using var first = Browser.Batch(Database, stores);
        var batch = new WriteBatch(this, first);
        try { enqueue(batch); }
        catch
        {
            Browser.Abort(first);
            throw;
        }
        finally { batch.End(); }
        await Browser.Finish(first, null);
    }

    /// <summary>Write requests valid only during the synchronous transaction callback.</summary>
    public sealed class WriteBatch
    {
        private readonly IndexedDbInterop owner;
        private JSObject? first;

        internal WriteBatch(IndexedDbInterop owner, JSObject first)
        {
            this.owner = owner;
            this.first = first;
        }

        internal void End() => first = null;

        private JSObject Target(string name) =>
            Browser.Target(first ?? throw new InvalidOperationException("The batch has ended."), name);

        /// <summary>Insert or replace a JSON record using the store's inline key.</summary>
        public void Put<T>(string name, T value)
        {
            using var store = Target(name);
            Browser.Write(store, "put", JsonSerializer.Serialize(value, owner.Mapping<T>()), "");
        }

        /// <summary>Store a browser object with an inline key. The caller retains the handle.</summary>
        public void PutObject(string name, JSObject value)
        {
            using var store = Target(name);
            Browser.PutObject(store, value, "");
        }

        /// <summary>Store a browser object with an explicit external key. The caller retains the handle.</summary>
        public void PutObject<TKey>(string name, JSObject value, TKey key)
        {
            using var store = Target(name);
            Browser.PutObject(store, value, owner.Key(key));
        }

        /// <summary>Delete one key.</summary>
        public void Delete<TKey>(string name, TKey key)
        {
            using var store = Target(name);
            Browser.Erase(store, owner.Key(key));
        }

        /// <summary>Delete an inclusive range, including compound keys.</summary>
        public void DeleteRange<TKey>(string name, TKey lower, TKey upper)
        {
            using var store = Target(name);
            Browser.EraseRange(store, owner.Key(lower), owner.Key(upper));
        }
    }
}
