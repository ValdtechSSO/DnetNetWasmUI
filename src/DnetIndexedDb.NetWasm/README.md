# DnetIndexedDb.NetWasm

Port de [DnetIndexedDb 2.4.1](https://github.com/amuste/DnetIndexedDb/tree/fedbafa6a36d815b4874cdac2d18b1104269a967) a C# y NetWasm AOT. Conserva los espacios de nombres `DnetIndexedDb`, `DnetIndexedDb.Models` y `DnetIndexedDb.Fluent`. El paquete incorpora el módulo de acceso al navegador y el generador de esquemas. La aplicación consumidora solo escribe C#.

## Uso

Instala el paquete `DnetIndexedDb.NetWasm` desde el origen NuGet donde hayas generado el paquete. El proyecto de destino debe usar `NetWasm.Sdk` y `net10.0-netwasm`. El SDK incorpora el adaptador al compilar. Elimina las referencias HTML a RxJS y al antiguo script global.

Este ejemplo define un almacén de jugadores, inserta un registro y busca por equipo.

```csharp
using System.Collections.Generic;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using DnetIndexedDb;
using DnetIndexedDb.Fluent;
using DnetIndexedDb.Models;

public sealed partial class Player
{
    [IndexDbKey(AutoIncrement = true)] public int Id { get; set; }
    [IndexDbIndex] public string Team { get; set; } = "";
    public string Name { get; set; } = "";
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(Player))]
internal partial class AppJson : JsonSerializerContext { }

public static class League
{
    public static IndexedDbInterop Create()
    {
        var schema = new IndexedDbDatabaseModel().WithName("league").WithVersion(1).UseKeyGenerator();
        schema.AddStore<Player>("players");
        return new IndexedDbInterop(schema, AppJson.Default);
    }

    public static async Task<List<Player>> Example()
    {
        using var db = Create();
        await db.OpenIndexedDb();
        await db.AddItems<Player>([new() { Name = "Ana", Team = "Azul" }]);
        return await db.GetByIndex<string, Player>("Azul", null, "team", false);
    }
}
```

Para inyectar una conexión en NetWasm.UI, regístrala con `new Services().AddLazy<IndexedDbInterop>(League.Create)`. Si hay varias bases de datos, usa subclases distintas de `IndexedDbInterop` con sus propios modelos y contextos. Llama a `CloseIndexedDb()` para cerrar temporalmente y a `Dispose()` cuando el propietario termine de usar la conexión.

## Configuración y migración

- El generador reconoce clases o registros de referencia de nivel superior, parciales y sin parámetros genéricos, con una propiedad marcada con `IndexDbKey`. Configura el índice de la clave y los atributos `IndexDbIndex` en la compilación. Los nombres se ajustan a camelCase o a `JsonPropertyName`. Si indicas `Name` en un atributo, debe coincidir con la propiedad serializada.
- Puedes configurar el modelo manualmente con `schema.AddStore("players").For<Player>().WithAutoIncrementingKey("Id").AddIndex("Team")`. Con `For<Player>()` puedes omitir el nombre del almacén en las operaciones. Si hay varios almacenes del mismo tipo, indica el nombre en cada llamada.
- Registra cada tipo de entidad en un `JsonSerializerContext`. Se incluyen mapeos básicos para `int`, `long`, `double`, `string`, `Guid` y `JsonElement`. Los registros tipados se almacenan como objetos JSON. Para enteros fuera del intervalo exacto de JavaScript, usa cadenas.
- Conserva el origen web, los nombres de las bases y almacenes, y los nombres serializados de las propiedades para abrir datos anteriores. Sube `Version` para modificar índices o añadir almacenes. Por seguridad, los elementos omitidos permanecen hasta que actives `PruneOnUpgrade` explícitamente. Un cambio incompatible de clave primaria cancela la migración.
- Con `KeyPath` vacío, el navegador genera una clave externa por defecto. Usa `WithExternalKey()` para exigir una clave explícita sin generador, por ejemplo una cadena o un `JsonElement` con una clave compuesta. Usa `UpdateItemsByKey` para escribir con claves externas numéricas. En claves internas autoincrementales, `UseKeyGenerator()` omite la propiedad de clave al insertar. El objeto C# original permanece intacto.
- Los lotes se confirman en una sola transacción. Si falla un registro, se revierte todo el lote. `GetRange` y `GetByIndex` incluyen ambos límites. Para buscar una coincidencia exacta usa `isRange: false`. Si falta una clave o no hay valores para un extremo se devuelve el valor predeterminado del tipo.
- Cada conexión cierra su base al recibir un cambio de versión. Las operaciones de actualización y borrado esperan a que otras pestañas liberen las conexiones. Vuelve a abrir una conexión cerrada con el modelo actualizado.

## Objetos nativos y transacciones entre almacenes

Para conservar un `ArrayBuffer`, un `Map` u otro objeto compatible con clonación estructurada, usa `PutObject`. El llamador conserva la propiedad del `JSObject` que entrega y debe liberar con `using` los resultados de `GetObject` y `GetAllObjects`. Si la clave falta o el valor es primitivo, `GetObject` lanza una excepción.

En una conexión abierta con un catálogo de clave interna y un almacén de pesos con `WithExternalKey()`, puedes guardar ambos objetos juntos.

```csharp
await db.WriteTransaction(["catalog", "weights"], batch =>
{
    batch.PutObject("weights", weights, sha256);
    batch.PutObject("catalog", entry);
});
using var restored = await db.GetObject("weights", sha256);
```

Encola todas las operaciones dentro de la función síncrona. Evita las lambdas `async` y espera a `WriteTransaction` desde fuera. El navegador confirma el conjunto completo o revierte la transacción si falla una solicitud o la función lanza una excepción. `DeleteRange` incluye ambos extremos.

## Desarrollo en este repositorio

Compila con `dotnet pack src/DnetIndexedDb.NetWasm -c Release -o artifacts/indexeddb/packages`. Para consumir desde código fuente, añade la referencia al proyecto de la librería y, si usas atributos, la referencia al proyecto del generador con `OutputItemType="Analyzer"` y `ReferenceOutputAssembly="false"`. Consulta `tools/e2e/indexeddb/IndexedDbSmoke.csproj`.

Ejecuta `tools/e2e/indexeddb/test.sh` para publicar la aplicación de prueba en AOT y comprobar el comportamiento de IndexedDB en Chromium y WebKit. Requiere los navegadores Playwright de las pruebas del repositorio.
