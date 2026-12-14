using System;
using System.Collections.Generic;

namespace DnetIndexedDb.Models;

/// <summary>Versioned database schema. Increment the version to apply changes.</summary>
public class IndexedDbDatabaseModel
{
    /// <summary>Database name in the current origin.</summary>
    public string Name { get; set; } = "";
    /// <summary>Positive schema version.</summary>
    public int Version { get; set; } = 1;
    /// <summary>Object stores managed by this schema.</summary>
    public List<IndexedDbStore> Stores { get; set; } = [];
    /// <summary>Local identifier of the most recently opened connection.</summary>
    public int DbModelId { get; set; }
    /// <summary>Optional application identifier, independent of the database name.</summary>
    public string DbModelGuid { get; set; } = "";
    /// <summary>Omit the inline generated key on insert, including a default numeric value.</summary>
    public bool UseKeyGenerator { get; set; }
    /// <summary>Remove undeclared stores and indexes on upgrade. Disabled to preserve existing data by default.</summary>
    public bool PruneOnUpgrade { get; set; }
}

/// <summary>Object store and primary key definition.</summary>
public class IndexedDbStore
{
    /// <summary>Case-sensitive store name.</summary>
    public string Name { get; set; } = "";
    /// <summary>Primary key definition. An empty path defaults to auto-generated external keys.</summary>
    public IndexedDbStoreParameter Key { get; set; } = new();
    /// <summary>Secondary indexes.</summary>
    public List<IndexedDbIndex> Indexes { get; set; } = [];
    internal Type? EntityType { get; set; }
}

/// <summary>Primary key settings.</summary>
public class IndexedDbStoreParameter
{
    /// <summary>Serialized property path, or empty for an out-of-line key.</summary>
    public string KeyPath { get; set; } = "";
    /// <summary>Require an explicit out-of-line key on every write instead of using a generator.</summary>
    public bool RequireExternalKey { get; set; }
    /// <summary>Enable the browser's key generator.</summary>
    public bool AutoIncrement { get; set; }
}

/// <summary>Secondary index on a serialized property of the same name.</summary>
public class IndexedDbIndex
{
    /// <summary>Serialized property path.</summary>
    public string Name { get; set; } = "";
    /// <summary>Index constraints.</summary>
    public IndexedDbIndexParameter Definition { get; set; } = new();
}

/// <summary>Options supplied when creating a secondary index.</summary>
public class IndexedDbIndexParameter
{
    /// <summary>Reject duplicate values across records.</summary>
    public bool Unique { get; set; }
    /// <summary>Index each element of an array separately.</summary>
    public bool MultiEntry { get; set; }
}
