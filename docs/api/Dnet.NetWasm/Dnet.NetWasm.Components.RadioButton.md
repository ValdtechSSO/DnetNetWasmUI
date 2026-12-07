# Dnet.NetWasm.Components.RadioButton

Assembly `Dnet.NetWasm`. [Index](../README.md)

## DnetInputRadioButton<TValue>

```csharp
public sealed class DnetInputRadioButton<TValue> : Component
```

A Dnet radio button inside a `DnetInputRadioGroup`: a visually hidden native radio with the Dnet circles and ripple. Port of Dnet.Blazor's `DnetInputRadioButton<TValue>`.

- `public DnetInputRadioButton()`
- `public Slot ChildContent { get; set; }`: The label.
- `public Prop<bool> Disabled { get; set; }`: Whether the radio ignores the user.
- `public string Name { get; set; }`: Selects the enclosing group with this name instead of the nearest one.
- `public Prop<bool> TextPlacedBefore { get; set; }`: Places the label before the circle.
- `public TValue Value { get; set; }`: The value this radio selects.

## DnetInputRadioGroup<TValue>

```csharp
public sealed class DnetInputRadioGroup<TValue> : Component
```

Holds the value shared by its `DnetInputRadioButton`s and their `name`. Port of Dnet.Blazor's `DnetInputRadioGroup<TValue>`.

- `public DnetInputRadioGroup()`
- `public Slot ChildContent { get; set; }`: The radios (at any depth).
- `public TValue DefaultValue { get; set; }`: The initial value of an uncontrolled group.
- `public string Name { get; set; }`: The `name` of the radios; also lets a radio pick an outer group. Generated when omitted.
- `public Signal<TValue> Value { get; set; }`: The controlled value. When null, the group keeps its own value from `DnetInputRadioGroup.DefaultValue`.
- `public Action<TValue> ValueChanged { get; set; }`: Raised with the new value when the user picks another radio.
