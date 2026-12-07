# Dnet.NetWasm.Components.DatePickerWeekRaw.Infrastructure.Models

Assembly `Dnet.NetWasm`. [Index](../README.md)

## CalendarDay

```csharp
public class CalendarDay
```

A day of a `DnetDatePickerWeekRaw`.

- `public CalendarDay()`
- `public DateTime Date { get; set; }`: The date.
- `public int DayIndex { get; set; }`: The position in the grid.
- `public string DayName { get; set; }`: The day's English name.
- `public int DayNumber { get; set; }`: The day of the month.
- `public int DayWeek { get; set; }`: The day of the week (0 = Sunday).
- `public string FormattedDate { get; set; }`: The date as `yyyy-MM-dd`.
- `public bool IsSelected { get; set; }`: Whether its week is selected.
- `public bool IsToday { get; set; }`: Whether it is today.
- `public int Month { get; set; }`: The month.
- `public int WeekOfYear { get; set; }`: The week of the year (weeks start on Monday; the first week contains January 1).
- `public int Year { get; set; }`: The year.

## DatePickerConfig

```csharp
public class DatePickerConfig
```

Kept for compatibility with Dnet.Blazor.

- `public DatePickerConfig()`
- `public string BackdropClass { get; set; }`: The backdrop class.
- `public string DialogClass { get; set; }`: The dialog class.
- `public bool HasBackdrop { get; set; }`: Whether the overlay has a backdrop.
- `public bool HasTransparentBackdrop { get; set; }`: Whether the backdrop is transparent.
- `public string Height { get; set; }`: The height.
- `public string MaxHeight { get; set; }`: The maximum height.
- `public string MaxWidth { get; set; }`: The maximum width.
- `public string MinHeight { get; set; }`: The minimum height.
- `public string MinWidth { get; set; }`: The minimum width.
- `public int OverlayReferenceId { get; set; }`: The overlay reference id.
- `public string PanelClass { get; set; }`: The panel class.
- `public string Title { get; set; }`: The title.
- `public string Width { get; set; }`: The width.
