# Dnet.NetWasm.Components.DatePickerWeek.Infrastructure.Interfaces

Assembly `Dnet.NetWasm`. [Index](../README.md)

## IDatePickerWeekService

```csharp
public interface IDatePickerWeekService
```

Kept for compatibility with Dnet.Blazor, where it is declared with the date picker's `CalendarDay` and nothing implements it. net10.0 build only, like the date picker (ADR-0011).

- `void UdateList(List<CalendarDay> days)`: Updates the days (the name keeps Dnet.Blazor's spelling).
- `event Action<List<CalendarDay>> OnUpdateDays`: Raised by `IDatePickerWeekService.UdateList`.
