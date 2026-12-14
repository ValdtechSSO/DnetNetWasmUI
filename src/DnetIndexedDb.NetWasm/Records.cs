using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using System.Threading.Tasks;

namespace DnetIndexedDb;

[JsonSerializable(typeof(int))]
[JsonSerializable(typeof(long))]
[JsonSerializable(typeof(double))]
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(Guid))]
[JsonSerializable(typeof(JsonElement))]
internal partial class Primitives : JsonSerializerContext { }

public partial class IndexedDbInterop
{
    private JsonTypeInfo<T> Mapping<T>() =>
        (json?.GetTypeInfo(typeof(T)) ?? Primitives.Default.GetTypeInfo(typeof(T))) as JsonTypeInfo<T>
        ?? throw new InvalidOperationException("Add the type to the database JsonSerializerContext with JsonSerializable.");

    private string Key<T>(T key)
    {
        if (key == null) throw new ArgumentNullException(nameof(key));
        if (key is long number && (number < -9007199254740991L || number > 9007199254740991L))
            throw new ArgumentOutOfRangeException(nameof(key), "Use a string key outside the exact JavaScript integer range.");
        return JsonSerializer.Serialize(key, Mapping<T>());
    }

    private static string WithoutKey<T>(T item, JsonTypeInfo<T> mapping, string keyPath)
    {
        using var buffer = new MemoryStream();
        using var writer = new Utf8JsonWriter(buffer);
        var record = JsonSerializer.SerializeToElement(item, mapping);
        writer.WriteStartObject();
        foreach (var property in record.EnumerateObject())
            if (!property.NameEquals(keyPath)) property.WriteTo(writer);
        writer.WriteEndObject();
        writer.Flush();
        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    // Queue every request synchronously before awaiting the transaction's completion.
    private async ValueTask<string> Write<T>(string name, List<T> items, bool add, List<int>? keys = null)
    {
        if (keys != null && keys.Count != items.Count) throw new ArgumentException("Supply one key per record.");
        var store = model.Stores.Find(s => s.Name == name) ?? throw new ArgumentException("Unknown store " + name);
        var mapping = Mapping<T>();
        var strip = add && model.UseKeyGenerator && store.Key.AutoIncrement && store.Key.KeyPath.Length > 0;
        using var target = Browser.Begin(Database, name, "readwrite");
        try
        {
            for (int i = 0; i < items.Count; i++)
            {
                string value = strip ? WithoutKey(items[i], mapping, store.Key.KeyPath) : JsonSerializer.Serialize(items[i], mapping);
                Browser.Write(target, add ? "add" : "put", value, keys == null ? "" : Key(keys[i]));
            }
        }
        catch
        {
            Browser.Abort(target);
            throw;
        }
        await Browser.Finish(target, null);
        return add ? "DB_DATA_ADDED" : "DB_DATA_UPDATED";
    }

    private async ValueTask<string> Erase(string name, string key)
    {
        using var target = Browser.Begin(Database, name, "readwrite");
        Browser.Erase(target, key);
        await Browser.Finish(target, null);
        return "DB_DELETEOBJECT_SUCCESS";
    }

    private async ValueTask<string> Read(string store, string operation, string index, string lower, string upper)
    {
        using var target = Browser.Begin(Database, store, "readonly");
        using var request = Browser.Read(target, operation, index, lower, upper);
        return await Browser.Finish(target, request);
    }

    private async ValueTask<T?> Single<T>(string store, string operation, string index = "", string key = "")
    {
        var result = await Read(store, operation, index, key, "");
        return result == "null" ? default : JsonSerializer.Deserialize(result, Mapping<T>());
    }

    private async ValueTask<List<T>> Many<T>(string store, string index = "", string lower = "", string upper = "")
    {
        var mapping = Mapping<T>();
        using var result = JsonDocument.Parse(await Read(store, "getAll", index, lower, upper));
        var items = new List<T>(result.RootElement.GetArrayLength());
        foreach (var item in result.RootElement.EnumerateArray()) items.Add(item.Deserialize(mapping)!);
        return items;
    }
}
