# DnetIndexedDb

Assembly `DnetIndexedDb.NetWasm`. [Index](../README.md)

## IIndexedDbEntity

```csharp
public interface IIndexedDbEntity
```

Compile-time store configuration generated for a partial entity with an IndexDbKey attribute.

- `string StoreName { get; }`: Default store name.
- `static void ConfigureStore(IndexedDbStore store)`: Configure the key and indexes.

## IndexDbIndexAttribute

```csharp
public sealed class IndexDbIndexAttribute : Attribute
```

Marks a property to be indexed.

- `public IndexDbIndexAttribute()`
- `public bool MultiEntry { get; set; }`: Index array elements separately.
- `public string Name { get; set; }`: Serialized property name override.
- `public bool Unique { get; set; }`: Enforce unique values.

## IndexDbKeyAttribute

```csharp
public sealed class IndexDbKeyAttribute : Attribute
```

Marks an inline primary key and its index.

- `public IndexDbKeyAttribute()`
- `public bool AutoIncrement { get; set; }`: Generate monotonically increasing keys.
- `public string Name { get; set; }`: Serialized property name override.
- `public bool Unique { get; set; }`: Make the key index unique.

## IndexedDbInterop

```csharp
public class IndexedDbInterop : IDisposable
```

One independent connection to an IndexedDB database in the current browser origin.

- `public IndexedDbInterop(IndexedDbDatabaseModel model, JsonSerializerContext json = null)`: Create a closed connection. Call OpenIndexedDb before using a store.
- `public IndexedDbInterop(IndexedDbOptions options)`: Use the schema and source-generated JSON context in the options.
- `public bool IsOpen { get; }`: True while this connection can start a transaction.
- `public ValueTask<string> AddItems<TEntity>(List<TEntity> items)`: Insert records in the mapped store.
- `public ValueTask<string> AddItems<TEntity>(string objectStoreName, List<TEntity> items)`: Insert records atomically. Duplicate keys abort the whole batch.
- `public void CloseIndexedDb()`: Close this connection. The instance can be reopened.
- `public ValueTask<string> DeleteAll(string objectStoreName)`: Clear the named object store.
- `public ValueTask<string> DeleteAll<TEntity>()`: Clear the mapped object store.
- `public ValueTask<string> DeleteByKey<TKey, TEntity>(TKey key)`: Delete one record from its mapped store.
- `public ValueTask<string> DeleteByKey<TKey>(string objectStoreName, TKey key)`: Delete one record by primary key.
- `public ValueTask<string> DeleteIndexedDb()`: Close and delete the database. Other tabs must release their connections.
- `public void Dispose()`: Close the connection and release its browser handle.
- `public ValueTask<List<TEntity>> GetAll<TEntity>()`: Read all mapped records in ascending primary key order.
- `public ValueTask<List<TEntity>> GetAll<TEntity>(string objectStoreName)`: Read all records in ascending primary key order.
- `public Task<JSObject> GetAllObjects(string name)`: Read all records as a native array without a JSON round trip. The caller owns the returned handle.
- `public ValueTask<List<TEntity>> GetByIndex<TKey, TEntity>(TKey lowerBound, TKey upperBound, string dbIndex, bool isRange)`: Read a range or exact match from a mapped secondary index.
- `public ValueTask<List<TEntity>> GetByIndex<TKey, TEntity>(string objectStoreName, TKey lowerBound, TKey upperBound, string dbIndex, bool isRange)`: Read an inclusive index range or an exact match on the lower bound.
- `public ValueTask<TEntity> GetByKey<TKey, TEntity>(TKey key)`: Read a record from its mapped store.
- `public ValueTask<TEntity> GetByKey<TKey, TEntity>(string objectStoreName, TKey key)`: Read a record by primary key or return the default value.
- `public ValueTask<TIndex> GetMaxIndex<TIndex, TEntity>(string dbIndex)`: Read the largest index value in the mapped store.
- `public ValueTask<TIndex> GetMaxIndex<TIndex>(string objectStoreName, string dbIndex)`: Read the largest index value or return the default value if empty.
- `public ValueTask<TKey> GetMaxKey<TKey, TEntity>()`: Read the largest key value in the mapped store.
- `public ValueTask<TKey> GetMaxKey<TKey>(string objectStoreName)`: Read the largest key value or return the default value if empty.
- `public ValueTask<TIndex> GetMinIndex<TIndex, TEntity>(string dbIndex)`: Read the smallest index value in the mapped store.
- `public ValueTask<TIndex> GetMinIndex<TIndex>(string objectStoreName, string dbIndex)`: Read the smallest index value or return the default value if empty.
- `public ValueTask<TKey> GetMinKey<TKey, TEntity>()`: Read the smallest key value in the mapped store.
- `public ValueTask<TKey> GetMinKey<TKey>(string objectStoreName)`: Read the smallest key value or return the default value if empty.
- `public Task<JSObject> GetObject<TKey>(string name, TKey key)`: Read a structured-clone object such as an ArrayBuffer or Map. The caller owns the returned handle. Missing records throw.
- `public ValueTask<List<TEntity>> GetRange<TKey, TEntity>(TKey lowerBound, TKey upperBound)`: Read an inclusive primary key range from the mapped store.
- `public ValueTask<List<TEntity>> GetRange<TKey, TEntity>(string objectStoreName, TKey lowerBound, TKey upperBound)`: Read an inclusive primary key range.
- `public ValueTask<int> OpenIndexedDb()`: Create, open or upgrade this database. Repeated opens of a live connection return its current ID.
- `public ValueTask<string> UpdateItems<TEntity>(List<TEntity> items)`: Insert or replace records in the mapped store.
- `public ValueTask<string> UpdateItems<TEntity>(string objectStoreName, List<TEntity> items)`: Insert or replace records by inline key.
- `public ValueTask<string> UpdateItemsByKey<TEntity>(List<TEntity> items, List<int> keys)`: Write to the mapped store using external numeric keys.
- `public ValueTask<string> UpdateItemsByKey<TEntity>(string objectStoreName, List<TEntity> items, List<int> keys)`: Insert or replace records by external numeric keys.
- `public Task WriteTransaction(string[] stores, Action<IndexedDbInterop.WriteBatch> enqueue)`: Queue writes synchronously across the named stores. Await the returned task for the commit. Throwing in the callback or failing any request rolls back all stores in this transaction.

## IndexedDbInterop.WriteBatch

```csharp
public sealed class IndexedDbInterop.WriteBatch
```

Write requests valid only during the synchronous transaction callback.

- `public void Delete<TKey>(string name, TKey key)`: Delete one key.
- `public void DeleteRange<TKey>(string name, TKey lower, TKey upper)`: Delete an inclusive range, including compound keys.
- `public void Put<T>(string name, T value)`: Insert or replace a JSON record using the store's inline key.
- `public void PutObject(string name, JSObject value)`: Store a browser object with an inline key. The caller retains the handle.
- `public void PutObject<TKey>(string name, JSObject value, TKey key)`: Store a browser object with an explicit external key. The caller retains the handle.

## IndexedDbOptions

```csharp
public class IndexedDbOptions
```

Schema and source-generated JSON metadata for one database.

- `public IndexedDbOptions(IndexedDbDatabaseModel database, JsonSerializerContext json = null)`: Schema and source-generated JSON metadata for one database.
- `public IndexedDbDatabaseModel Database { get; }`: Database schema.
- `public JsonSerializerContext Json { get; }`: Entity serializer context. Primitive keys are supported by default.

## IndexedDbOptions<TContext>

```csharp
public sealed class IndexedDbOptions<TContext> : IndexedDbOptions
```

Distinct option type for each database registered in a NetWasm.UI app.

- `public IndexedDbOptions(IndexedDbDatabaseModel database, JsonSerializerContext json = null)`: Distinct option type for each database registered in a NetWasm.UI app.

## IndexedDbOptionsBuilder

```csharp
public sealed class IndexedDbOptionsBuilder
```

Build options for a database instance without a service provider.

- `public IndexedDbOptionsBuilder()`
- `public IndexedDbOptions Options { get; }`: Current configuration.
- `public IndexedDbOptionsBuilder UseDatabase(IndexedDbDatabaseModel database, JsonSerializerContext json = null)`: Configure the database and entity mappings.
