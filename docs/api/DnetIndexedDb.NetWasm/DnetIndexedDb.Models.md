# DnetIndexedDb.Models

Assembly `DnetIndexedDb.NetWasm`. [Index](../README.md)

## IndexedDbDatabaseModel

```csharp
public class IndexedDbDatabaseModel
```

Versioned database schema. Increment the version to apply changes.

- `public IndexedDbDatabaseModel()`
- `public string DbModelGuid { get; set; }`: Optional application identifier, independent of the database name.
- `public int DbModelId { get; set; }`: Local identifier of the most recently opened connection.
- `public string Name { get; set; }`: Database name in the current origin.
- `public bool PruneOnUpgrade { get; set; }`: Remove undeclared stores and indexes on upgrade. Disabled to preserve existing data by default.
- `public List<IndexedDbStore> Stores { get; set; }`: Object stores managed by this schema.
- `public bool UseKeyGenerator { get; set; }`: Omit the inline generated key on insert, including a default numeric value.
- `public int Version { get; set; }`: Positive schema version.

## IndexedDbIndex

```csharp
public class IndexedDbIndex
```

Secondary index on a serialized property of the same name.

- `public IndexedDbIndex()`
- `public IndexedDbIndexParameter Definition { get; set; }`: Index constraints.
- `public string Name { get; set; }`: Serialized property path.

## IndexedDbIndexParameter

```csharp
public class IndexedDbIndexParameter
```

Options supplied when creating a secondary index.

- `public IndexedDbIndexParameter()`
- `public bool MultiEntry { get; set; }`: Index each element of an array separately.
- `public bool Unique { get; set; }`: Reject duplicate values across records.

## IndexedDbStore

```csharp
public class IndexedDbStore
```

Object store and primary key definition.

- `public IndexedDbStore()`
- `public List<IndexedDbIndex> Indexes { get; set; }`: Secondary indexes.
- `public IndexedDbStoreParameter Key { get; set; }`: Primary key definition. An empty path defaults to auto-generated external keys.
- `public string Name { get; set; }`: Case-sensitive store name.

## IndexedDbStoreParameter

```csharp
public class IndexedDbStoreParameter
```

Primary key settings.

- `public IndexedDbStoreParameter()`
- `public bool AutoIncrement { get; set; }`: Enable the browser's key generator.
- `public string KeyPath { get; set; }`: Serialized property path, or empty for an out-of-line key.
- `public bool RequireExternalKey { get; set; }`: Require an explicit out-of-line key on every write instead of using a generator.
