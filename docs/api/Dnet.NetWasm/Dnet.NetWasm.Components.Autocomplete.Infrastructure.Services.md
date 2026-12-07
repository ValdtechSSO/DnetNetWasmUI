# Dnet.NetWasm.Components.Autocomplete.Infrastructure.Services

Assembly `Dnet.NetWasm`. [Index](../README.md)

## AutoCompleteListService<TItem>

```csharp
public class AutoCompleteListService<TItem>
```

Channel between an autocomplete and its panel.

- `public AutoCompleteListService()`
- `public void UdateList(List<TItem> items)`: Raises `AutoCompleteListService.OnUpdateList` (the misspelling is Dnet.Blazor's).
- `public void UpdateCurrentValue(string currentValue)`: Raises `AutoCompleteListService.OnUpdateCurrentValueFrontDialog`.
- `public void UpdateSelectedItem(TItem item)`: Raises `AutoCompleteListService.OnItemSelected`.
- `public event Action<TItem> OnItemSelected`: A suggestion was chosen.
- `public event Action<string> OnUpdateCurrentValueFrontDialog`: Text was typed in the panel's search field.
- `public event Action<List<TItem>> OnUpdateList`: The suggestions changed.
