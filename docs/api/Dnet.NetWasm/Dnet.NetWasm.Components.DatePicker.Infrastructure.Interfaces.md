# Dnet.NetWasm.Components.DatePicker.Infrastructure.Interfaces

Assembly `Dnet.NetWasm`. [Index](../README.md)

## IDatePickerService

```csharp
public interface IDatePickerService
```

Kept for compatibility with Dnet.Blazor's earlier picker.

- `void UdateList(List<CalendarDay> days)`: Raises `IDatePickerService.OnUpdateDays` (the misspelling is Dnet.Blazor's).
- `event Action<List<CalendarDay>> OnUpdateDays`: The days changed.

## IDnetDateRangeSelectionStrategy

```csharp
public interface IDnetDateRangeSelectionStrategy
```

Controls how date clicks and pointer previews construct a range.

- `DnetDateRange CreatePreview(DateOnly? activeDate, DnetDateRange currentRange)`: The range previewed while the pointer is over `activeDate`.
- `DnetDateRange SelectionFinished(DateOnly? date, DnetDateRange currentRange)`: The range after the user chose `date`.
