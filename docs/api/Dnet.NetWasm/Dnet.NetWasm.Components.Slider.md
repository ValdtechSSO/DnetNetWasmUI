# Dnet.NetWasm.Components.Slider

Assembly `Dnet.NetWasm`. [Index](../README.md)

## DnetSlider

```csharp
public sealed class DnetSlider : Component
```

A single or range slider over native `input type="range"` elements, with optional value indicators and tick marks. Port of Dnet.Blazor's `DnetSlider`: same markup, snapping, clamping, labelling and events. Values are signals (controlled) or start from the `Default*` properties (uncontrolled).

- `public DnetSlider()`
- `public Prop<string> AriaLabel { get; set; }`: The single input's accessible name.
- `public Slot ChildContent { get; set; }`: The visible label; it also names the inputs unless an aria-label is given.
- `public Prop<DnetSliderColor> Color { get; set; }`: The semantic colour.
- `public double DefaultEndValue { get; set; }`: The initial range end.
- `public double DefaultStartValue { get; set; }`: The initial range start.
- `public double DefaultValue { get; set; }`: The initial single value of an uncontrolled slider.
- `public Prop<bool> Disabled { get; set; }`: Disables the slider.
- `public Prop<bool> Discrete { get; set; }`: Shows the value above the thumb.
- `public Func<double, string> DisplayWith { get; set; }`: Formats values for the indicators and `aria-valuetext`; defaults to the Dnet culture.
- `public Prop<string> EndAriaLabel { get; set; }`: The end input's accessible name.
- `public IReadOnlyDictionary<string, string> EndInputAttributes { get; set; }`: Extra attributes for the end input.
- `public Prop<string> EndName { get; set; }`: The end input's form name.
- `public Signal<double> EndValue { get; set; }`: The range end (controlled). When null, it starts from `DnetSlider.DefaultEndValue`.
- `public Action<double> EndValueChanged { get; set; }`: Raised with the new range end after user input.
- `public IReadOnlyDictionary<string, string> InputAttributes { get; set; }`: Extra attributes for the single input (protected ones such as `min` are ignored; `class` is appended).
- `public Prop<double> Max { get; set; }`: The maximum.
- `public Prop<double> Min { get; set; }`: The minimum.
- `public Prop<string> Name { get; set; }`: The single input's form name.
- `public Action<DnetSliderEventArgs> OnChange { get; set; }`: Raised when the user commits a value.
- `public Action<DnetSliderEventArgs> OnDragEnd { get; set; }`: Raised when a thumb is released or the drag is cancelled.
- `public Action<DnetSliderEventArgs> OnDragStart { get; set; }`: Raised when a thumb is pressed.
- `public Action<DnetSliderEventArgs> OnInput { get; set; }`: Raised on every input while the user drags or types.
- `public bool Range { get; set; }`: Two thumbs (start and end) instead of one.
- `public Prop<bool> Required { get; set; }`: Marks the inputs as required.
- `public Prop<bool> ShowTickMarks { get; set; }`: Shows tick marks (at most 201).
- `public Prop<string> StartAriaLabel { get; set; }`: The start input's accessible name.
- `public IReadOnlyDictionary<string, string> StartInputAttributes { get; set; }`: Extra attributes for the start input.
- `public Prop<string> StartName { get; set; }`: The start input's form name.
- `public Signal<double> StartValue { get; set; }`: The range start (controlled). When null, it starts from `DnetSlider.DefaultStartValue`.
- `public Action<double> StartValueChanged { get; set; }`: Raised with the new range start after user input.
- `public Prop<double> Step { get; set; }`: The step; values snap to `Min + n × Step`.
- `public Signal<double> Value { get; set; }`: The single value (controlled). When null, it starts from `DnetSlider.DefaultValue`.
- `public Action<double> ValueChanged { get; set; }`: Raised with the new single value after user input.
- `public void Focus(DnetSliderThumb thumb = 0)`: Moves focus to a thumb, as Dnet.Blazor's `FocusAsync`.

## DnetSliderColor

```csharp
public enum DnetSliderColor
```

Specifies the semantic color used by a slider.

- `Danger = 4`: The danger color.
- `Neutral = 1`: A neutral surface color.
- `Primary = 0`: The primary accent color.
- `Success = 2`: The success color.
- `Warning = 3`: The warning color.

## DnetSliderEventArgs

```csharp
public sealed class DnetSliderEventArgs : EventArgs
```

Provides data for slider input and drag events.

- `public DnetSliderEventArgs(DnetSliderThumb thumb, double value)`: Initializes a slider event.
- `public DnetSliderThumb Thumb { get; }`: Gets the thumb that originated the event.
- `public double Value { get; }`: Gets the value of the originating thumb.

## DnetSliderThumb

```csharp
public enum DnetSliderThumb
```

Identifies the thumb that originated a slider event.

- `End = 2`: The upper-value thumb of a range slider.
- `Single = 0`: The only thumb of a single-value slider.
- `Start = 1`: The lower-value thumb of a range slider.
