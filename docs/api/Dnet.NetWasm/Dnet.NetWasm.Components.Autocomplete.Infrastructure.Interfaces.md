# Dnet.NetWasm.Components.Autocomplete.Infrastructure.Interfaces

Assembly `Dnet.NetWasm`. [Index](../README.md)

## IAutoCompleteListService<TItem>

```csharp
public interface IAutoCompleteListService<TItem>
```

Kept for compatibility with Dnet.Blazor.

- `void UdateList(List<TItem> items)`: Raises `IAutoCompleteListService.OnUpdateList`.
- `event Action<List<TItem>> OnUpdateList`: The suggestions changed.
