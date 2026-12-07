# Dnet.NetWasm.Components.Select.Infrastructure.Interfaces

Assembly `Dnet.NetWasm`. [Index](../README.md)

## ISelectService<TItem>

```csharp
public interface ISelectService<TItem>
```

Kept for compatibility with Dnet.Blazor.

- `void UdateList(List<TItem> items)`: Raises `ISelectService.OnUpdateList`.
- `event Action<List<TItem>> OnUpdateList`: The list of items changed.
