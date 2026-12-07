# Dnet.NetWasm.Components.Grid.Virtualize

Assembly `Dnet.NetWasm`. [Index](../README.md)

## ItemsProviderDelegate<TItem>

```csharp
public delegate ValueTask<ItemsProviderResult<TItem>> ItemsProviderDelegate<TItem>(ItemsProviderRequest request)
```

A function that provides items to a virtualized source.

## ItemsProviderRequest

```csharp
public struct ItemsProviderRequest
```

Represents a request to an `ItemsProviderDelegate`.

- `public ItemsProviderRequest(int startIndex, int count, CancellationToken cancellationToken)`: Constructs a new `ItemsProviderRequest` instance.
- `public CancellationToken CancellationToken { get; }`: The `CancellationToken` used to relay cancellation of the request.
- `public int Count { get; }`: The requested number of items to be provided. The actual number of provided items does not need to match this value.
- `public int StartIndex { get; }`: The start index of the data segment requested.

## ItemsProviderResult<TItem>

```csharp
public struct ItemsProviderResult<TItem>
```

Represents the result of a `ItemsProviderDelegate`.

- `public ItemsProviderResult(IEnumerable<TItem> items, int totalItemCount)`: Instantiates a new `ItemsProviderResult` instance.
- `public IEnumerable<TItem> Items { get; }`: The items to provide.
- `public int TotalItemCount { get; }`: The total item count in the source generating the items provided.

## PlaceholderContext

```csharp
public struct PlaceholderContext
```

Contains context for a placeholder in a virtualized list.

- `public PlaceholderContext(int index, float size = 0)`: Constructs a new `PlaceholderContext` instance.
- `public int Index { get; }`: The item index of the placeholder.
- `public float Size { get; }`: The size of the placeholder in pixels.
