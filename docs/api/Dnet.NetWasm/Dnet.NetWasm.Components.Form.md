# Dnet.NetWasm.Components.Form

Assembly `Dnet.NetWasm`. [Index](../README.md)

## DnetFieldValidation

```csharp
public static class DnetFieldValidation
```

What Dnet's inputs add to a NetWasm.UI `Field`: asynchronous validators with their pending/faulted state (the counterpart of .NET 11's `EditContext.RegisterAsyncFieldValidator`, `IsValidationPending` and `IsValidationFaulted`), and the "field changed" notification that starts them. Dnet inputs call `DnetFieldValidation.NotifyFieldChanged` when the user changes the value; call it yourself after changing a field from code if its asynchronous checks should run (Blazor's `NotifyFieldChanged`).

- `public static IDisposable AddAsync<T>(Field<T> field, Func<T, CancellationToken, Task<string>> check)`: Registers an asynchronous check for `field`. It runs after every `DnetFieldValidation.NotifyFieldChanged` for the field, and from `DnetFieldValidation.ValidateAsync`. Returns an object whose disposal removes the check.
- `public static FieldValidationState GetState(FormField field)`: The state of the field's asynchronous checks. Tracked.
- `public static bool IsValidationFaulted(FormField field)`: True when the last asynchronous check of the field threw. Tracked.
- `public static bool IsValidationPending(FormField field)`: True while an asynchronous check of the field runs. Tracked.
- `public static void NotifyFieldChanged(FormField field)`: Starts the field's asynchronous checks for its current value (cancelling running ones).
- `public static Task<bool> ValidateAsync(Form form)`: Runs every asynchronous check of the form's fields for their current values and waits for them. Returns `Form.IsValid` afterwards.

## DnetFormField

```csharp
public sealed class DnetFormField : Component
```

The labelled frame around a Dnet input: floating label, required mark, prefix and suffix, clear button, hint or error, asynchronous validation status and character counter. Port of `DnetFormField`; the input inside reports to it through an `IFormEventService` the field provides to its content.

- `public DnetFormField()`
- `public Prop<FormAppearance> Appearance { get; set; }`: Field background appearance. Fill is the default; Standard and Legacy use a transparent background.
- `public Slot ChildContent { get; set; }`: The input.
- `public Prop<string> EmptyIconClass { get; set; }`: Icon class shown in place of the clear button while the field is empty.
- `public Slot ErrorContent { get; set; }`: Shown instead of the hint while the input reports an error.
- `public IFormEventService FormEventService { get; set; }`: The channel to the input. Defaults to a new `DnetFormField.FormEventService` per field.
- `public Slot HintContent { get; set; }`: Supporting text under the field.
- `public Prop<bool> IsRequired { get; set; }`: Shows the required mark next to the label.
- `public Prop<string> Label { get; set; }`: The label.
- `public Slot PrefixContent { get; set; }`: Content before the input.
- `public Slot SufixContent { get; set; }`: Content after the input; clicks on it are reported to the input.
- `public bool UseClearButton { get; set; }`: Shows a clear button while the field holds a value. Read once, as in Dnet.Blazor.

## DnetInputDate<TValue>

```csharp
public sealed class DnetInputDate<TValue> : Component, IDnetInput<TValue>
```

Native date, date-time, month or time input bound to `DateTime` or `DateTimeOffset` (or their nullable forms). Port of `DnetInputDate<TValue>`; `DateOnly`/`TimeOnly` need a .NET 6+ target and are not available from this netstandard2.1 library yet. Shared behaviour in `DnetInputCore`.

- `public DnetInputDate()`
- `public int DebounceTime { get; set; }`: Pause after typing before `DnetInputDate.OnStopTyping` runs (immediate mode).
- `public TValue DefaultValue { get; set; }`: Initial value when neither `DnetInputDate.Value` nor `DnetInputDate.Field` is set.
- `public Prop<bool> Disabled { get; set; }`: Disables the input.
- `public string DisplayName { get; set; }`: The name parsing errors use. Defaults to the surrounding `DnetFormField`'s label.
- `public Field<TValue> Field { get; set; }`: The form field the input edits and validates; a user change marks it touched and starts its asynchronous checks.
- `public Prop<bool> ImmediateResponse { get; set; }`: Updates the value on every keystroke (`input`) instead of on `change`.
- `public Element InputElement { get; }`: The native element once built (Dnet.Blazor's public `__inputReference`).
- `public bool IsRequired { get; set; }`: Kept for compatibility.
- `public Action<bool> OnClearInput { get; set; }`: Raised when the surrounding field's clear button empties the input.
- `public Action<string> OnStopTyping { get; set; }`: Raised with the text after the user stops typing for `DnetInputDate.DebounceTime` (immediate mode).
- `public string ParsingErrorMessage { get; set; }`: The parsing error; `{0}` is the field's name. Empty uses the localized text for `DnetInputDate.Type`.
- `public Prop<string> PlaceHolder { get; set; }`: Placeholder text.
- `public Prop<InputDateType> Type { get; set; }`: The native input type and text format.
- `public Signal<TValue> Value { get; set; }`: Controlled value (`@bind-Value`). Ignored when `DnetInputDate.Field` is set.
- `public Action<TValue> ValueChanged { get; set; }`: Raised once per change the user makes (never for values written from code).
- `public void Focus()`: Moves the focus to the input.

## DnetInputNumber<TValue>

```csharp
public sealed class DnetInputNumber<TValue> : Component, IDnetInput<TValue>
```

Native number input bound to `int`, `long`, `short`, `float`, `double`, `decimal`, `uint`, `ushort` or `ulong` (or their nullable forms). Text is parsed and formatted with the invariant culture, as the native input uses it. Port of `DnetInputNumber<TValue>`; it commits on `change` by default, as in Dnet.Blazor. Shared behaviour in `DnetInputCore`.

- `public DnetInputNumber()`
- `public int DebounceTime { get; set; }`: Pause after typing before `DnetInputNumber.OnStopTyping` runs (immediate mode).
- `public TValue DefaultValue { get; set; }`: Initial value when neither `DnetInputNumber.Value` nor `DnetInputNumber.Field` is set.
- `public Prop<bool> Disabled { get; set; }`: Disables the input.
- `public string DisplayName { get; set; }`: The name parsing errors use. Defaults to the surrounding `DnetFormField`'s label.
- `public Field<TValue> Field { get; set; }`: The form field the input edits and validates; a user change marks it touched and starts its asynchronous checks.
- `public string Id { get; set; }`: The `id` attribute (rendered only when set; use it or a caller `id`).
- `public Prop<bool> ImmediateResponse { get; set; }`: Updates the value on every keystroke (`input`) instead of on `change`.
- `public Element InputElement { get; }`: The native element once built (Dnet.Blazor's public `__inputReference`).
- `public bool IsRequired { get; set; }`: Kept for compatibility.
- `public Prop<string> Max { get; set; }`: The `max` attribute.
- `public Prop<string> Min { get; set; }`: The `min` attribute.
- `public Action<bool> OnClearInput { get; set; }`: Raised when the surrounding field's clear button empties the input.
- `public Action<string> OnStopTyping { get; set; }`: Raised with the text after the user stops typing for `DnetInputNumber.DebounceTime` (immediate mode).
- `public string ParsingErrorMessage { get; set; }`: The parsing error; `{0}` is the field's name. Defaults to the localized text.
- `public Prop<string> PlaceHolder { get; set; }`: Placeholder text.
- `public Prop<string> Step { get; set; }`: The `step` attribute.
- `public Signal<TValue> Value { get; set; }`: Controlled value (`@bind-Value`). Ignored when `DnetInputNumber.Field` is set.
- `public Action<TValue> ValueChanged { get; set; }`: Raised once per change the user makes (never for values written from code).
- `public void Focus()`: Moves the focus to the input.

## DnetInputText

```csharp
public sealed class DnetInputText : Component, IDnetInput<string>
```

Single-line text input. Port of `DnetInputText`; shared behaviour in `DnetInputCore`.

- `public DnetInputText()`
- `public int DebounceTime { get; set; }`: Pause after typing before `DnetInputText.OnStopTyping` runs (immediate mode).
- `public string DefaultValue { get; set; }`: Initial value when neither `DnetInputText.Value` nor `DnetInputText.Field` is set.
- `public Prop<bool> Disabled { get; set; }`: Disables the input.
- `public string DisplayName { get; set; }`: The name parsing errors use. Defaults to the surrounding `DnetFormField`'s label.
- `public Field<string> Field { get; set; }`: The form field the input edits and validates; a user change marks it touched and starts its asynchronous checks.
- `public Prop<bool> ImmediateResponse { get; set; }`: Updates the value on every keystroke (`input`) instead of on `change`.
- `public Element InputElement { get; }`: The native element once built (Dnet.Blazor's public `__inputReference`).
- `public Action<bool> OnClearInput { get; set; }`: Raised when the surrounding field's clear button empties the input.
- `public Action<string> OnStopTyping { get; set; }`: Raised with the text after the user stops typing for `DnetInputText.DebounceTime` (immediate mode).
- `public Prop<string> PlaceHolder { get; set; }`: Placeholder text.
- `public Signal<string> Value { get; set; }`: Controlled value (`@bind-Value`). Ignored when `DnetInputText.Field` is set.
- `public Action<string> ValueChanged { get; set; }`: Raised once per change the user makes (never for values written from code).
- `public void Focus()`: Moves the focus to the input.

## DnetInputTextArea

```csharp
public sealed class DnetInputTextArea : Component, IDnetInput<string>
```

Multi-line text input with an optional character limit and counter. Port of `DnetInputTextArea`; shared behaviour in `DnetInputCore`.

- `public DnetInputTextArea()`
- `public int DebounceTime { get; set; }`: Pause after typing before `DnetInputTextArea.OnStopTyping` runs (immediate mode).
- `public string DefaultValue { get; set; }`: Initial value when neither `DnetInputTextArea.Value` nor `DnetInputTextArea.Field` is set.
- `public Prop<bool> Disabled { get; set; }`: Disables the input.
- `public string DisplayName { get; set; }`: The name parsing errors use. Defaults to the surrounding `DnetFormField`'s label.
- `public Field<string> Field { get; set; }`: The form field the input edits and validates; a user change marks it touched and starts its asynchronous checks.
- `public Prop<bool> ImmediateResponse { get; set; }`: Updates the value on every keystroke (`input`) instead of on `change`.
- `public Element InputElement { get; }`: The native element once built (Dnet.Blazor's public `__inputReference`).
- `public bool IsRequired { get; set; }`: Kept for compatibility.
- `public string Label { get; set; }`: Kept for compatibility; Dnet.Blazor 6.2.1 does not render it.
- `public int MaxCharacters { get; set; }`: Character limit (`maxlength`) and the counter's maximum.
- `public Action<bool> OnClearInput { get; set; }`: Raised when the surrounding field's clear button empties the input.
- `public Action<string> OnStopTyping { get; set; }`: Raised with the text after the user stops typing for `DnetInputTextArea.DebounceTime` (immediate mode).
- `public Prop<string> PlaceHolder { get; set; }`: Placeholder text.
- `public Signal<string> Value { get; set; }`: Controlled value (`@bind-Value`). Ignored when `DnetInputTextArea.Field` is set.
- `public Action<string> ValueChanged { get; set; }`: Raised once per change the user makes (never for values written from code).
- `public void Focus()`: Moves the focus to the input.

## DnetValidators

```csharp
public static class DnetValidators
```

Field rules with the meaning and default messages of the DataAnnotations attributes Dnet.Blazor models use (`[Required]`, `[Range]`, `[RegularExpression]`, `[EmailAddress]`, `[StringLength]`). NetWasm has no reflection, so rules are listed explicitly on each `Field` instead of read from attributes: new Field<string>("", DnetValidators.Required("Name")) `displayName` replaces `{0}` in the default message, as the member name does in DataAnnotations; pass `errorMessage` to use your own text (`{0}` is still replaced).

- `public static Validator<string> EmailAddress(string displayName, string errorMessage = null)`: `[EmailAddress]`: non-empty text needs exactly one `@`, neither first nor last.
- `public static Validator<T?> NullableRange<T>(T minimum, T maximum, string displayName, string errorMessage = null)`: `[Range(minimum, maximum)]` on a nullable value type; `null` passes, as in DataAnnotations.
- `public static Validator<T> Range<T>(T minimum, T maximum, string displayName, string errorMessage = null)`: `[Range(minimum, maximum)]` on a value type (`int`, `double`, `decimal`, `DateTime`…).
- `public static Validator<string> RegularExpression(string pattern, string displayName, string errorMessage = null)`: `[RegularExpression(pattern)]`: non-empty text must match the whole pattern. Uses `Regex`, which adds to the download only in apps that call this rule.
- `public static Validator<T> Required<T>(string displayName, string errorMessage = null)`: `[Required]`: fails for `null`, and for empty or white-space text.
- `public static Validator<string> StringLength(int maximumLength, string displayName, int minimumLength = 0, string errorMessage = null)`: `[StringLength(maximumLength, MinimumLength = minimumLength)]`; `null` passes.

## FieldValidationState

```csharp
public enum FieldValidationState
```

The state of the asynchronous validation of a field, which a form field shows under it.

- `Faulted = 2`: The last asynchronous validation of the field could not finish: it threw.
- `None = 0`: No asynchronous validator is checking the field, and the last one finished.
- `Pending = 1`: An asynchronous validator is checking the field.

## FormAppearance

```csharp
public enum FormAppearance
```

The field background appearance. Fill is the default; Standard and Legacy use a transparent background.

- `Fill = 1`: Filled background.
- `Legacy = 3`: Transparent background (kept for compatibility).
- `Standard = 2`: Transparent background with an outline.

## FormEventData

```csharp
public class FormEventData
```

Payload of `IFormEventService.OnFormEventRaised`.

- `public FormEventData(string error, bool hasFocus, object currentValue)`: Creates the payload.
- `public object CurrentValue { get; set; }`: The current value.
- `public string Error { get; set; }`: The error text.
- `public bool HasFocus { get; set; }`: Whether the input has the focus.

## FormEventService

```csharp
public class FormEventService : IFormEventService
```

The default `IFormEventService`.

- `public FormEventService()`
- `public void FormRaiseEvent(string error, bool hasFocus, object currentValue)`: Raises `IFormEventService.OnFormEventRaised`.
- `public void RaiseCharCountEvent(Tuple<int, int> countData)`: Raises `IFormEventService.OnCharCount`.
- `public void RaiseClearContent()`: Raises `IFormEventService.OnClearContent`.
- `public void RaiseCurrentValue(string currentValue)`: Raises `IFormEventService.OnCurrentValue`.
- `public void RaiseDisabledEvent(bool isDisabled)`: Raises `IFormEventService.OnDisabled`.
- `public void RaiseError(bool hasError)`: Raises `IFormEventService.OnError`.
- `public void RaiseFocus(bool hasFocus)`: Raises `IFormEventService.OnFocus`.
- `public void RaiseSufixContentClicked()`: Raises `IFormEventService.OnSufixContentClicked`.
- `public void RaiseValidationState(FieldValidationState state)`: Raises `IFormEventService.OnValidationState`.
- `public event Action<Tuple<int, int>> OnCharCount`: Character count and maximum (text areas).
- `public event Action OnClearContent`: The field's clear button was pressed.
- `public event Action<string> OnCurrentValue`: The value the field shows, as text.
- `public event Action<bool> OnDisabled`: The input was disabled or enabled.
- `public event Action<bool> OnError`: The input has (or no longer has) a validation error the field should show.
- `public event Action<bool> OnFocus`: The label should be raised (focus, or a value).
- `public event Action<FormEventData> OnFormEventRaised`: A combined event (kept for compatibility).
- `public event Action OnSufixContentClicked`: The field's suffix was clicked.
- `public event Action<FieldValidationState> OnValidationState`: An asynchronous validator started or stopped checking the field, or could not check it.

## FormFloatLabel

```csharp
public enum FormFloatLabel
```

When a floating label rises (kept for compatibility with Dnet.Blazor).

- `Always = 1`: Always raised.
- `AsUserTypes = 2`: Raised as the user types.
- `Never = 3`: Never raised.

## IFormEventService

```csharp
public interface IFormEventService
```

The channel between a `DnetFormField` and the input inside it: the input reports its value, focus, error, disabled state, character count and asynchronous validation state; the field asks it to clear and reports clicks on its suffix. Same members as Dnet.Blazor's `IFormEventService`; each form field creates its own instance (Dnet.Blazor registers it as transient) and provides it to its content.

- `void FormRaiseEvent(string error, bool hasFocus, object currentValue)`: Raises `IFormEventService.OnFormEventRaised`.
- `void RaiseCharCountEvent(Tuple<int, int> countData)`: Raises `IFormEventService.OnCharCount`.
- `void RaiseClearContent()`: Raises `IFormEventService.OnClearContent`.
- `void RaiseCurrentValue(string currentValue)`: Raises `IFormEventService.OnCurrentValue`.
- `void RaiseDisabledEvent(bool isDisabled)`: Raises `IFormEventService.OnDisabled`.
- `void RaiseError(bool hasError)`: Raises `IFormEventService.OnError`.
- `void RaiseFocus(bool hasFocus)`: Raises `IFormEventService.OnFocus`.
- `void RaiseSufixContentClicked()`: Raises `IFormEventService.OnSufixContentClicked`.
- `void RaiseValidationState(FieldValidationState state)`: Raises `IFormEventService.OnValidationState`.
- `event Action<Tuple<int, int>> OnCharCount`: Character count and maximum (text areas).
- `event Action OnClearContent`: The field's clear button was pressed.
- `event Action<string> OnCurrentValue`: The value the field shows, as text.
- `event Action<bool> OnDisabled`: The input was disabled or enabled.
- `event Action<bool> OnError`: The input has (or no longer has) a validation error the field should show.
- `event Action<bool> OnFocus`: The label should be raised (focus, or a value).
- `event Action<FormEventData> OnFormEventRaised`: A combined event (kept for compatibility).
- `event Action OnSufixContentClicked`: The field's suffix was clicked.
- `event Action<FieldValidationState> OnValidationState`: An asynchronous validator started or stopped checking the field, or could not check it.

## InputDateType

```csharp
public enum InputDateType
```

The kind of native input a `DnetInputDate` renders (ASP.NET Core's `InputDateType`).

- `Date = 0`: `type="date"`, `yyyy-MM-dd`.
- `DateTimeLocal = 1`: `type="datetime-local"`, `yyyy-MM-ddTHH:mm:ss`.
- `Month = 2`: `type="month"`, `yyyy-MM`.
- `Time = 3`: `type="time"`, `HH:mm:ss`.

## PropertyDisplay

```csharp
public sealed class PropertyDisplay : Component
```

A read-only property row: name and value. Port of `PropertyDisplay`.

- `public PropertyDisplay()`
- `public Slot ChildContent { get; set; }`: The value.
- `public Prop<string> Property { get; set; }`: The property name.
