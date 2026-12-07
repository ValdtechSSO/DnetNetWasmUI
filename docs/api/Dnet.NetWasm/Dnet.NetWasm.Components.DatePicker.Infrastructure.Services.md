# Dnet.NetWasm.Components.DatePicker.Infrastructure.Services

Assembly `Dnet.NetWasm`. [Index](../README.md)

## DatePickerService

```csharp
public class DatePickerService
```

Channel of Dnet.Blazor's earlier picker panel, kept for its legacy parameters.

- `public DatePickerService()`
- `public void ResetCalendar()`: Raises `DatePickerService.OnResetCalendar`.
- `public void UdateDays(List<CalendarDay> days)`: Raises `DatePickerService.OnUpdateList` (the misspelling is Dnet.Blazor's).
- `public void UpdateSelectedDay(CalendarDay day)`: Raises `DatePickerService.OnDaySelected`.
- `public event Action<CalendarDay> OnDaySelected`: A day was chosen.
- `public event Action OnResetCalendar`: The calendar was reset.
- `public event Action<List<CalendarDay>> OnUpdateList`: The days changed.

## DefaultDateRangeSelectionStrategy

```csharp
public sealed class DefaultDateRangeSelectionStrategy : IDnetDateRangeSelectionStrategy
```

Selects the start first and completes the range with the next date.

- `public DefaultDateRangeSelectionStrategy()`
- `public DnetDateRange CreatePreview(DateOnly? activeDate, DnetDateRange currentRange)`: The range previewed while the pointer is over `activeDate`.
- `public DnetDateRange SelectionFinished(DateOnly? date, DnetDateRange currentRange)`: The range after the user chose `date`.
