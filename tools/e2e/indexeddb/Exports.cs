using System;
using System.Runtime.InteropServices.JavaScript;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using DnetIndexedDb;
using DnetIndexedDb.Fluent;
using DnetIndexedDb.Models;

public sealed partial class Player
{
    [IndexDbKey(AutoIncrement = true)] public int Id { get; set; }
    [IndexDbIndex(Unique = true)] public string Name { get; set; } = "";
    [IndexDbIndex] public int Score { get; set; }
    [IndexDbIndex(MultiEntry = true)] public string[] Teams { get; set; } = [];
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(Player))]
internal partial class Data : JsonSerializerContext { }

public static partial class Exports
{
    private static IndexedDbInterop Players(string name)
    {
        var model = new IndexedDbDatabaseModel().WithName(name).UseKeyGenerator();
        model.AddStore<Player>();
        return new IndexedDbInterop(new IndexedDbOptionsBuilder().UseDatabase(model, Data.Default).Options);
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }

    [JSExport("insert")]
    public static async Task<int> Insert()
    {
        using var db = Players("league");
        int id = await db.OpenIndexedDb();
        Check(db.IsOpen && await db.OpenIndexedDb() == id, "Repeated open");
        var first = new Player { Id = 999, Name = "Ana", Score = 2, Teams = ["red", "blue"] };
        Check(await db.AddItems<Player>([first, new() { Name = "José", Score = 5, Teams = ["red"] }]) == "DB_DATA_ADDED",
            "Insert status");
        Check(first.Id == 999, "The original object must be unchanged");
        await db.AddItems<Player>("Player", [new() { Name = "王", Score = 3 }]);
        db.CloseIndexedDb();
        Check(!db.IsOpen, "Close");
        await db.OpenIndexedDb();
        return (await db.GetAll<Player>()).Count;
    }

    [JSExport("query")]
    public static async Task<string> Query()
    {
        using var db = Players("league");
        await db.OpenIndexedDb();
        var rows = await db.GetAll<Player>("Player");
        Check(rows.Count == 3 && rows[0].Name == "Ana" && rows[2].Name == "王", "Persisted rows");
        Check(await db.GetMaxKey<int, Player>() == 3 && await db.GetMinKey<int>("Player") == 1, "Key extents");
        Check(await db.GetMaxIndex<int>("Player", "score") == 5 && await db.GetMinIndex<int, Player>("score") == 2, "Index extents");
        var range = await db.GetRange<int, Player>(2, 3);
        Check(range.Count == 2 && range[0].Name == "José" && range[1].Id == 3, "Key bounds");
        var red = await db.GetByIndex<string, Player>("red", null, "teams", false);
        Check(red.Count == 2 && red[1].Name == "José", "Exact multi-entry match");
        var scores = await db.GetByIndex<int, Player>("Player", 2, 3, "score", true);
        Check(scores.Count == 2 && scores[0].Id == 1 && scores[1].Id == 3, "Inclusive index range");
        return (await db.GetByKey<int, Player>(2))!.Name;
    }

    [JSExport("change")]
    public static async Task<string> Change()
    {
        using var db = Players("league");
        await db.OpenIndexedDb();
        var player = (await db.GetByKey<int, Player>("Player", 2))!;
        player.Name = "Luz";
        Check(await db.UpdateItems<Player>([player]) == "DB_DATA_UPDATED", "Update status");
        Check((await db.GetByKey<int, Player>(2))?.Name == "Luz", "Update by ID");
        bool aborted = false;
        try { await db.AddItems<Player>([new() { Name = "Rita" }, new() { Name = "Luz" }]); }
        catch (JSException) { aborted = true; }
        Check(aborted && (await db.GetAll<Player>()).Count == 3, "Unique index must roll back earlier requests");
        await db.DeleteByKey<int, Player>(1);
        Check(await db.GetByKey<int, Player>(1) == null, "Missing key");
        await db.DeleteAll<Player>();
        Check((await db.GetAll<Player>()).Count == 0 && await db.GetMaxIndex<string, Player>("name") == null, "Empty index");
        return await db.DeleteIndexedDb();
    }

    [JSExport("atomic")]
    public static async Task<int> Atomic(JSObject buffer)
    {
        using var weights = buffer;
        var model = new IndexedDbDatabaseModel().WithName("atomic");
        model.AddStore("catalog").WithKey("id").AddUniqueIndex("name");
        model.AddStore("weights").WithExternalKey();
        using var db = new IndexedDbInterop(model, Data.Default);
        await db.OpenIndexedDb();
        await db.AddItems<Player>("catalog", [new() { Id = 1, Name = "Ana" }]);
        string[] stores = ["catalog", "weights"];
        try
        {
            await db.WriteTransaction(stores, batch =>
            {
                batch.PutObject("weights", weights, "model");
                batch.Put("catalog", new Player { Id = 2, Name = "Ana" });
            });
            throw new InvalidOperationException("Duplicate name accepted");
        }
        catch (JSException) { }
        using var empty = await db.GetAllObjects("weights");
        Check(empty.GetPropertyAsInt32("length") == 0, "A failed descriptor left orphan weights");
        try
        {
            await db.WriteTransaction(stores, batch =>
            {
                batch.Delete("catalog", 1);
                throw new ArgumentException("Cancelled");
            });
            throw new InvalidOperationException("Callback exception lost");
        }
        catch (ArgumentException) { }
        Check((await db.GetByKey<int, Player>("catalog", 1))?.Name == "Ana", "Cancelled delete was committed");
        await db.WriteTransaction(stores, batch =>
        {
            batch.PutObject("weights", weights, "model");
            batch.Put("catalog", new Player { Id = 2, Name = "Luz" });
        });
        Check((await db.GetAll<Player>("catalog")).Count == 2, "Descriptor missing after retry");
        using var restored = await db.GetObject("weights", "model");
        return restored.GetPropertyAsInt32("byteLength");
    }

    [JSExport("independent")]
    public static async Task<string> Independent()
    {
        var model = new IndexedDbDatabaseModel().WithName("external");
        model.AddStore("values").For<string>().WithAutoIncrementingKey();
        using var db = new IndexedDbInterop(model);
        using var other = Players("separate");
        await Task.WhenAll(db.OpenIndexedDb().AsTask(), other.OpenIndexedDb().AsTask());
        await db.UpdateItemsByKey<string>(["two", "one"], [2, 1]);
        await other.AddItems<Player>([new() { Name = "Lia" }]);
        await db.UpdateItemsByKey<string>("values", ["updated"], [1]);
        Check((await db.GetByKey<int, Player>("values", 99)) == null, "Absent external key");
        Check((await db.GetRange<int, string>("values", 1, 2))[0] == "updated", "External key order");
        Check(await db.GetMinKey<int, string>() == 1 && await db.GetMaxKey<int>("values") == 2, "External key extrema");
        await db.DeleteByKey("values", 2);
        await db.DeleteAll("values");
        await db.DeleteIndexedDb();
        return (await other.GetByKey<int, Player>(1))!.Name;
    }

    [JSExport("legacy")]
    public static async Task<string> Legacy()
    {
        var model = new IndexedDbDatabaseModel
        {
            Name = "oldLeague",
            Version = 1,
            Stores = [new IndexedDbStore
            {
                Name = "player",
                Key = new() { KeyPath = "id", AutoIncrement = true },
                Indexes = [new IndexedDbIndex { Name = "name", Definition = new() { Unique = true } }]
            }]
        };
        using var db = new IndexedDbInterop(model, Data.Default);
        await db.OpenIndexedDb();
        var rows = await db.GetByIndex<string, Player>("player", "Júlia", null, "name", false);
        Check(rows.Count == 1 && rows[0].Id == 42 && rows[0].Score == 8, "Legacy row");
        rows[0].Score++;
        await db.UpdateItems("player", rows);
        var original = await db.GetByKey<int, System.Text.Json.JsonElement>("player", 42);
        return original.GetProperty("name").GetString()!;
    }

    [JSExport("migrate")]
    public static async Task<string> Migrate()
    {
        var model = new IndexedDbDatabaseModel { Name = "migrations", Version = 1 };
        model.AddStore("roster").WithKey("Name").AddIndex("Score");
        model.AddStore("archive");
        using var first = new IndexedDbInterop(model, Data.Default);
        await first.OpenIndexedDb();
        await first.AddItems<Player>("roster", [new() { Name = "Mia", Score = 7 }]);
        var next = new IndexedDbDatabaseModel().WithName(model.Name).WithVersion(2);
        next.AddStore("roster").WithKey("Name").AddUniqueIndex("Score").AddIndex("Id");
        using var second = new IndexedDbInterop(next, Data.Default);
        await second.OpenIndexedDb();
        Check(!first.IsOpen, "Version change must close old connection");
        Check(await second.GetMaxIndex<int>("roster", "id") == 0, "New index for old record");
        var bad = new IndexedDbDatabaseModel().WithName(next.Name).WithVersion(3);
        bad.AddStore("roster").WithKey("Id");
        using var invalid = new IndexedDbInterop(bad, Data.Default);
        bool failed = false;
        try { await invalid.OpenIndexedDb(); }
        catch (InvalidOperationException) { failed = true; }
        Check(failed, "An incompatible key must not destroy existing rows");
        await second.OpenIndexedDb();
        return (await second.GetByKey<string, Player>("roster", "Mia"))!.Name;
    }

    [JSExport("prune")]
    public static async Task<int> Prune()
    {
        var next = new IndexedDbDatabaseModel { Name = "migrations", Version = 3, PruneOnUpgrade = true };
        next.AddStore("roster").WithKey("Name").AddIndex("Id");
        using var db = new IndexedDbInterop(next, Data.Default);
        await db.OpenIndexedDb();
        return (await db.GetAll<Player>("roster"))[0].Score;
    }
}
