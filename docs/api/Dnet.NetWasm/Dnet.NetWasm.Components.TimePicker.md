# Dnet.NetWasm.Components.TimePicker

Assembly `Dnet.NetWasm`. [Index](../README.md)

## DnetTimePicker

```csharp
public sealed class DnetTimePicker : Component, IDnetInput<TimeOnly?>
```

A time input that opens a list of times or a clock face. Port of Dnet.Blazor's `DnetTimePicker` (a `DnetInputBase<TimeOnly?>`). net10.0 build only: it uses `TimeOnly` (ADR-0011).

- `public DnetTimePicker()`
- `public Prop<string> AriaLabel { get; set; }`: The input's accessible name. Defaults to `DnetTimePicker.OptionsAriaLabel`.
- `public string CancelLabel { get; set; }`: The dialogs' Cancel label. Defaults to the localized "Cancel".
- `public Prop<DnetCulture> Culture { get; set; }`: Names and designators; defaults to the library's language.
- `public TimeOnly? DefaultValue { get; set; }`: The initial time when neither `DnetTimePicker.Value` nor `DnetTimePicker.Field` is set.
- `public Prop<bool> Disabled { get; set; }`: Disables the input.
- `public string DisplayName { get; set; }`: The name parsing errors use. Defaults to the surrounding field's label.
- `public Element Element { get; }`: The native input once built.
- `public Field<TimeOnly?> Field { get; set; }`: The form field the picker edits and validates.
- `public Prop<string> Format { get; set; }`: The format times are written and read with. A new format applies to the text shown and the next time typed.
- `public IReadOnlyList<string> Formats { get; set; }`: Other formats accepted when typing.
- `public TimeSpan Interval { get; set; }`: The step of the generated times when `DnetTimePicker.TimeOptions` is not given (one minute to one day).
- `public bool IsOpen { get; }`: Gets whether the list or the dial is open.
- `public TimeOnly? Max { get; set; }`: The latest time that can be chosen.
- `public TimeOnly? Min { get; set; }`: The earliest time that can be chosen.
- `public DnetTimePickerMode Mode { get; set; }`: A list (the default) or a clock face in a centred dialog.
- `public string OptionsAriaLabel { get; set; }`: The list's accessible name and the dialogs' title. Defaults to the localized "Choose time".
- `public string PanelClass { get; set; }`: An extra class for the overlay pane.
- `public string PanelStyle { get; set; }`: An extra style for the overlay pane, such as `--dnet-timepicker-*` tokens.
- `public Prop<string> Placeholder { get; set; }`: Placeholder text.
- `public Prop<bool> ReadOnly { get; set; }`: Makes the input read-only.
- `public Prop<bool> Required { get; set; }`: Marks the input as required.
- `public bool Responsive { get; set; }`: Opens the touch list when the window is at most `DnetTimePicker.ResponsiveBreakpoint` pixels wide.
- `public int ResponsiveBreakpoint { get; set; }`: The width, in pixels, under which the touch list opens.
- `public bool RestoreFocus { get; set; }`: Returns the focus to the input when a dialog closes.
- `public IReadOnlyList<TimeOnly> TimeOptions { get; set; }`: Explicit times; they replace the generated ones and are filtered by `DnetTimePicker.Min` and `DnetTimePicker.Max`.
- `public bool TouchUi { get; set; }`: Always opens the touch (modal) list.
- `public Signal<TimeOnly?> Value { get; set; }`: The time (controlled). Ignored when `DnetTimePicker.Field` is set.
- `public Action<TimeOnly?> ValueChanged { get; set; }`: Raised once per change the user makes (typing, choosing, clearing), never for values written from code.

## DnetTimePickerDial

```csharp
public sealed class DnetTimePickerDial : Component
```

The clock face a `DnetTimePicker` in `DnetTimePickerMode.Dial` opens: the hours, then the minutes, with the minutes between the five-minute marks reached through an arc outside the dial. Port of Dnet.Blazor's `DnetTimePickerDial` (net10.0 build only: it uses `TimeOnly`, ADR-0011).

- `public DnetTimePickerDial()`
- `public Action Cancel { get; set; }`: Raised when the user cancels the dialog.
- `public string CancelLabel { get; set; }`: The Cancel label. Defaults to the localized "Cancel".
- `public Action<TimeOnly> Confirm { get; set; }`: Raised with the chosen time when the user confirms it.
- `public Prop<DnetCulture> Culture { get; set; }`: The culture of the AM and PM designators; defaults to the library's language.
- `public TimeOnly? Max { get; set; }`: The latest time that can be chosen.
- `public TimeOnly? Min { get; set; }`: The earliest time that can be chosen.
- `public string OkLabel { get; set; }`: The OK label. Defaults to the localized "OK".
- `public string Title { get; set; }`: The dialog title. Defaults to the localized "Choose time".
- `public bool Use24Hour { get; set; }`: Shows 24 hours on two rings instead of 12 with AM and PM.
- `public TimeOnly? Value { get; set; }`: The time the dial starts from.

## DnetTimePickerMode

```csharp
public enum DnetTimePickerMode
```

Defines how a `DnetTimePicker` lets the user choose a time.

- `Dial = 1`: A clock face in a centred dialog: the hours, then the minutes, with the minutes between the five-minute marks reached through an arc outside the dial. The clock is 12-hour when the format uses `h`, and 24-hour otherwise. The interval and the options do not apply.
- `List = 0`: A list of times, generated from the interval or given as options.

## DnetTimePickerPanel

```csharp
public sealed class DnetTimePickerPanel : Component
```

The list of times a `DnetTimePicker` opens, connected to the input or as a touch dialog with Cancel. Port of Dnet.Blazor's `DnetTimePickerPanel` (net10.0 build only: it uses `TimeOnly`, ADR-0011).

- `public DnetTimePickerPanel()`
- `public Prop<int> ActiveIndex { get; set; }`: The option the keyboard highlights, or -1.
- `public Action Cancel { get; set; }`: Raised when the user cancels the touch dialog.
- `public string CancelLabel { get; set; }`: The touch dialog's Cancel label. Defaults to the localized "Cancel".
- `public Prop<DnetCulture> Culture { get; set; }`: Names and designators; defaults to the library's language.
- `public string Format { get; set; }`: The format the times are written with.
- `public string OptionIdPrefix { get; set; }`: The prefix of the options' ids (`prefix-index`), which the input's `aria-activedescendant` names.
- `public Action<TimeOnly> OptionSelected { get; set; }`: Raised with the time the user chose.
- `public Prop<IReadOnlyList<TimeOnly>> Options { get; set; }`: The times that can be chosen.
- `public string OptionsAriaLabel { get; set; }`: The list's accessible name and the touch dialog's title. Defaults to the localized "Choose time".
- `public Prop<TimeOnly?> Selected { get; set; }`: The selected time.
- `public bool TouchUi { get; set; }`: Shows the touch dialog: a title, a list box and Cancel.
