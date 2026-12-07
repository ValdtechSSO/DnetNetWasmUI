# Dnet.NetWasm.Components.DatePickerWeek.Infrastructure.Services

Assembly `Dnet.NetWasm`. [Index](../README.md)

## DatePickerWeekService

```csharp
public class DatePickerWeekService
```

The channel between a `DnetDatePickerWeek` and its `DnetDatePickerWeekPanel`.

- `public DatePickerWeekService()`
- `public void UdateDays(List<CalendarDay> days)`: Raises `DatePickerWeekService.OnUpdateList` (the name keeps Dnet.Blazor's spelling).
- `public void UpdateSelectedDay(List<CalendarDay> days)`: Raises `DatePickerWeekService.OnDaySelected`.
- `public event Action<List<CalendarDay>> OnDaySelected`: Raised with the seven days of the week the user chose in the panel.
- `public event Action<List<CalendarDay>> OnUpdateList`: Raised by `DatePickerWeekService.UdateDays`.
