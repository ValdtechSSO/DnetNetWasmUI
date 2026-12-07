# Dnet.NetWasm.Components.SlideToggle

Assembly `Dnet.NetWasm`. [Index](../README.md)

## DnetSlideToggle

```csharp
public sealed class DnetSlideToggle : Component
```

An accessible on/off switch for a `Boolean` value: a native checkbox with `role="switch"`. Port of Dnet.Blazor's `DnetSlideToggle`.

- `public DnetSlideToggle()`
- `public Slot ChildContent { get; set; }`: The label rendered beside the switch.
- `public bool DefaultValue { get; set; }`: The initial value of an uncontrolled switch.
- `public Prop<bool> Disabled { get; set; }`: Whether user interaction with the switch is disabled.
- `public Prop<bool> FullWidth { get; set; }`: Whether the switch and label fill the available width.
- `public Prop<string> HostClass { get; set; }`: Classes for the visual host (and the input), for theming an instance.
- `public Prop<string> HostStyle { get; set; }`: Inline style for the visual host, such as instance-level `--dnet-slide-toggle-*` overrides.
- `public Prop<bool> Required { get; set; }`: Whether the underlying form control is required.
- `public Prop<bool> TextPlacedBefore { get; set; }`: Whether the label is rendered before the switch.
- `public Signal<bool> Value { get; set; }`: The controlled value. When null, the switch keeps its own state from `DnetSlideToggle.DefaultValue`.
- `public Action<bool> ValueChanged { get; set; }`: Raised with the new value when the user toggles the switch.
- `public Prop<DnetSlideToggleVariant> Variant { get; set; }`: How the switch paints its track and handle.

## DnetSlideToggleVariant

```csharp
public enum DnetSlideToggleVariant
```

Defines how a slide toggle paints its track and handle.

- `Lens = 1`: A tinted track and a clear lens handle a little taller than the track. Its `--dnet-slide-toggle-lens-*` tokens fall back to the standard ones, so it looks like `DnetSlideToggleVariant.Standard` until a theme paints it, as the Liquid Glass themes do.
- `Standard = 0`: The standard switch: a solid track and a handle inside it.
