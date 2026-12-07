# Dnet.NetWasm.Components.Spinner

Assembly `Dnet.NetWasm`. [Index](../README.md)

## DnetSpinner

```csharp
public sealed class DnetSpinner : Component
```

A loading spinner driven by `ISpinnerService`: it appears after `DnetSpinner.DebounceTime` once the service counter is above zero and hides as soon as it returns to zero. Port of Dnet.Blazor's `DnetSpinner`.

- `public DnetSpinner()`
- `public Prop<bool> BindToView { get; set; }`: True to cover the viewport (fixed); false to cover the positioned parent (absolute).
- `public Prop<bool> CanRun { get; set; }`: Whether the spinner may show at all.
- `public int DebounceTime { get; set; }`: Milliseconds the counter must stay above zero before the spinner appears.
- `public ISpinnerService Service { get; set; }`: The service to follow. When null, the app's registered `ISpinnerService`.
- `public Prop<bool> ShowMask { get; set; }`: Whether a mask is displayed behind the spinner.
