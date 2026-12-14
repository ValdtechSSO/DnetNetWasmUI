# DnetIndexedDb.Fluent

Assembly `DnetIndexedDb.NetWasm`. [Index](../README.md)

## IndexedDbDatabaseExtensions

```csharp
public static class IndexedDbDatabaseExtensions
```

Database configuration compatible with DnetIndexedDb.

- `public static IndexedDbStore AddStore(this IndexedDbDatabaseModel model, string name)`: Declare a store by name.
- `public static IndexedDbStore AddStore<TEntity>(this IndexedDbDatabaseModel model, string storeName = null)`: Declare a store from its compile-time entity mapping.
- `public static IndexedDbDatabaseModel UseKeyGenerator(this IndexedDbDatabaseModel model, bool value = true)`: Let the browser assign auto-incrementing keys on insert.
- `public static IndexedDbDatabaseModel WithModelId(this IndexedDbDatabaseModel model, int id)`: Set the initial local identifier.
- `public static IndexedDbDatabaseModel WithName(this IndexedDbDatabaseModel model, string name)`: Set the database name.
- `public static IndexedDbDatabaseModel WithVersion(this IndexedDbDatabaseModel model, int version)`: Set the schema version.

## IndexedDbStoreExtensions

```csharp
public static class IndexedDbStoreExtensions
```

Fluent store configuration using camel-case JSON property names.

- `public static IndexedDbStore AddIndex(this IndexedDbStore store, string name, bool unique = false, bool multiEntry = false)`: Declare a secondary index.
- `public static IndexedDbStore AddUniqueIndex(this IndexedDbStore store, string name)`: Declare a unique index.
- `public static IndexedDbStore For<TEntity>(this IndexedDbStore store)`: Bind the store to the overloads that omit a store name.
- `public static IndexedDbStore SetupFrom<TEntity>(this IndexedDbStore store)`: Apply a generated or hand-written entity mapping.
- `public static IndexedDbStore WithAutoIncrementingKey(this IndexedDbStore store, string name = "")`: Use an auto-incrementing key. An empty name stores it outside the record.
- `public static IndexedDbStore WithExternalKey(this IndexedDbStore store)`: Use explicit external keys, including strings and compound keys.
- `public static IndexedDbStore WithKey(this IndexedDbStore store, string name)`: Use an inline key.
