# Dnet.NetWasm.Components.Checkbox

Assembly `Dnet.NetWasm`. [Index](../README.md)

## DnetInputCheckbox

```csharp
public sealed class DnetInputCheckbox : Component
```

A Dnet checkbox: a visually hidden native input with the Dnet frame, background and check mark. Port of Dnet.Blazor's `DnetInputCheckbox`. Controlled (`DnetInputCheckbox.Value`) or uncontrolled (`DnetInputCheckbox.DefaultValue`); `DnetInputCheckbox.ValueChanged` runs once per user change.

- `public DnetInputCheckbox()`
- `public Slot ChildContent { get; set; }`: The label.
- `public bool DefaultValue { get; set; }`: The initial value of an uncontrolled checkbox.
- `public Prop<bool> Disabled { get; set; }`: Whether the checkbox ignores the user.
- `public Prop<bool> TextPlacedBefore { get; set; }`: Places the label before the box.
- `public Signal<bool> Value { get; set; }`: The controlled value. When null, the checkbox keeps its own state.
- `public Action<bool> ValueChanged { get; set; }`: Raised with the new value when the user changes it.
