using System.Collections.Generic;
using System.Threading.Tasks;

namespace DnetIndexedDb;

public partial class IndexedDbInterop
{
    /// <summary>Insert records atomically. Duplicate keys abort the whole batch.</summary>
    public ValueTask<string> AddItems<TEntity>(string objectStoreName, List<TEntity> items) =>
        Write(objectStoreName, items, true);

    /// <summary>Insert records in the mapped store.</summary>
    public ValueTask<string> AddItems<TEntity>(List<TEntity> items) => AddItems(Store<TEntity>(), items);

    /// <summary>Insert or replace records by inline key.</summary>
    public ValueTask<string> UpdateItems<TEntity>(string objectStoreName, List<TEntity> items) =>
        Write(objectStoreName, items, false);

    /// <summary>Insert or replace records in the mapped store.</summary>
    public ValueTask<string> UpdateItems<TEntity>(List<TEntity> items) => UpdateItems(Store<TEntity>(), items);

    /// <summary>Insert or replace records by external numeric keys.</summary>
    public ValueTask<string> UpdateItemsByKey<TEntity>(string objectStoreName, List<TEntity> items, List<int> keys) =>
        Write(objectStoreName, items, false, keys);

    /// <summary>Write to the mapped store using external numeric keys.</summary>
    public ValueTask<string> UpdateItemsByKey<TEntity>(List<TEntity> items, List<int> keys) =>
        UpdateItemsByKey(Store<TEntity>(), items, keys);

    /// <summary>Read a record by primary key or return the default value.</summary>
    public ValueTask<TEntity?> GetByKey<TKey, TEntity>(string objectStoreName, TKey key) =>
        Single<TEntity>(objectStoreName, "get", key: Key(key));

    /// <summary>Read a record from its mapped store.</summary>
    public ValueTask<TEntity?> GetByKey<TKey, TEntity>(TKey key) => GetByKey<TKey, TEntity>(Store<TEntity>(), key);

    /// <summary>Delete one record by primary key.</summary>
    public ValueTask<string> DeleteByKey<TKey>(string objectStoreName, TKey key) => Erase(objectStoreName, Key(key));

    /// <summary>Delete one record from its mapped store.</summary>
    public ValueTask<string> DeleteByKey<TKey, TEntity>(TKey key) => DeleteByKey(Store<TEntity>(), key);

    /// <summary>Clear the named object store.</summary>
    public ValueTask<string> DeleteAll(string objectStoreName) => Erase(objectStoreName, "");

    /// <summary>Clear the mapped object store.</summary>
    public ValueTask<string> DeleteAll<TEntity>() => DeleteAll(Store<TEntity>());

    /// <summary>Read all records in ascending primary key order.</summary>
    public ValueTask<List<TEntity>> GetAll<TEntity>(string objectStoreName) => Many<TEntity>(objectStoreName);

    /// <summary>Read all mapped records in ascending primary key order.</summary>
    public ValueTask<List<TEntity>> GetAll<TEntity>() => GetAll<TEntity>(Store<TEntity>());

    /// <summary>Read an inclusive primary key range.</summary>
    public ValueTask<List<TEntity>> GetRange<TKey, TEntity>(string objectStoreName, TKey lowerBound, TKey upperBound) =>
        Many<TEntity>(objectStoreName, lower: Key(lowerBound), upper: Key(upperBound));

    /// <summary>Read an inclusive primary key range from the mapped store.</summary>
    public ValueTask<List<TEntity>> GetRange<TKey, TEntity>(TKey lowerBound, TKey upperBound) =>
        GetRange<TKey, TEntity>(Store<TEntity>(), lowerBound, upperBound);

    /// <summary>Read an inclusive index range or an exact match on the lower bound.</summary>
    public ValueTask<List<TEntity>> GetByIndex<TKey, TEntity>(string objectStoreName, TKey lowerBound, TKey? upperBound, string dbIndex, bool isRange) =>
        Many<TEntity>(objectStoreName, dbIndex, Key(lowerBound), isRange ? Key(upperBound) : "");

    /// <summary>Read a range or exact match from a mapped secondary index.</summary>
    public ValueTask<List<TEntity>> GetByIndex<TKey, TEntity>(TKey lowerBound, TKey? upperBound, string dbIndex, bool isRange) =>
        GetByIndex<TKey, TEntity>(Store<TEntity>(), lowerBound, upperBound, dbIndex, isRange);

    /// <summary>Read the largest index value or return the default value if empty.</summary>
    public ValueTask<TIndex?> GetMaxIndex<TIndex>(string objectStoreName, string dbIndex) =>
        Single<TIndex>(objectStoreName, "prev", dbIndex);

    /// <summary>Read the largest index value in the mapped store.</summary>
    public ValueTask<TIndex?> GetMaxIndex<TIndex, TEntity>(string dbIndex) =>
        GetMaxIndex<TIndex>(Store<TEntity>(), dbIndex);

    /// <summary>Read the largest key value or return the default value if empty.</summary>
    public ValueTask<TKey?> GetMaxKey<TKey>(string objectStoreName) =>
        Single<TKey>(objectStoreName, "prev");

    /// <summary>Read the largest key value in the mapped store.</summary>
    public ValueTask<TKey?> GetMaxKey<TKey, TEntity>() =>
        GetMaxKey<TKey>(Store<TEntity>());

    /// <summary>Read the smallest index value or return the default value if empty.</summary>
    public ValueTask<TIndex?> GetMinIndex<TIndex>(string objectStoreName, string dbIndex) =>
        Single<TIndex>(objectStoreName, "next", dbIndex);

    /// <summary>Read the smallest index value in the mapped store.</summary>
    public ValueTask<TIndex?> GetMinIndex<TIndex, TEntity>(string dbIndex) =>
        GetMinIndex<TIndex>(Store<TEntity>(), dbIndex);

    /// <summary>Read the smallest key value or return the default value if empty.</summary>
    public ValueTask<TKey?> GetMinKey<TKey>(string objectStoreName) =>
        Single<TKey>(objectStoreName, "next");

    /// <summary>Read the smallest key value in the mapped store.</summary>
    public ValueTask<TKey?> GetMinKey<TKey, TEntity>() =>
        GetMinKey<TKey>(Store<TEntity>());

}
