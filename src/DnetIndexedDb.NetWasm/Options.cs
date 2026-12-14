using System;
using System.Text.Json.Serialization;
using DnetIndexedDb.Models;

namespace DnetIndexedDb;

/// <summary>Compile-time store configuration generated for a partial entity with an IndexDbKey attribute.</summary>
public interface IIndexedDbEntity
{
    /// <summary>Default store name.</summary>
    static abstract string StoreName { get; }
    /// <summary>Configure the key and indexes.</summary>
    static abstract void ConfigureStore(IndexedDbStore store);
}

/// <summary>Marks an inline primary key and its index.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class IndexDbKeyAttribute : Attribute
{
    /// <summary>Serialized property name override.</summary>
    public string? Name { get; set; }
    /// <summary>Generate monotonically increasing keys.</summary>
    public bool AutoIncrement { get; set; }
    /// <summary>Make the key index unique.</summary>
    public bool Unique { get; set; } = true;
}

/// <summary>Marks a property to be indexed.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class IndexDbIndexAttribute : Attribute
{
    /// <summary>Serialized property name override.</summary>
    public string? Name { get; set; }
    /// <summary>Enforce unique values.</summary>
    public bool Unique { get; set; }
    /// <summary>Index array elements separately.</summary>
    public bool MultiEntry { get; set; }
}

/// <summary>Schema and source-generated JSON metadata for one database.</summary>
public class IndexedDbOptions(IndexedDbDatabaseModel database, JsonSerializerContext? json = null)
{
    /// <summary>Database schema.</summary>
    public IndexedDbDatabaseModel Database { get; } = database;
    /// <summary>Entity serializer context. Primitive keys are supported by default.</summary>
    public JsonSerializerContext? Json { get; } = json;
}

/// <summary>Distinct option type for each database registered in a NetWasm.UI app.</summary>
public sealed class IndexedDbOptions<TContext>(IndexedDbDatabaseModel database, JsonSerializerContext? json = null)
    : IndexedDbOptions(database, json) where TContext : IndexedDbInterop;

/// <summary>Build options for a database instance without a service provider.</summary>
public sealed class IndexedDbOptionsBuilder
{
    private IndexedDbOptions? options;
    /// <summary>Current configuration.</summary>
    public IndexedDbOptions Options => options ?? throw new InvalidOperationException("Call UseDatabase first.");
    /// <summary>Configure the database and entity mappings.</summary>
    public IndexedDbOptionsBuilder UseDatabase(IndexedDbDatabaseModel database, JsonSerializerContext? json = null)
    {
        options = new(database, json);
        return this;
    }
}
