# Dnet.NetWasm.Components.DatePicker

Assembly `Dnet.NetWasm`. [Index](../README.md)

## DnetCalendar

```csharp
public sealed class DnetCalendar : Component
```

A month, year or multi-year calendar with single or range selection, keyboard navigation and custom cells. Port of Dnet.Blazor's `DnetCalendar` (net10.0 build only: it uses `DateOnly`, ADR-0011).

- `public DnetCalendar()`
- `public bool AutoFocus { get; set; }`: Focuses the active day once shown.
- `public Prop<DnetDateRange> ComparisonRange { get; set; }`: A second range shown for comparison.
- `public Prop<DnetCulture> Culture { get; set; }`: Names and patterns; defaults to the library's language.
- `public Func<DateOnly, string> DateClass { get; set; }`: An extra class for a day.
- `public Action<DateOnly> DateSelected { get; set; }`: Raised with the day the user chose (single selection), after `DnetCalendar.ValueChanged`.
- `public Slot<DnetCalendarCellContext> DayContent { get; set; }`: Replaces a day's number.
- `public Prop<bool> Disabled { get; set; }`: Disables every day and the period buttons.
- `public Action EscapePressed { get; set; }`: Raised when the user presses Escape.
- `public Prop<DayOfWeek?> FirstDayOfWeek { get; set; }`: The first day of the week; defaults to the culture's.
- `public Slot FooterContent { get; set; }`: Content under the days.
- `public Slot<DnetCalendarHeaderContext> HeaderContent { get; set; }`: Replaces the header.
- `public Func<DateOnly, bool> IsDateEnabled { get; set; }`: Whether a day can be chosen.
- `public DnetDatePickerLabels Labels { get; set; }`: Label overrides; unset labels follow the library's language.
- `public Prop<DateOnly?> Max { get; set; }`: The last day that can be chosen.
- `public Prop<DateOnly?> Min { get; set; }`: The first day that can be chosen.
- `public Action<DateOnly> MonthSelected { get; set; }`: Raised with the month the user chose.
- `public Prop<DnetDateRange> PreviewRange { get; set; }`: The previewed range while the pointer moves (range selection).
- `public Action<DnetDateRange> PreviewRangeChanged { get; set; }`: Raised with the previewed range (range selection).
- `public Prop<DnetDateRange> Range { get; set; }`: The selected range (range selection).
- `public Action<DnetDateRange> RangeChanged { get; set; }`: Raised with the range after the user chose a day (range selection).
- `public bool RangeSelection { get; set; }`: Selects a range instead of one day.
- `public IDnetDateRangeSelectionStrategy RangeSelectionStrategy { get; set; }`: How clicks and previews build a range. Defaults to start-then-end.
- `public DateOnly? StartAt { get; set; }`: The month shown first. Read once.
- `public DnetCalendarView StartView { get; set; }`: The view shown first. Read once.
- `public Prop<DateOnly?> Value { get; set; }`: The selected day.
- `public Action<DateOnly?> ValueChanged { get; set; }`: Raised with the day the user chose (single selection).
- `public Action<DnetCalendarView> ViewChanged { get; set; }`: Raised with the new view.
- `public Action<int> YearSelected { get; set; }`: Raised with the year the user chose.

## DnetDatePicker

```csharp
public sealed class DnetDatePicker : Component, IDnetInput<string>
```

A text date input that opens a calendar panel. Its value is the date written with `DnetDatePicker.Format`, as in Dnet.Blazor's `DnetDatePicker` (a `DnetInputBase<string>`). net10.0 build only (ADR-0011).

- `public DnetDatePicker()`
- `public Prop<string> AriaLabel { get; set; }`: The input's accessible name. Defaults to the localized "Choose date".
- `public string BorderRadius { get; set; }`: Kept for compatibility.
- `public Prop<bool> CalendarDisabled { get; set; }`: Disables the calendar's days.
- `public Prop<DnetCulture> Culture { get; set; }`: Names and patterns; defaults to the library's language.
- `public Func<DateOnly, string> DateClass { get; set; }`: An extra class for a day.
- `public Func<CalendarDay, bool> DatepickerFilter { get; set; }`: Days for which it returns true are disabled (legacy filter).
- `public Slot<DnetCalendarCellContext> DayContent { get; set; }`: Replaces a day's number.
- `public string DefaultValue { get; set; }`: The initial date text when neither `DnetDatePicker.Value` nor `DnetDatePicker.Field` is set.
- `public Prop<bool> Disabled { get; set; }`: Disables the input.
- `public string DisplayName { get; set; }`: The name parsing errors use. Defaults to the surrounding field's label.
- `public Element Element { get; }`: The native input once built.
- `public Field<string> Field { get; set; }`: The form field the picker edits and validates.
- `public Prop<DayOfWeek?> FirstDayOfWeek { get; set; }`: The first day of the week; defaults to the culture's.
- `public DateTime? FirstDayToShow { get; set; }`: The month shown first.
- `public Slot FooterContent { get; set; }`: Content under the days.
- `public Prop<string> Format { get; set; }`: The format the value is written with. A new format applies to the next date written or typed.
- `public string[] Formats { get; set; }`: Other formats accepted when typing.
- `public Slot<DnetCalendarHeaderContext> HeaderContent { get; set; }`: Replaces the calendar's header.
- `public Func<DateOnly, bool> IsDateEnabled { get; set; }`: Whether a day can be chosen.
- `public bool IsOpen { get; }`: Gets whether the calendar overlay is currently open.
- `public DnetDatePickerLabels Labels { get; set; }`: Label overrides; unset labels follow the library's language.
- `public string MarginTop { get; set; }`: Space between the field and the panel.
- `public DateTime? MaxDayValue { get; set; }`: The last day that can be chosen.
- `public DateTime? MinDayValue { get; set; }`: The first day that can be chosen.
- `public Action OnClosed { get; set; }`: Raised when the calendar closes.
- `public Action<CalendarDay> OnDateChange { get; set; }`: Raised with the day the user chose.
- `public Action<string> OnDateInput { get; set; }`: Raised with the text the user typed.
- `public Action<CalendarDay> OnDaySelected { get; set; }`: Raised with the day the user chose (an empty day after a reset).
- `public Action<string> OnError { get; set; }`: Raised when parsing or date validation fails while typing.
- `public Action<DateOnly> OnMonthSelected { get; set; }`: Raised with the month chosen in the calendar.
- `public Action OnOpened { get; set; }`: Raised when the calendar opens.
- `public Action<DnetCalendarView> OnViewChanged { get; set; }`: Raised with the calendar's new view.
- `public Action<int> OnYearSelected { get; set; }`: Raised with the year chosen in the calendar.
- `public bool OpenOnFocus { get; set; }`: Opens the calendar when the input gets the focus or is clicked.
- `public string PanelClass { get; set; }`: An extra class for the overlay pane.
- `public string PanelStyle { get; set; }`: An extra style for the overlay pane.
- `public Prop<string> PlaceHolder { get; set; }`: Placeholder text.
- `public Prop<bool> ReadOnly { get; set; }`: Makes the input read-only.
- `public Prop<bool> Required { get; set; }`: Marks the input as required.
- `public bool Responsive { get; set; }`: Opens the touch layout when the window is at most `DnetDatePicker.ResponsiveBreakpoint` pixels wide.
- `public int ResponsiveBreakpoint { get; set; }`: The width, in pixels, under which the touch layout opens.
- `public bool RestoreFocus { get; set; }`: Returns the focus to the input when the calendar closes.
- `public bool ShowActions { get; set; }`: Shows Cancel and Apply in the panel.
- `public bool ShowInternalErrors { get; set; }`: Kept for compatibility: a bound field always shows its errors here.
- `public bool ShowReset { get; set; }`: Shows Reset in the panel when there are no actions.
- `public DnetCalendarView StartView { get; set; }`: The calendar's first view.
- `public Prop<bool> ToggleDisabled { get; set; }`: Prevents opening the calendar.
- `public bool TouchUi { get; set; }`: Always opens the touch (modal) layout.
- `public Signal<string> Value { get; set; }`: The date text (controlled). Ignored when `DnetDatePicker.Field` is set.
- `public Action<string> ValueChanged { get; set; }`: Raised once per change the user makes (typing, choosing a day, reset), never for values written from code.
- `public Task CloseAsync()`: Closes the calendar.
- `public Task OpenAsync()`: Opens the calendar.
- `public Task ToggleAsync()`: Opens or closes the calendar.

## DnetDatePickerPanel

```csharp
public sealed class DnetDatePickerPanel : Component
```

The calendar a date picker opens, with Cancel/Apply or Reset. It keeps the pending choice until it is applied. Port of Dnet.Blazor's `DnetDatePickerPanel` (net10.0 build only, ADR-0011).

- `public DnetDatePickerPanel()`
- `public Action Apply { get; set; }`: Raised after `DnetDatePickerPanel.DateApplied` or `DnetDatePickerPanel.RangeApplied`.
- `public bool AutoFocus { get; set; }`: Focuses the active day once shown.
- `public string BorderRadius { get; set; }`: Kept for compatibility.
- `public Action Cancel { get; set; }`: Raised when the user cancels (Cancel or Escape).
- `public Prop<DnetDateRange> ComparisonRange { get; set; }`: A second range shown for comparison.
- `public Prop<DnetCulture> Culture { get; set; }`: Names and patterns; defaults to the library's language.
- `public Action<DateOnly?> DateApplied { get; set; }`: Raised with the pending day when the user applies.
- `public Func<DateOnly, string> DateClass { get; set; }`: An extra class for a day.
- `public DatePickerService DatePickerService { get; set; }`: Legacy panel parameter retained for source compatibility.
- `public Action<DateOnly> DateSelected { get; set; }`: Raised with the chosen day when there are no actions.
- `public Func<CalendarDay, bool> DatepickerFilter { get; set; }`: Legacy: days for which it returns true are disabled.
- `public Slot<DnetCalendarCellContext> DayContent { get; set; }`: Replaces a day's number.
- `public Prop<bool> Disabled { get; set; }`: Disables the calendar.
- `public Prop<DayOfWeek?> FirstDayOfWeek { get; set; }`: The first day of the week; defaults to the culture's.
- `public DateTime? FirstDayToShow { get; set; }`: Legacy: the month shown first, used when `DnetDatePickerPanel.StartAt` is unset.
- `public Slot FooterContent { get; set; }`: Content under the days.
- `public Slot<DnetCalendarHeaderContext> HeaderContent { get; set; }`: Replaces the calendar's header.
- `public Func<DateOnly, bool> IsDateEnabled { get; set; }`: Whether a day can be chosen.
- `public DnetDatePickerLabels Labels { get; set; }`: Label overrides; unset labels follow the library's language.
- `public DateOnly? Max { get; set; }`: The last day that can be chosen.
- `public DateTime? MaxDayValue { get; set; }`: Legacy: the last day, used when `DnetDatePickerPanel.Max` is unset.
- `public DateOnly? Min { get; set; }`: The first day that can be chosen.
- `public DateTime? MinDayValue { get; set; }`: Legacy: the first day, used when `DnetDatePickerPanel.Min` is unset.
- `public Action<DateOnly> MonthSelected { get; set; }`: Raised with the month the user chose.
- `public DnetDateRange PreviewRange { get; set; }`: The previewed range when the panel opens.
- `public Action<DnetDateRange> PreviewRangeChanged { get; set; }`: Kept for compatibility: the panel keeps the preview itself.
- `public DnetDateRange Range { get; set; }`: The pending range when the panel opens.
- `public Action<DnetDateRange> RangeApplied { get; set; }`: Raised with the pending range when the user applies.
- `public Action<DnetDateRange> RangeChanged { get; set; }`: Raised with a completed range when there are no actions.
- `public bool RangeSelection { get; set; }`: Selects a range instead of one day.
- `public IDnetDateRangeSelectionStrategy RangeSelectionStrategy { get; set; }`: How clicks and previews build a range.
- `public Action Reset { get; set; }`: Raised when the user resets.
- `public CalendarDay SelectedDay { get; set; }`: Legacy: the selected day, used when `DnetDatePickerPanel.Value` is unset.
- `public bool ShowActions { get; set; }`: Shows Cancel and Apply; the choice is applied only with Apply.
- `public bool ShowReset { get; set; }`: Shows Reset when there are no actions.
- `public DateOnly? StartAt { get; set; }`: The month shown first.
- `public DnetCalendarView StartView { get; set; }`: The view shown first.
- `public bool TouchUi { get; set; }`: The touch (modal) layout.
- `public DateOnly? Value { get; set; }`: The pending day when the panel opens.
- `public Action<DnetCalendarView> ViewChanged { get; set; }`: Raised with the new view.
- `public Action<int> YearSelected { get; set; }`: Raised with the year the user chose.

## DnetDateRangePicker

```csharp
public sealed class DnetDateRangePicker : Component, IDnetInput<DnetDateRange>
```

Start and end date inputs that open a range calendar. Port of Dnet.Blazor's `DnetDateRangePicker` (a `DnetInputBase<DnetDateRange?>`). net10.0 build only (ADR-0011).

- `public DnetDateRangePicker()`
- `public Prop<bool> CalendarDisabled { get; set; }`: Disables the calendar's days.
- `public Prop<DnetDateRange> ComparisonRange { get; set; }`: A second range shown for comparison.
- `public Prop<DnetCulture> Culture { get; set; }`: Names and patterns; defaults to the library's language.
- `public Func<DateOnly, string> DateClass { get; set; }`: An extra class for a day.
- `public Slot<DnetCalendarCellContext> DayContent { get; set; }`: Replaces a day's number.
- `public DnetDateRange DefaultValue { get; set; }`: The initial range when neither `DnetDateRangePicker.Value` nor `DnetDateRangePicker.Field` is set.
- `public Prop<bool> Disabled { get; set; }`: Disables the inputs.
- `public string DisplayName { get; set; }`: The name parsing errors use. Defaults to the surrounding field's label.
- `public Prop<string> EndPlaceholder { get; set; }`: The end input's placeholder.
- `public Field<DnetDateRange> Field { get; set; }`: The form field the picker edits and validates.
- `public Prop<DayOfWeek?> FirstDayOfWeek { get; set; }`: The first day of the week; defaults to the culture's.
- `public Slot FooterContent { get; set; }`: Content under the days.
- `public string Format { get; set; }`: The format the dates are written with.
- `public IReadOnlyList<string> Formats { get; set; }`: Other formats accepted when typing.
- `public Slot<DnetCalendarHeaderContext> HeaderContent { get; set; }`: Replaces the calendar's header.
- `public Func<DateOnly, bool> IsDateEnabled { get; set; }`: Whether a day can be chosen.
- `public bool IsOpen { get; }`: Gets whether the calendar overlay is currently open.
- `public DnetDatePickerLabels Labels { get; set; }`: Label overrides; unset labels follow the library's language.
- `public DateOnly? Max { get; set; }`: The last day that can be chosen.
- `public DateOnly? Min { get; set; }`: The first day that can be chosen.
- `public Action OnClosed { get; set; }`: Raised when the calendar closes.
- `public Action<DateOnly?> OnEndDateChange { get; set; }`: Raised with the applied end.
- `public Action<string> OnError { get; set; }`: Raised when a typed date is invalid or Apply is pressed with an incomplete range.
- `public Action<DateOnly> OnMonthSelected { get; set; }`: Raised with the month chosen in the calendar.
- `public Action OnOpened { get; set; }`: Raised when the calendar opens.
- `public Action<DnetDateRange> OnRangeChange { get; set; }`: Raised with the range the user applied or reset.
- `public Action<DnetDateRange> OnRangeInput { get; set; }`: Raised with the range the user typed when it is valid.
- `public Action<DateOnly?> OnStartDateChange { get; set; }`: Raised with the applied start.
- `public Action<DnetCalendarView> OnViewChanged { get; set; }`: Raised with the calendar's new view.
- `public Action<int> OnYearSelected { get; set; }`: Raised with the year chosen in the calendar.
- `public bool OpenOnFocus { get; set; }`: Opens the calendar when an input gets the focus or is clicked.
- `public string PanelClass { get; set; }`: An extra class for the overlay pane.
- `public string PanelStyle { get; set; }`: An extra style for the overlay pane.
- `public Prop<bool> ReadOnly { get; set; }`: Makes the inputs read-only.
- `public Prop<bool> Required { get; set; }`: Marks the inputs as required.
- `public bool Responsive { get; set; }`: Opens the touch layout when the window is at most `DnetDateRangePicker.ResponsiveBreakpoint` pixels wide.
- `public int ResponsiveBreakpoint { get; set; }`: The width, in pixels, under which the touch layout opens.
- `public bool RestoreFocus { get; set; }`: Returns the focus to the input when the calendar closes.
- `public IDnetDateRangeSelectionStrategy SelectionStrategy { get; set; }`: How clicks and previews build the range. Defaults to start-then-end.
- `public bool ShowActions { get; set; }`: Shows Cancel and Apply in the panel; the range is applied only with Apply.
- `public DateOnly? StartAt { get; set; }`: The month shown first.
- `public Element StartElement { get; }`: The start input once built.
- `public Prop<string> StartPlaceholder { get; set; }`: The start input's placeholder.
- `public DnetCalendarView StartView { get; set; }`: The calendar's first view.
- `public Prop<bool> ToggleDisabled { get; set; }`: Prevents opening the calendar.
- `public bool TouchUi { get; set; }`: Always opens the touch (modal) layout.
- `public Signal<DnetDateRange> Value { get; set; }`: The range (controlled). Ignored when `DnetDateRangePicker.Field` is set.
- `public Action<DnetDateRange> ValueChanged { get; set; }`: Raised once per change the user makes, never for values written from code.
- `public Task CloseAsync()`: Closes the calendar.
- `public Task OpenAsync()`: Opens the calendar.
- `public Task ToggleAsync()`: Opens or closes the calendar.
