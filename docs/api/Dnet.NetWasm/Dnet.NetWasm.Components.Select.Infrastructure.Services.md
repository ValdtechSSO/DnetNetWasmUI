# Dnet.NetWasm.Components.Select.Infrastructure.Services

Assembly `Dnet.NetWasm`. [Index](../README.md)

## SelectService<TItem>

```csharp
public class SelectService<TItem>
```

Channel from a select's panel back to the select.

- `public SelectService()`
- `public void UdateList(List<TItem> items)`: Raises `SelectService.OnUpdateList` (the misspelling is Dnet.Blazor's).
- `public void UpdateSelectedItem(TItem item)`: Raises `SelectService.OnItemSelected`.
- `public void UpdateSelectedItems(List<RowNode<TItem>> items)`: Raises `SelectService.OnSelectionChange`.
- `public event Action<TItem> OnItemSelected`: An item was chosen (single selection).
- `public event Action<List<RowNode<TItem>>> OnSelectionChange`: The selected options changed (multi-select).
- `public event Action<List<TItem>> OnUpdateList`: The list of items changed.
