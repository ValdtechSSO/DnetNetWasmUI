# Dnet.NetWasm.Components.DatePickerWeekRaw

Assembly `Dnet.NetWasm`. [Index](../README.md)

## DnetDatePickerWeekRaw

```csharp
public sealed class DnetDatePickerWeekRaw : Component
```

An inline calendar that selects a whole week (Monday to Sunday). Port of Dnet.Blazor's `DnetDatePickerWeekRaw`.

- `public DnetDatePickerWeekRaw()`
- `public Prop<DnetCulture> Culture { get; set; }`: Names and patterns; defaults to the library's language.
- `public IReadOnlyList<CalendarDay> Days { get; }`: The 42 days shown (Dnet.Blazor's `_days`). Tracked.
- `public string Format { get; set; }`: Kept for compatibility (Dnet.Blazor 6.2.1 does not use it).
- `public Action<List<CalendarDay>> OnWeekSelected { get; set; }`: Raised with the seven days of the week the user chose.
- `public void GetMonthDaysWithFullWeeks(int year, int month)`: Shows the 42 days from the Monday before the first of `month` (Dnet.Blazor's algorithm).
- `public List<CalendarDay> GetWeekDays(CalendarDay selectedDay, List<CalendarDay> allDays)`: The days of `allDays` in the Monday-to-Sunday week of `selectedDay`.
- `public string GetWeekInterval(CalendarDay selectedDay, List<CalendarDay> allDays)`: The week of `selectedDay` written as `year MMMM dd - MMMM dd` with `DnetDatePickerWeekRaw.Culture`.
- `public void SelectWeekDays(CalendarDay selectedDay)`: Marks the shown days of the week of `selectedDay` as selected.
- `public void UpdateValue(string dayValue)`: Selects the week of `dayValue` (a date the culture can read), as Dnet.Blazor's `UpdateValue`.
