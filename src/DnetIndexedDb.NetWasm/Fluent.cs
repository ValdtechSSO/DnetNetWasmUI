using System.Text.Json;
using DnetIndexedDb.Models;

namespace DnetIndexedDb.Fluent;

/// <summary>Database configuration compatible with DnetIndexedDb.</summary>
public static class IndexedDbDatabaseExtensions
{
    /// <summary>Set the database name.</summary>
    public static IndexedDbDatabaseModel WithName(this IndexedDbDatabaseModel model, string name)
    {
        model.Name = name;
        return model;
    }

    /// <summary>Set the schema version.</summary>
    public static IndexedDbDatabaseModel WithVersion(this IndexedDbDatabaseModel model, int version)
    {
        model.Version = version;
        return model;
    }

    /// <summary>Set the initial local identifier.</summary>
    public static IndexedDbDatabaseModel WithModelId(this IndexedDbDatabaseModel model, int id)
    {
        model.DbModelId = id;
        return model;
    }

    /// <summary>Let the browser assign auto-incrementing keys on insert.</summary>
    public static IndexedDbDatabaseModel UseKeyGenerator(this IndexedDbDatabaseModel model, bool value = true)
    {
        model.UseKeyGenerator = value;
        return model;
    }

    /// <summary>Declare a store by name.</summary>
    public static IndexedDbStore AddStore(this IndexedDbDatabaseModel model, string name)
    {
        var store = new IndexedDbStore { Name = name };
        model.Stores.Add(store);
        return store;
    }

    /// <summary>Declare a store from its compile-time entity mapping.</summary>
    public static IndexedDbStore AddStore<TEntity>(this IndexedDbDatabaseModel model, string? storeName = null)
        where TEntity : IIndexedDbEntity =>
        model.AddStore(storeName ?? TEntity.StoreName).SetupFrom<TEntity>();
}

/// <summary>Fluent store configuration using camel-case JSON property names.</summary>
public static class IndexedDbStoreExtensions
{
    /// <summary>Use an inline key.</summary>
    public static IndexedDbStore WithKey(this IndexedDbStore store, string name)
    {
        store.Key = new() { KeyPath = JsonNamingPolicy.CamelCase.ConvertName(name) };
        return store;
    }

    /// <summary>Use explicit external keys, including strings and compound keys.</summary>
    public static IndexedDbStore WithExternalKey(this IndexedDbStore store)
    {
        store.Key = new() { RequireExternalKey = true };
        return store;
    }

    /// <summary>Use an auto-incrementing key. An empty name stores it outside the record.</summary>
    public static IndexedDbStore WithAutoIncrementingKey(this IndexedDbStore store, string name = "")
    {
        store.WithKey(name).Key.AutoIncrement = true;
        return store;
    }

    /// <summary>Declare a unique index.</summary>
    public static IndexedDbStore AddUniqueIndex(this IndexedDbStore store, string name) =>
        store.AddIndex(name, unique: true);

    /// <summary>Declare a secondary index.</summary>
    public static IndexedDbStore AddIndex(this IndexedDbStore store, string name, bool unique = false, bool multiEntry = false)
    {
        store.Indexes.Add(new() { Name = JsonNamingPolicy.CamelCase.ConvertName(name),
            Definition = new() { Unique = unique, MultiEntry = multiEntry } });
        return store;
    }

    /// <summary>Bind the store to the overloads that omit a store name.</summary>
    public static IndexedDbStore For<TEntity>(this IndexedDbStore store)
    {
        store.EntityType = typeof(TEntity);
        return store;
    }

    /// <summary>Apply a generated or hand-written entity mapping.</summary>
    public static IndexedDbStore SetupFrom<TEntity>(this IndexedDbStore store) where TEntity : IIndexedDbEntity
    {
        store.Indexes.Clear();
        TEntity.ConfigureStore(store);
        return store.For<TEntity>();
    }
}
