# Dnet.NetWasm.Components.DatePickerWeek

Assembly `Dnet.NetWasm`. [Index](../README.md)

## DnetDatePickerWeek

```csharp
public sealed class DnetDatePickerWeek : Component
```

A select-like field that opens a `DnetDatePickerWeekPanel` and holds the chosen week as text (`2026 / mayo 11 - mayo 17`). Port of Dnet.Blazor's `DnetDatePickerWeek` (a `DnetInputBase<string>`).

- `public DnetDatePickerWeek()`
- `public ComponentTheme ComponentTheme { get; set; }`: Kept for compatibility (Dnet.Blazor 6.2.1 does not use it).
- `public Prop<DnetCulture> Culture { get; set; }`: Names and patterns; defaults to the library's language.
- `public Func<CalendarDay, bool> DatepickerFilter { get; set; }`: Days for which it returns true cannot be chosen.
- `public string DefaultValue { get; set; }`: The initial week text when neither `DnetDatePickerWeek.Value` nor `DnetDatePickerWeek.Field` is set.
- `public Prop<bool> Disabled { get; set; }`: Prevents opening the panel.
- `public Slot ErrorContent { get; set; }`: Kept for compatibility (Dnet.Blazor 6.2.1 does not render it).
- `public Field<string> Field { get; set; }`: The form field the picker edits.
- `public DateTime? FirstDayToShow { get; set; }`: The month the panel shows when the value is empty.
- `public string Format { get; set; }`: Kept for compatibility (Dnet.Blazor 6.2.1 does not use it).
- `public Slot HintContent { get; set; }`: Kept for compatibility (Dnet.Blazor 6.2.1 does not render it).
- `public bool IsOpen { get; }`: Gets whether the panel is open.
- `public DateTime? MaxDayValue { get; set; }`: The last day that can be chosen.
- `public DateTime? MinDayValue { get; set; }`: The first day that can be chosen.
- `public Action<List<CalendarDay>> OnWeekSelected { get; set; }`: Raised with the seven days of the week the user chose.
- `public Prop<string> PlaceHolder { get; set; }`: Placeholder text shown while the value is empty.
- `public Slot PrefixContent { get; set; }`: Kept for compatibility (Dnet.Blazor 6.2.1 does not render it).
- `public Signal<string> Value { get; set; }`: The week text (controlled). Ignored when `DnetDatePickerWeek.Field` is set.
- `public Action<string> ValueChanged { get; set; }`: Raised once each time the user chooses a week, never for values written from code.
- `public List<CalendarDay> GetMonthDaysWithFullWeeks(int workingYear, int workingMonth)`: The 42 days shown for a month, from the Monday before its first day (Dnet.Blazor's algorithm).
- `public List<CalendarDay> GetWeekDays(CalendarDay selectedDay, List<CalendarDay> allDays)`: The days of `allDays` in the Monday-to-Sunday week of `selectedDay`.
- `public string GetWeekInterval(List<CalendarDay> selectedDays)`: The week of `selectedDays` written as `year / MMMM dd - MMMM dd` with `DnetDatePickerWeek.Culture`.
- `public void UpdateValue(string dayValue)`: Selects the week of `dayValue`, a date written with the invariant culture (`2026-05-13`), and writes it as the value, as Dnet.Blazor's `UpdateValue`. An empty text does nothing.

## DnetDatePickerWeekPanel

```csharp
public sealed class DnetDatePickerWeekPanel : Component
```

The calendar a `DnetDatePickerWeek` opens: a Monday-first month that selects a whole week, with year and month views and a Reset button. Port of Dnet.Blazor's `DnetDatePickerWeekPanel`.

- `public DnetDatePickerWeekPanel()`
- `public Prop<DnetCulture> Culture { get; set; }`: Names and patterns; defaults to the library's language.
- `public DatePickerWeekService DatePickerService { get; set; }`: The channel the chosen week is reported through.
- `public Func<CalendarDay, bool> DatepickerFilter { get; set; }`: Days for which it returns true cannot be chosen.
- `public IReadOnlyList<CalendarDay> Days { get; }`: The 42 days shown (Dnet.Blazor's `_days`). Tracked.
- `public DateTime? FirstDayToShow { get; set; }`: The month shown first when there is no `DnetDatePickerWeekPanel.SelectedDay`.
- `public DateTime? MaxDayValue { get; set; }`: The last day that can be chosen.
- `public DateTime? MinDayValue { get; set; }`: The first day that can be chosen.
- `public CalendarDay SelectedDay { get; set; }`: A day of the week shown selected first; with no day number the panel opens on today's week.
- `public void GetMonthDaysWithFullWeeks(int workingYear, int workingMonth)`: Shows the 42 days from the Monday before the first of `workingMonth` (Dnet.Blazor's algorithm).
- `public List<CalendarDay> GetWeekDays(CalendarDay selectedDay, List<CalendarDay> allDays)`: The days of `allDays` in the Monday-to-Sunday week of `selectedDay`.
- `public string GetWeekInterval(CalendarDay selectedDay, List<CalendarDay> allDays)`: The week of `selectedDay` written as `year MMMM dd - MMMM dd` with `DnetDatePickerWeekPanel.Culture`.
- `public void SelectWeekDays(CalendarDay selectedDay)`: Marks the shown days of the week of `selectedDay` as selected.
