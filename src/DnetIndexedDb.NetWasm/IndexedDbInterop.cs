using System;
using System.Collections.Generic;
using System.Runtime.InteropServices.JavaScript;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using DnetIndexedDb.Models;

namespace DnetIndexedDb;

/// <summary>One independent connection to an IndexedDB database in the current browser origin.</summary>
public partial class IndexedDbInterop : IDisposable
{
    private static int nextId;
    private readonly IndexedDbDatabaseModel model;
    private readonly JsonSerializerContext? json;
    private JSObject? connection;
    private int id;
    private bool changing, disposed;

    /// <summary>Use the schema and source-generated JSON context in the options.</summary>
    public IndexedDbInterop(IndexedDbOptions options) : this(options.Database, options.Json) { }

    /// <summary>Create a closed connection. Call OpenIndexedDb before using a store.</summary>
    public IndexedDbInterop(IndexedDbDatabaseModel model, JsonSerializerContext? json = null)
    {
        this.model = model ?? throw new ArgumentNullException(nameof(model));
        this.json = json;
    }

    /// <summary>True while this connection can start a transaction.</summary>
    public bool IsOpen => connection != null && Browser.Active(connection);

    private JSObject Database => IsOpen ? connection! : throw new InvalidOperationException("Call OpenIndexedDb first.");

    private void CheckState()
    {
        if (disposed) throw new ObjectDisposedException(nameof(IndexedDbInterop));
        if (changing) throw new InvalidOperationException("A database operation is already in progress.");
        if (string.IsNullOrWhiteSpace(model.Name)) throw new ArgumentException("A database name is required.");
    }

    /// <summary>Create, open or upgrade this database. Repeated opens of a live connection return its current ID.</summary>
    public async ValueTask<int> OpenIndexedDb()
    {
        CheckState();
        if (IsOpen) return id;
        CloseIndexedDb();
        if (model.Version < 1) throw new ArgumentOutOfRangeException(nameof(model.Version));
        var names = new HashSet<string>();
        foreach (var store in model.Stores)
        {
            if (string.IsNullOrWhiteSpace(store.Name) || !names.Add(store.Name))
                throw new ArgumentException("Empty or duplicate store name.");
            if (store.Key.RequireExternalKey && (store.Key.AutoIncrement || store.Key.KeyPath != ""))
                throw new ArgumentException("External keys cannot have a key path or generator.");
            var indexes = new HashSet<string>();
            foreach (var index in store.Indexes)
                if (string.IsNullOrWhiteSpace(index.Name) || !indexes.Add(index.Name))
                    throw new ArgumentException("Empty or duplicate index in " + store.Name);
        }
        changing = true;
        try
        {
            using var request = Browser.Open(model.Name, model.Version);
            Exception? failure = null;
            using var upgrade = Browser.Upgrade(request, () =>
            {
                try { Upgrade(request, names); }
                catch (Exception error)
                {
                    failure = error;
                    Browser.AbortUpgrade(request);
                }
            });
            JSObject db;
            try { db = await Browser.Ready(request); }
            catch when (failure != null) { throw new InvalidOperationException("IndexedDB schema upgrade failed.", failure); }
            if (disposed)
            {
                Browser.Close(db);
                db.Dispose();
                throw new ObjectDisposedException(nameof(IndexedDbInterop));
            }
            connection = db;
            model.DbModelId = id = ++nextId;
            return id;
        }
        finally { changing = false; }
    }

    private void Upgrade(JSObject request, HashSet<string> names)
    {
        if (model.PruneOnUpgrade)
            foreach (var name in Browser.Stores(request))
                if (!names.Contains(name)) Browser.Drop(request, name);
        foreach (var store in model.Stores)
        {
            var key = store.Key;
            using var target = Browser.Store(request, store.Name, key.KeyPath, key.AutoIncrement || (key.KeyPath == "" && !key.RequireExternalKey));
            if (model.PruneOnUpgrade)
                foreach (var name in Browser.Indexes(target))
                    if (!store.Indexes.Exists(i => i.Name == name)) Browser.DropIndex(target, name);
            foreach (var index in store.Indexes)
                Browser.Index(target, index.Name, index.Definition.Unique, index.Definition.MultiEntry);
        }
    }

    /// <summary>Close this connection. The instance can be reopened.</summary>
    public void CloseIndexedDb()
    {
        if (connection == null) return;
        Browser.Close(connection);
        connection.Dispose();
        connection = null;
    }

    /// <summary>Close the connection and release its browser handle.</summary>
    public void Dispose()
    {
        disposed = true;
        CloseIndexedDb();
    }

    /// <summary>Close and delete the database. Other tabs must release their connections.</summary>
    public async ValueTask<string> DeleteIndexedDb()
    {
        CheckState();
        CloseIndexedDb();
        changing = true;
        try
        {
            await Browser.Remove(model.Name);
            return "DB_DELETED";
        }
        finally { changing = false; }
    }

    private string Store<TEntity>()
    {
        string? found = null;
        foreach (var store in model.Stores)
        {
            if (store.EntityType != typeof(TEntity)) continue;
            if (found != null) throw new InvalidOperationException("Specify the store name for this entity.");
            found = store.Name;
        }
        return found ?? throw new InvalidOperationException("Use For<TEntity>() or specify a store name.");
    }
}
