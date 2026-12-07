# Dnet.NetWasm.Components.DatePicker.Infrastructure.Models

Assembly `Dnet.NetWasm`. [Index](../README.md)

## CalendarDay

```csharp
public class CalendarDay
```

A day of Dnet.Blazor's earlier picker API (the legacy panel parameters and `OnDaySelected`).

- `public CalendarDay()`
- `public DateTime Date { get; set; }`: The date.
- `public int DayIndex { get; set; }`: The day of the week (0 = Sunday).
- `public string DayName { get; set; }`: The day's name.
- `public int DayNumber { get; set; }`: The day of the month.
- `public int DayWeek { get; set; }`: The week.
- `public string FormattedDate { get; set; }`: The date as the picker's format writes it.
- `public bool IsSelected { get; set; }`: Whether it is selected.
- `public bool IsToday { get; set; }`: Whether it is today.
- `public int Month { get; set; }`: The month.
- `public int Year { get; set; }`: The year.

## DatePickerConfig

```csharp
public class DatePickerConfig
```

Kept for compatibility with Dnet.Blazor's earlier picker.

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

## DnetCalendarCellContext

```csharp
public sealed record DnetCalendarCellContext
```

Describes a day cell rendered by `DnetCalendar`.

- `public DnetCalendarCellContext(DateOnly Date, bool IsDisabled, bool IsToday, bool IsSelected, bool IsRangeStart, bool IsRangeEnd, bool IsInRange, bool IsInPreview, bool IsInComparisonRange)`: Describes a day cell rendered by `DnetCalendar`.
- `public DateOnly Date { get; init; }`: The day.
- `public bool IsDisabled { get; init; }`: Whether it cannot be chosen.
- `public bool IsInComparisonRange { get; init; }`: Whether it is inside the comparison range.
- `public bool IsInPreview { get; init; }`: Whether it is inside the previewed range.
- `public bool IsInRange { get; init; }`: Whether it is inside the completed range.
- `public bool IsRangeEnd { get; init; }`: Whether it ends the range.
- `public bool IsRangeStart { get; init; }`: Whether it starts the range.
- `public bool IsSelected { get; init; }`: Whether it is the selected value.
- `public bool IsToday { get; init; }`: Whether it is today.

## DnetCalendarHeaderContext

```csharp
public sealed record DnetCalendarHeaderContext
```

Provides state and commands to a custom calendar header.

- `public DnetCalendarHeaderContext(string PeriodLabel, DnetCalendarView View, bool PreviousDisabled, bool NextDisabled, Func<Task> Previous, Func<Task> Next, Func<Task> ChangeView)`: Provides state and commands to a custom calendar header.
- `public Func<Task> ChangeView { get; init; }`: Switches between days and years.
- `public Func<Task> Next { get; init; }`: Moves to the next period.
- `public bool NextDisabled { get; init; }`: Whether the next period is unavailable.
- `public string PeriodLabel { get; init; }`: The displayed period.
- `public Func<Task> Previous { get; init; }`: Moves to the previous period.
- `public bool PreviousDisabled { get; init; }`: Whether the previous period is unavailable.
- `public DnetCalendarView View { get; init; }`: The current view.

## DnetDatePickerLabels

```csharp
public sealed class DnetDatePickerLabels
```

Contains optional localizable label overrides used by date pickers and calendars.

- `public DnetDatePickerLabels()`
- `public string Apply { get; set; }`: The apply action.
- `public string Calendar { get; set; }`: The calendar's label.
- `public string Cancel { get; set; }`: The cancel action.
- `public string ChooseDate { get; set; }`: The date input's label.
- `public string ChooseMonthAndYear { get; set; }`: The period button's label.
- `public string EndDate { get; set; }`: The range end input's label.
- `public string NextPeriod { get; set; }`: The next-period button's label.
- `public string OpenCalendar { get; set; }`: The open-calendar button's label.
- `public string PreviousPeriod { get; set; }`: The previous-period button's label.
- `public string Reset { get; set; }`: The reset action.
- `public string StartDate { get; set; }`: The range start input's label.

## DnetDateRange

```csharp
public sealed record DnetDateRange
```

Represents a date range whose start and end may be selected independently.

- `public DnetDateRange(DateOnly? Start = null, DateOnly? End = null)`: Represents a date range whose start and end may be selected independently.
- `public DateOnly? End { get; init; }`: The last day.
- `public bool IsComplete { get; }`: Gets whether both range boundaries have been selected.
- `public bool IsEmpty { get; }`: Gets whether neither boundary has been selected.
- `public DateOnly? Start { get; init; }`: The first day.
- `public bool Contains(DateOnly date)`: Gets whether the supplied date is inside the completed range.
- `public DnetDateRange Normalize()`: Returns the range with its boundaries in chronological order.
